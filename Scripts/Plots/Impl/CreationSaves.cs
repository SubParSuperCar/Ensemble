using System.Diagnostics;
using EnsembleRoot.GdCore.Plots;
using EnsembleRoot.Saving;
using Godot;
using Serilog;

namespace EnsembleRoot.Scripts.Plots;

/// <summary>
///     Saved creations, as files in <see cref="CreationsDir" />: JSON when named *.json, binary otherwise, unless asked
///     for the other. Loading reads either, whatever the name. Saving over a file keeps the old one as a backup.
/// </summary>
public static class CreationSaves
{
	public const string BinaryExtension = ".ensb";

	private const string AutosaveName = "autosave" + BinaryExtension;
	private const string JsonExtension = ".json";
	private const string BackupSuffix = ".bak";

	// castle.ensb -> castle.bak.ensb, so the backup keeps its format's extension and loads like any save
	public static string GetBackupPath(string path) =>
		Path.ChangeExtension(path, null) + BackupSuffix + Path.GetExtension(path);

	/// <summary>
	///     Saves a plot's instances as they are now, returning how many, and the backup's path if a save was replaced.
	///     Key derivation and compression take a while, so they run off the main thread.
	/// </summary>
	public static async Task<(int Count, string? BackupPath)> SaveAsync(
		GdPlot plot, string path, SaveOptions options, SaveFormat? format, CancellationToken cancellationToken)
	{
		var data = SaveConverter.ToSaveData(plot.Instances.Source, GTimeProvider);
		var backupPath = await Task.Run(
			() => Write(path, data, options, format ?? GetFormat(path)), cancellationToken).ConfigureAwait(false);

		return (data.Instances.Count, backupPath);
	}

	/// <summary>Saves a plot's instances, if any, over the last autosave.</summary>
	/// <remarks>Done once it returns, as the process may be about to exit.</remarks>
	public static void Autosave(GdPlot plot)
	{
		if (plot.Instances.Count is 0)
			return;

		var path = Path.Join(ProjectSettings.GlobalizePath(CreationsDir), AutosaveName);
		var stopwatch = Stopwatch.StartNew();

		try
		{
			var data = SaveConverter.ToSaveData(plot.Instances.Source, GTimeProvider);
			Write(path, data, SaveOptions.Optimal(data.Instances.Count), SaveFormat.Binary);
		}
		catch (Exception exception) when (IsSaveError(exception))
		{
			Log.Error(exception, "Failed to autosave plot {PlotId}", plot.Id);
			return;
		}

		stopwatch.Stop();
		Log.Information(
			"Autosaved {Count} instance(s) from plot {PlotId} to {Path} in {ElapsedMs:F3} ms",
			plot.Instances.Count, plot.Id, path, stopwatch.Elapsed.TotalMilliseconds);
	}

	public static Task<CreationSaveData> LoadAsync(
		string path, string? password, CancellationToken cancellationToken) =>
		Task.Run(() => SaveFile.Load(path, new LoadOptions { Password = password }), cancellationToken);

	public static Task<SaveSummary> SummarizeAsync(string path, CancellationToken cancellationToken) =>
		Task.Run(() => SaveFile.Summarize(path), cancellationToken);

	// Returns the backup's path if it replaced a save
	private static string? Write(string path, CreationSaveData data, SaveOptions options, SaveFormat format)
	{
		var backupPath = File.Exists(path) ? GetBackupPath(path) : null;
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);

		// A copy, so a failed save still leaves the original in place
		if (backupPath is not null)
			File.Copy(path, backupPath, true);

		SaveFile.GetSerializer(format).Save(path, data, options);
		return backupPath;
	}

	private static SaveFormat GetFormat(string path) =>
		string.Equals(Path.GetExtension(path), JsonExtension, StringComparison.OrdinalIgnoreCase)
			? SaveFormat.Json
			: SaveFormat.Binary;

	/// <summary>Gets whether an exception comes from a bad file, password, or option, as opposed to a bug.</summary>
	public static bool IsSaveError(Exception exception) =>
		exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException;
}
