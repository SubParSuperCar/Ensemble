using System.Diagnostics;
using EnsembleRoot.Sessions.Api;
using Godot;
using Serilog;

namespace EnsembleRoot.Sessions;

public partial class SessionManager
{
	// How often a client tells the host it has had input, which makes idle times this coarse
	private const double ActivityReportInterval = 10d;

	// Half a stick's travel, so a drifting stick doesn't count as input
	private const float ActiveAxisValue = 0.5f;

	private bool _hasInputSinceReport;
	private double _sinceActivityReport;

	private void OnInput(InputEvent @event)
	{
		if (
			@event is not (InputEventKey or InputEventMouseButton or InputEventMouseMotion or InputEventGesture
			or InputEventJoypadButton
			or InputEventJoypadMotion { AxisValue: >= ActiveAxisValue or <= -ActiveAxisValue }))
			return;

		if (IsServer)
			LocalPeer?.LastActiveTimestamp = Stopwatch.GetTimestamp();
		else
			_hasInputSinceReport = true;
	}

	private void ReportActivity(double delta)
	{
		if (IsServer || !IsActive)
			return;

		_sinceActivityReport += delta;

		if (_sinceActivityReport < ActivityReportInterval)
			return;

		_sinceActivityReport = 0d;

		if (!_hasInputSinceReport)
			return;

		_hasInputSinceReport = false;
		RpcId(MultiplayerPeer.TargetPeerServer, MethodName.RpcReportActivity);
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer)]
	private void RpcReportActivity()
	{
		var senderId = Multiplayer.GetRemoteSenderId();

		if (!IsServer || GetPeer(senderId) is null)
			return;

		EnqueueRpc(senderId, 1, () => GetPeer(senderId)?.LastActiveTimestamp = Stopwatch.GetTimestamp());
	}

	private static void SetPeerStats(Peer peer, int pingMs, int packetLossPercent, int idleSeconds)
	{
		var wasIdle = peer.IsIdle;
		peer.SetStats(pingMs, packetLossPercent, idleSeconds);

		if (peer.IsIdle == wasIdle)
			return;

		if (peer.IsIdle)
			Log.Debug("Peer {PeerId} went idle, without input for {IdleSeconds} s", peer.Id, peer.IdleSeconds);
		else
			Log.Debug("Peer {PeerId} is active again", peer.Id);
	}

	private void KickIdlePeers()
	{
		if (Config is not HostConfig { IdleTimeout: { } timeout })
			return;

		// ReSharper disable once ForeachCanBePartlyConvertedToQueryUsingAnotherGetEnumerator
		foreach (var peer in _peersById.Values)
			if (!peer.IsLocal && !_kickedPeerIds.Contains(peer.Id) && peer.IdleSeconds >= timeout.TotalSeconds)
			{
				Log.Information("Kicking peer {PeerId}, idle for {IdleSeconds} s...", peer.Id, peer.IdleSeconds);
				Disconnect(peer.Id, "Kicked for being idle too long.");
			}
	}

	private void ClearActivity()
	{
		_hasInputSinceReport = false;
		_sinceActivityReport = 0d;
	}
}
