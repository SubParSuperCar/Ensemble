using System.Globalization;
using System.Net;
using System.Net.Sockets;
using EnsembleRoot.Common.Networking;
using EnsembleRoot.Sessions.Api;
using EnsembleRoot.Sessions.Auth;
using EnsembleRoot.Sessions.Nat;
using Godot;
using Serilog;

namespace EnsembleRoot.Sessions.Transports;

/// <summary>
///     A multi-player session over ENet (UDP) with DTLS, and an optional UPnP port mapping while hosting.
/// </summary>
/// <remarks>
///     Closing waits briefly for queued reliable packets (e.g., a session-ended notice) to be acknowledged.
/// </remarks>
#pragma warning disable CA1001
public sealed class EnetSession(SceneMultiplayer multiplayer, ISessionConfig config, string version)
	: ISession, IPortMappingSession
{
	private const int CloseTimeoutMs = 500;
	private const int CloseServiceTimeoutMs = 10;

	private const int MaxBindAttemptCount = 10;
	private const int BindRetryDelayMs = 10;

	// ENet's own, the unacknowledged resends it allows before its minimum timeout may drop a peer
	private const int TimeoutLimit = 32;

	// ENet's longest, pinned as both bounds, so a peer is dropped after exactly this long without an answer (a stall up
	// to it, such as a slow machine loading, never drops one)
	private static readonly TimeSpan DefaultDisconnectTimeout = TimeSpan.FromSeconds(30);

	private readonly HandshakeAuthenticator _authenticator = new(multiplayer, version, config.Password);
	private readonly CancellationTokenSource _resolveCts = new();

	private bool _isConnected;
	private ENetMultiplayerPeer? _peer;
	private UpnpPortMapping? _portMapping;

	public PortMappingState PortMappingState { get; private set; }
	public string ExternalAddress { get; private set; } = string.Empty;
	public string PortMappingError { get; private set; } = string.Empty;

	public event Action? PortMappingChanged;

	public SessionMode Mode => SessionMode.MultiPlayer;
	public bool IsServer => config is HostConfig;

	public ISessionConfig Config => config;

	public event Action? Started;
	public event Action<string>? Failed;

	public void StartSession()
	{
		if (config is JoinConfig join && !IPAddress.TryParse(join.Address, out _))
			_ = ResolveThenStartAsync(join);
		else
			Start((config as JoinConfig)?.Address);
	}

	public Task StopSession()
	{
		_ = _resolveCts.CancelAsync();

		// Nothing is wired up if starting failed, and disconnecting unconnected Godot signals logs errors
		if (_peer is not { } peer)
			return Task.CompletedTask;

		multiplayer.PeerConnected -= OnPeerConnected;
		multiplayer.ConnectedToServer -= OnConnectedToServer;
		multiplayer.ConnectionFailed -= OnConnectionFailed;
		multiplayer.ServerDisconnected -= OnServerDisconnected;

		_authenticator.Failed -= OnFailed;
		_authenticator.StopAuth();

		Close(peer);
		_peer = null;
		multiplayer.MultiplayerPeer = null;

		return ClosePortMapping();
	}

	public string GetAddress(int peerId) => GetRemote(peerId)?.GetRemoteAddress() ?? string.Empty;

	public int GetPing(int peerId) =>
		(int)(GetRemote(peerId)?.GetStatistic(ENetPacketPeer.PeerStatistic.RoundTripTime) ?? 0);

	public int GetPacketLoss(int peerId) =>
		(int)Math.Round(
			100 * (GetRemote(peerId)?.GetStatistic(ENetPacketPeer.PeerStatistic.PacketLoss) ?? 0) /
			ENetPacketPeer.PacketLossScale, MidpointRounding.AwayFromZero);

	public (long Received, long Sent) PopTraffic() =>
		_peer?.Host is { } host
			? ((long)host.PopStatistic(ENetConnection.HostStatistic.ReceivedData),
				(long)host.PopStatistic(ENetConnection.HostStatistic.SentData))
			: default;

	// Godot would resolve the host name synchronously, freezing the main thread for up to the resolver's timeout
	private async Task ResolveThenStartAsync(JoinConfig join)
	{
		IPAddress[] addresses;

		try
		{
			addresses = await Dns.GetHostAddressesAsync(join.Address, _resolveCts.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception exception) when (exception is SocketException or ArgumentException)
		{
			Failed?.Invoke($"Failed to resolve {join.Address}: {exception.Message}");
			return;
		}

		if (_resolveCts.IsCancellationRequested)
			return;

		if (addresses is [])
		{
			Failed?.Invoke($"Failed to resolve {join.Address}.");
			return;
		}

		Log.Debug("Resolved {Host} to {Address}", join.Address, addresses[0]);
		Start(addresses[0].ToString());
	}

	private void Start(string? address)
	{
		var (peer, result) = CreatePeer(address);

		for (var attempt = 1; IsServer && result is not Error.Ok && attempt < MaxBindAttemptCount; attempt++)
		{
			Log.Debug("Failed to open the port ({Error}). Retrying...", result);

			peer.Dispose();
			Thread.Sleep(BindRetryDelayMs);
			(peer, result) = CreatePeer(address);
		}

		if (result is not Error.Ok)
		{
			peer.Dispose();

			Failed?.Invoke(
				config is HostConfig host
					? string.Create(
						CultureInfo.InvariantCulture,
						$"Couldn't host on port {host.Port} ({result}); another program may be using it.")
					: $"Couldn't start connecting to {address} ({result}).");

			return;
		}

		_authenticator.Failed += OnFailed;
		_authenticator.StartAuth(IsServer);

		multiplayer.PeerConnected += OnPeerConnected;
		multiplayer.ConnectedToServer += OnConnectedToServer;
		multiplayer.ConnectionFailed += OnConnectionFailed;
		multiplayer.ServerDisconnected += OnServerDisconnected;

		_peer = peer;
		multiplayer.MultiplayerPeer = peer;

		if (!IsServer)
			return;

		OpenPortMapping();
		Started?.Invoke();
	}

	private (ENetMultiplayerPeer Peer, Error Result) CreatePeer(string? address)
	{
		var peer = new ENetMultiplayerPeer();
		var result = config switch
		{
			HostConfig host => peer.CreateServer(host.Port, host.MaxClientCount ?? HostConfig.MaxClientLimit),
			JoinConfig join => peer.CreateClient(address, join.Port),
			_ => Error.InvalidParameter
		};

		if (result is Error.Ok)
			result = SetUpDtls(peer.Host, address);

		// Setting up DTLS closes the port and opens it again, ignoring failure, and a process started in between holds it
		// for a moment (it inherits every socket until it runs its program). No one could ever join such a host.
		if (result is Error.Ok && config is HostConfig { Port: var port } && peer.Host.GetLocalPort() != port)
			result = Error.AlreadyInUse;

		return (peer, result);
	}

	// Stops eavesdroppers, not a man in the middle, as clients can't verify the host's self-signed certificate yet
	private Error SetUpDtls(ENetConnection host, string? address) =>
		IsServer
			? host.DtlsServerSetup(HostCertificate.ServerOptions)
			: host.DtlsClientSetup(address, TlsOptions.ClientUnsafe());

	private void OpenPortMapping()
	{
		if (config is not HostConfig { IsUpnpEnabled: true } host)
			return;

		var mapping = new UpnpPortMapping(host.Port);
		_portMapping = mapping;

		mapping.Opened += address => SetPortMapping(PortMappingState.Open, address, string.Empty);
		mapping.Failed += error => SetPortMapping(PortMappingState.Failed, string.Empty, error);

		SetPortMapping(PortMappingState.Pending, string.Empty, string.Empty);
		mapping.Open();
	}

	private Task ClosePortMapping()
	{
		if (_portMapping is not { } mapping)
			return Task.CompletedTask;

		_portMapping = null;
		SetPortMapping(PortMappingState.Disabled, string.Empty, string.Empty);

		return mapping.DisposeAsync().AsTask();
	}

	private void SetPortMapping(PortMappingState state, string externalAddress, string error)
	{
		PortMappingState = state;
		ExternalAddress = externalAddress;
		PortMappingError = error;

		PortMappingChanged?.Invoke();
	}

	private void Close(ENetMultiplayerPeer peer)
	{
		var remotes = multiplayer.GetPeers().Select(GetRemote).OfType<ENetPacketPeer>().ToArray();

		foreach (var remote in remotes)
			remote.PeerDisconnectLater();

		var deadline = Time.GetTicksMsec() + CloseTimeoutMs;

		while (
			remotes.Any(static remote => remote.GetState() is not ENetPacketPeer.PeerState.Disconnected) &&
			Time.GetTicksMsec() < deadline)
			peer.Host.Service(CloseServiceTimeoutMs);

		peer.Close();
	}

	private ENetPacketPeer? GetRemote(int peerId) =>
		_peer is { } peer &&
		(IsServer ? peerId != MultiplayerPeer.TargetPeerServer : peerId == MultiplayerPeer.TargetPeerServer)
			? peer.GetPeer(peerId)
			: null;

	// A client keeps the default, as only the host chooses its own
	private void OnPeerConnected(long id)
	{
		var timeout = (int)((config as HostConfig)?.DisconnectTimeout ?? DefaultDisconnectTimeout).TotalMilliseconds;
		GetRemote((int)id)?.SetTimeout(TimeoutLimit, timeout, timeout);
	}

	private void OnConnectedToServer()
	{
		_isConnected = true;
		Started?.Invoke();
	}

	// ENet gives no reason, as a host that's offline, full, or behind a closed port simply never answers
	private void OnConnectionFailed()
	{
		var join = (JoinConfig)config;

		Failed?.Invoke(
			$"Couldn't reach {new HostEndPoint(join.Address, join.Port)}. The host may be offline or full, the " +
			"address or port wrong, or the port closed." + (OperatingSystem.IsMacOS()
				? " On your own network, macOS must also allow Ensemble under Privacy & Security > Local Network."
				: ""));
	}

	private void OnServerDisconnected() =>
		Failed?.Invoke(
			_isConnected ? "Lost the connection to the host." : "The host closed the connection during the handshake.");

	private void OnFailed(string reason) => Failed?.Invoke(reason);
}
#pragma warning restore CA1001
