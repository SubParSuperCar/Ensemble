using System.Diagnostics;
using EnsembleRoot.Common.Utils;
using Godot;
using Godot.Collections;

namespace EnsembleRoot.Sessions;

/// <summary>A registered participant of the current session, mirrored on every peer.</summary>
/// <remarks>
///     <see cref="PingMs" />, <see cref="PacketLossPercent" />, and <see cref="IdleSeconds" /> describe the peer's link
///     to the host and its input, as sampled and broadcast by the host. <see cref="Address" /> is only known across
///     the host link: the host knows every client's, and clients only the host's. <see cref="UtcJoinedAtUnix" /> is
///     local: when this machine learned of the peer.
/// </remarks>
public partial class Peer : RefCounted
{
	[Signal]
	public delegate void StatsUpdatedEventHandler();

	/// <summary>How long a player goes without input before they count as away.</summary>
	public static readonly TimeSpan IdleThreshold = TimeSpan.FromMinutes(3);

	public int Id { get; internal init; }
	public string PlayerId { get; internal init; } = string.Empty;
	public string DisplayName { get; internal init; } = string.Empty;
	public string Address { get; internal init; } = string.Empty;

	public bool IsLocal { get; internal init; }
	public bool IsHost => Id == MultiplayerPeer.TargetPeerServer;

	public double UtcJoinedAtUnix { get; } = GTimeProvider.GetUtcNow().ToUnixSeconds();

	public int PingMs { get; private set; }
	public int PacketLossPercent { get; private set; }

	/// <summary>How long the player has gone without input, to the host's last sample.</summary>
	public int IdleSeconds { get; private set; }

	public bool IsIdle => IdleSeconds >= IdleThreshold.TotalSeconds;

	// Host-side, when the player last reported input
	internal long LastActiveTimestamp { get; set; } = Stopwatch.GetTimestamp();

	public Dictionary ToDict() =>
		new()
		{
			["id"] = Id,
			["playerId"] = PlayerId,
			["displayName"] = DisplayName,
			["address"] = Address,
			["isLocal"] = IsLocal,
			["isHost"] = IsHost,
			["utcJoinedAtUnix"] = UtcJoinedAtUnix,
			["pingMs"] = PingMs,
			["packetLossPercent"] = PacketLossPercent,
			["idleSeconds"] = IdleSeconds
		};

	public override string ToString() =>
		$"Peer(id={Id}, playerId={PlayerId}, displayName={DisplayName}, address={Address}, pingMs={PingMs})";

	internal void SetStats(int pingMs, int packetLossPercent, int idleSeconds)
	{
		if (PingMs == pingMs && PacketLossPercent == packetLossPercent && IdleSeconds == idleSeconds)
			return;

		PingMs = pingMs;
		PacketLossPercent = packetLossPercent;
		IdleSeconds = idleSeconds;

		EmitSignal(SignalName.StatsUpdated);
	}
}
