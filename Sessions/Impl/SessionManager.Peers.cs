using System.Diagnostics;
using EnsembleCoreRoot.Globals;
using EnsembleRoot.Common.Text;
using Godot;
using Godot.Collections;
using Serilog;

// ReSharper disable MemberCanBePrivate.Global

namespace EnsembleRoot.Sessions;

public partial class SessionManager
{
	public const int MaxDisplayNameLength = 24;

	private const double StatsInterval = 1d;

	private readonly System.Collections.Generic.Dictionary<int, Peer> _peersById = [];
	private readonly System.Collections.Generic.Dictionary<string, Peer> _peersByPlayerId = new(StringComparer.Ordinal);

	private double _sinceStatsUpdate;

	/// <summary>
	///     Host-side check of joining players' display names (e.g., a profanity filter). Rejected names are replaced
	///     with an empty one, as if none was entered.
	/// </summary>
	public Func<string, bool>? DisplayNameFilter { get; set; }

	public IReadOnlyDictionary<int, Peer> Peers => _peersById;
	public Peer? LocalPeer => GetPeer(LocalPeerId);
	public int RemotePeerCount => _peersById.Count - (_peersById.ContainsKey(LocalPeerId) ? 1 : 0);

	/// <remarks>An empty display name is valid, leaving the game to derive one from the player ID.</remarks>
	public static bool IsValidDisplayName(string? displayName) =>
		displayName is null ||
		(displayName.Length <= MaxDisplayNameLength && displayName.All(char.IsAsciiLetterOrDigit));

	public Peer? GetPeer(int peerId) => _peersById.GetValueOrDefault(peerId);
	public Peer? GetPeerByPlayerId(string playerId) => _peersByPlayerId.GetValueOrDefault(playerId);

	public Array<Peer> GetAllPeers() => [.. _peersById.Values];
	public Array<Dictionary> GetAllPeerDicts() => [.. _peersById.Values.Select(static peer => peer.ToDict())];

	[Rpc(MultiplayerApi.RpcMode.AnyPeer)]
	private void RpcRequestRegister(string displayName)
	{
		if (!IsServer)
			return;

		var senderId = Multiplayer.GetRemoteSenderId();
		EnqueueRpc(senderId, 1, () => RegisterPeer(senderId, displayName));
	}

	[Rpc]
	private void RpcAddPeer(int peerId, string playerId, string displayName)
	{
		if (!Guid.TryParse(playerId, out var guid))
		{
			Log.Warning("Discarded malformed player ID {PlayerId} for peer {PeerId}", playerId, peerId);
			return;
		}

		AddPeer(peerId, guid.ToString(), IsValidDisplayName(displayName) ? displayName : string.Empty);
	}

	[Rpc]
	private void RpcRemovePeer(int peerId) => RemovePeer(peerId);

	[Rpc(TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
	private void RpcUpdateStats(int[] peerIds, int[] pings, int[] packetLosses, int[] idleSeconds)
	{
		if (
			peerIds.Length != pings.Length || peerIds.Length != packetLosses.Length ||
			peerIds.Length != idleSeconds.Length)
			return;

		for (var i = 0; i < peerIds.Length; i++)
			if (GetPeer(peerIds[i]) is { } peer)
				SetPeerStats(peer, pings[i], packetLosses[i], idleSeconds[i]);
	}

	private bool IsPeerConnected(int peerId) => Multiplayer.GetPeers().Contains(peerId);

	// SceneMultiplayer drops a peer it disconnects without emitting PeerDisconnected, so its player would linger
	private void ForceDisconnect(int peerId)
	{
		SceneMultiplayer.DisconnectPeer(peerId);
		OnPeerDisconnected(peerId);
	}

	private void RegisterPeer(int peerId, string displayName)
	{
		if (_peersById.ContainsKey(peerId) || (peerId != LocalPeerId && !IsPeerConnected(peerId)))
			return;

		if (!IsValidDisplayName(displayName))
		{
			// Cut just past the longest valid name, as a hostile peer could send any length
			Log.Debug(
				"Discarded invalid display name from peer {PeerId}: {DisplayName}", peerId,
				TextElements.Truncate(displayName, MaxDisplayNameLength + 1));

			displayName = string.Empty;
		}
		// The host's own name isn't filtered, like its chat messages
		else if (peerId != LocalPeerId && DisplayNameFilter?.Invoke(displayName) is false)
		{
			Log.Debug("Discarded filtered display name from peer {PeerId}: {DisplayName}", peerId, displayName);
			displayName = string.Empty;
		}

		foreach (var peer in _peersById.Values)
			RpcId(peerId, MethodName.RpcAddPeer, peer.Id, peer.PlayerId, peer.DisplayName);

		var playerId = Guids.Create().ToString();
		AddPeer(peerId, playerId, displayName);
		RpcRegistered(MethodName.RpcAddPeer, peerId, playerId, displayName);
	}

	private void RpcRegistered(StringName method, params Variant[] args)
	{
		// ReSharper disable once ForeachCanBePartlyConvertedToQueryUsingAnotherGetEnumerator
		foreach (var peerId in _peersById.Keys)
			if (peerId != LocalPeerId && !_kickedPeerIds.Contains(peerId))
				RpcId(peerId, method, args);
	}

	private void AddPeer(int peerId, string playerId, string displayName)
	{
		if (_peersById.ContainsKey(peerId) || _peersByPlayerId.ContainsKey(playerId))
			return;

		var peer = new Peer
		{
			Id = peerId,
			PlayerId = playerId,
			DisplayName = displayName,
			Address = _session?.GetAddress(peerId) ?? string.Empty,
			IsLocal = peerId == LocalPeerId
		};

		_peersById.Add(peerId, peer);
		_peersByPlayerId.Add(playerId, peer);

		Log.Debug("Registered {Peer}", peer);
		EmitSignal(SignalName.PeerRegistered, peer);

		if (peer.IsLocal)
			Activate();
	}

	private bool RemovePeer(int peerId)
	{
		if (!_peersById.Remove(peerId, out var peer))
			return false;

		_peersByPlayerId.Remove(peer.PlayerId);
		_syncedPeerIds.Remove(peerId);

		Log.Debug("Unregistered {Peer}", peer);
		EmitSignal(SignalName.PeerUnregistered, peer);

		return true;
	}

	private void ClearPeers()
	{
		foreach (var peerId in _peersById.Keys.ToArray())
			RemovePeer(peerId);

		_sinceStatsUpdate = 0d;
	}

	private void UpdateStats(double delta)
	{
		if (!IsServer || _session is not { } session)
			return;

		_sinceStatsUpdate += delta;

		if (_sinceStatsUpdate < StatsInterval)
			return;

		_sinceStatsUpdate = 0d;

		foreach (var peer in _peersById.Values)
		{
			var idleSeconds = (int)Stopwatch.GetElapsedTime(peer.LastActiveTimestamp).TotalSeconds;

			if (peer.IsHost)
				SetPeerStats(peer, 0, 0, idleSeconds);
			else
				SetPeerStats(peer, session.GetPing(peer.Id), session.GetPacketLoss(peer.Id), idleSeconds);
		}

		RpcRegistered(
			MethodName.RpcUpdateStats,
			_peersById.Keys.ToArray(),
			_peersById.Values.Select(static peer => peer.PingMs).ToArray(),
			_peersById.Values.Select(static peer => peer.PacketLossPercent).ToArray(),
			_peersById.Values.Select(static peer => peer.IdleSeconds).ToArray());

		KickIdlePeers();
	}

	private void OnPeerConnected(long id)
	{
		Log.Debug("Peer {PeerId} connected", id);

		if (!IsServer)
			return;

		var peerId = (int)id;

		if (IsBanned(peerId))
		{
			Log.Debug("Turning away banned peer {PeerId} at {Address}...", peerId, _session?.GetAddress(peerId));
			Disconnect(peerId, "Banned from this session.");

			return;
		}

		// Clients time out their own registration, but a stalled or hostile one would otherwise keep its slot
		ScheduleForSession(RegistrationTimeout, () =>
		{
			if (_peersById.ContainsKey(peerId) || !IsPeerConnected(peerId))
				return;

			Log.Warning("Peer {PeerId} didn't register in time", peerId);
			ForceDisconnect(peerId);
		});
	}

	private void OnPeerDisconnected(long id)
	{
		Log.Debug("Peer {PeerId} disconnected", id);

		var peerId = (int)id;
		DisposeRateLimiter(peerId);
		_kickedPeerIds.Remove(peerId);

		if (IsServer && RemovePeer(peerId))
			RpcRegistered(MethodName.RpcRemovePeer, peerId);
	}
}
