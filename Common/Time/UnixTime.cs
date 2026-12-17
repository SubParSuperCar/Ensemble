namespace EnsembleRoot.Common.Time;

public static class UnixTime
{
	public static double ToUnixSeconds(this DateTimeOffset time) => time.ToUnixTimeMilliseconds() / 1000d;
}
