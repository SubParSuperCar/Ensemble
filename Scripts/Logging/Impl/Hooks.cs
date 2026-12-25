using Serilog.Sinks.File.Header;

namespace EnsembleRoot.Scripts.Logging;

public static class Hooks
{
	public static HeaderWriter Header =>
		new($"{{\"@header\":\"This is an {GameName} Serilog file: {GitHubRepoUrl}\"}}");
}
