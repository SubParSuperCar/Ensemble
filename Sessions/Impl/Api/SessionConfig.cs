namespace EnsembleRoot.Sessions.Api;

public interface ISessionConfig
{
	int Port { get; }
	string? Password { get; }
}

/// <param name="DisconnectTimeout">
///     How long a silent client keeps its place before it's dropped; none for the transport's default.
/// </param>
/// <param name="IdleTimeout">How long a player may go without input before they're kicked; none never does.</param>
public sealed record HostConfig(
	int Port,
	string? Password = null,
	int? MaxClientCount = null,
	bool IsDedicated = false,
	bool IsUpnpEnabled = false,
	TimeSpan? DisconnectTimeout = null,
	TimeSpan? IdleTimeout = null) : ISessionConfig
{
	// ENet's, as its peer IDs are 12 bits
	public const int MaxClientLimit = 4095;

	public static readonly TimeSpan MinDisconnectTimeout = TimeSpan.FromSeconds(5);
	public static readonly TimeSpan MaxDisconnectTimeout = TimeSpan.FromMinutes(5);
	public static readonly TimeSpan MinIdleTimeout = TimeSpan.FromMinutes(1);
	public static readonly TimeSpan MaxIdleTimeout = TimeSpan.FromDays(1);
}

public sealed record JoinConfig(string Address, int Port, string? Password = null) : ISessionConfig;
