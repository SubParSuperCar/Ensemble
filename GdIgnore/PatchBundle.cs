#if EXPORT && NATIVE_AOT && GODOT_MACOS
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EnsembleRoot;

/// <summary>
///     Points <see cref="AppContext.BaseDirectory" /> at the app bundle's <c>data_*</c> directory, which holds the
///     native libraries and published files.
/// </summary>
/// <remarks>
///     NativeAOT defaults it to the executable's directory, where it would find none of them, and moving them there, as
///     <c>PatchExport</c> does elsewhere, would break the bundle's signature.
/// </remarks>
internal static class PatchBundle
{
	[ModuleInitializer]
	internal static void Initialize()
	{
		var exeDir = Path.GetDirectoryName(Environment.ProcessPath)!;
		var resourcesDir = Path.GetFullPath(Path.Combine(exeDir, "..", "Resources"));

		// A universal bundle has a data directory for each architecture
		var architecture = RuntimeInformation.ProcessArchitecture is Architecture.Arm64 ? "arm64" : "x86_64";
		var dataDir = Directory.EnumerateDirectories(resourcesDir, $"data_*_{architecture}").Single();

		AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", dataDir + Path.DirectorySeparatorChar);
	}
}

#endif
