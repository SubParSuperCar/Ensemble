using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EnsembleRoot.Common.Networking;
using EnsembleRoot.GdCore.Players;
using EnsembleRoot.Sessions.Api;
using EnsembleRoot.Ui.Abstractions;
using Godot;

namespace EnsembleRoot.Ui.ViewModels;

public sealed partial class PlayerListViewModel : ViewModelBase
{
	private const int MaxPingMs = 999;
	private const int MaxPacketLossPercent = 99;

	private readonly Dictionary<string, (PlayerItem Item, Action? Unsubscribe)> _playersById =
		new(StringComparer.Ordinal);

	public PlayerListViewModel()
	{
		foreach (var player in GPlayers.GetAll())
			OnPlayerAdded(player);

		GPlayers.Added += OnPlayerAdded;
		GPlayers.Removed += OnPlayerRemoved;

		OnPortMappingChanged();
		GSessionManager.PortMappingChanged += OnPortMappingChanged;
	}

	public ObservableCollection<PlayerItem> Players { get; } = [];

	public bool IsMultiPlayer { get; } = GSessionManager.Mode is SessionMode.MultiPlayer;

	[ObservableProperty] public partial string? PortMappingStatus { get; private set; }
	[ObservableProperty] public partial string? PortMappingDetail { get; private set; }

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(CopyJoinCodeCommand))]
	public partial string? JoinCode { get; private set; }

	protected override void OnDispose()
	{
		GPlayers.Added -= OnPlayerAdded;
		GPlayers.Removed -= OnPlayerRemoved;

		GSessionManager.PortMappingChanged -= OnPortMappingChanged;

		foreach (var (_, unsubscribe) in _playersById.Values)
			unsubscribe?.Invoke();
	}

	[RelayCommand(CanExecute = nameof(CanCopyJoinCode))]
	private void CopyJoinCode() => DisplayServer.ClipboardSet(JoinCode!);

	private bool CanCopyJoinCode() => JoinCode is not null;

	private void OnPortMappingChanged()
	{
		var manager = GSessionManager;
		var port = manager.Port;

		JoinCode = manager is { PortMappingState: PortMappingState.Open, ExternalAddress: not "" }
			? new HostEndPoint(manager.ExternalAddress, port).ToString()
			: null;

		PortMappingStatus = manager.PortMappingState switch
		{
			PortMappingState.Pending => "UPnP\u2026",
			PortMappingState.Open => "UPnP OK",
			PortMappingState.Failed => "UPnP Failed",
			_ => null
		};

		PortMappingDetail = manager.PortMappingState switch
		{
			PortMappingState.Pending => "Asking your router to forward the port\u2026",
			PortMappingState.Open => JoinCode is null
				? string.Create(
					CultureInfo.InvariantCulture,
					$"UDP port {port} forwarded, but the router did not report its address.")
				: "Share the join code with players outside your network.\nIt's hidden, since it contains your IP.",
			PortMappingState.Failed => string.Create(
				CultureInfo.InvariantCulture,
				$"{manager.PortMappingError}\nForward UDP port {port} manually to host over the internet."),
			_ => null
		};
	}

	private void OnPlayerAdded(GdPlayer gdPlayer)
	{
		var manager = GSessionManager;
		var peer = manager.GetPeerByPlayerId(gdPlayer.Id);

		var player = new PlayerItem
		{
			Name = gdPlayer.Name,
			Id = gdPlayer.Id,
			PeerId = peer?.Id ?? None,
			IsLocal = ReferenceEquals(gdPlayer, GPlayers.Local),
			CanModerate = manager.IsServer && peer is not null && peer.Id != manager.LocalPeerId
		};

		Players.Insert(Players.TakeWhile(other => ComparePlayers(other, player) < 0).Count(), player);
		_playersById.Add(gdPlayer.Id, (player, peer is null ? null : Unsubscribe));

		if (peer is null)
			return;

		OnStatsUpdated();
		peer.StatsUpdated += OnStatsUpdated;

		return;

		void OnStatsUpdated()
		{
			player.PingMs = Math.Clamp(peer.PingMs, 0, MaxPingMs);
			player.PacketLossPercent = Math.Clamp(peer.PacketLossPercent, 0, MaxPacketLossPercent);
			player.IsIdle = peer.IsIdle;
		}

		void Unsubscribe()
		{
			peer.StatsUpdated -= OnStatsUpdated;
		}
	}

	private void OnPlayerRemoved(GdPlayer gdPlayer)
	{
		if (!_playersById.Remove(gdPlayer.Id, out var entry))
			return;

		Players.Remove(entry.Item);
		entry.Unsubscribe?.Invoke();
	}

	private static int ComparePlayers(PlayerItem a, PlayerItem b)
	{
		var order = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

		if (order is 0)
			order = string.CompareOrdinal(a.Name, b.Name);

		return order is 0 ? a.PeerId.CompareTo(b.PeerId) : order;
	}
}

public sealed partial class PlayerItem : ObservableObject
{
	public required string Name { get; init; }
	public required string Id { get; init; }

	public int PeerId { get; init; }
	public bool IsLocal { get; init; }
	public bool CanModerate { get; init; }

	[ObservableProperty] public partial int PingMs { get; internal set; }
	[ObservableProperty] public partial int PacketLossPercent { get; internal set; }
	[ObservableProperty] public partial bool IsIdle { get; internal set; }

	// TODO: Let the host give a reason
	[RelayCommand]
	private void Kick() => GSessionManager.Kick(PeerId);

	[RelayCommand]
	private void Ban() => GSessionManager.Ban(PeerId);
}
