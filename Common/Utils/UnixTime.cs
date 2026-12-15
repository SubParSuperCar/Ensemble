namespace EnsembleRoot.Common.Utils;

public static class UnixTime
{
	public static double ToUnixSeconds(this DateTimeOffset time) => time.ToUnixTimeMilliseconds() / 1000d;
}
