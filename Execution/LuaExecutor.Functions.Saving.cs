using System.Diagnostics;
using System.Globalization;
using EnsembleRoot.Common.Interop;
using EnsembleRoot.Common.Utils;
using EnsembleRoot.GdCore.Assets;
using EnsembleRoot.GdCore.Utils;
using EnsembleRoot.Replication.Actions;
using EnsembleRoot.Saving;
using EnsembleRoot.Scripts.Plots;
using EnsembleRoot.Sessions.Actions;
using Godot;
using Godot.Collections;
using Lua;
using Serilog;
using TinyDialogsNet;

// ReSharper disable ExceptionLoggedAsTextProblem

namespace EnsembleRoot.Execution;

public static partial class LuaExecutor
{
	private const string DeletionTitle = "Permanently Delete Saved Creation";

	private const string PlotIdKey = "plot_id";
	private const string PresetKey = "preset";
	private const string FormatKey = "format";
	private const string CompressionKey = "compression";
	private const string LevelKey = "level";
	private const string ChecksumKey = "checksum";

	private const string OptimalPreset = "optimal";

	private static readonly string[] SaveKeys =
		[PlotIdKey, PresetKey, FormatKey, CompressionKey, LevelKey, PasswordKey, ChecksumKey];

	private static async ValueTask<int> dmp_saves(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var directory = new DirectoryInfo(ProjectSettings.GlobalizePath(CreationsDir));
		IEnumerable<FileInfo> files = directory.Exists
			? directory.GetFiles().OrderBy(static file => file.Name, StringComparer.Ordinal)
			: [];

		var lines = new List<string>();

		PauseBudget();

		try
		{
			foreach (var file in files)
				lines.Add(await DescribeSaveAsync(file, cancellationToken).ConfigureAwait(true));
		}
		finally
		{
			ResumeBudget();
		}

		Log.Information("Saved creations in {Path}:\n{Files}", directory.FullName, string.Join('\n', lines));

		return context.Return();
	}

	private static async ValueTask<int> load_creation(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (GetEditablePlot(nameof(load_creation)) is not var (plot, _))
			return context.Return();

		var name = context.GetArgument<string>(0);
		var data = await LoadCreationAsync(name, context.GetArgumentOrDefault<string?>(1), cancellationToken)
			.ConfigureAwait(true);

		if (data is null)
			return context.Return();

		var (specs, skippedInstances, skippedValues) = ToSpecs(data);
		var countBefore = plot.Instances.Count;

		// By identity, since a later session's plot with the same ID is another object
		if (!ReferenceEquals(LocalPlot, plot) || plot.IsSpawned)
		{
			Log.Warning("Stopped loading {Name}: plot {PlotId} is no longer editable", name, plot.Id);
			return context.Return();
		}

		foreach (var batch in specs.Chunk(AddInstancesAction.MaxCount))
			new AddInstancesAction(batch).Submit();

		if (GSessionManager.IsServer)
			Log.Information(
				"Loaded {Name} into plot {PlotId}: placed {Placed} of {Count} instance(s), skipped " +
				"{SkippedInstances} instance(s) and {SkippedValues} property value(s)",
				name, plot.Id, plot.Instances.Count - countBefore, specs.Count, skippedInstances, skippedValues);
		else
			Log.Information(
				"Loaded {Name} into plot {PlotId}: submitted {Count} instance(s), skipped " +
				"{SkippedInstances} instance(s) and {SkippedValues} property value(s)",
				name, plot.Id, specs.Count, skippedInstances, skippedValues);

		return context.Return();
	}

	private static async ValueTask<int> loc_load_creation(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (FindDirectPlot(context.GetArgument<int>(0), nameof(loc_load_creation)) is not { } plot)
			return context.Return();

		var name = context.GetArgument<string>(1);
		var data = await LoadCreationAsync(name, context.GetArgumentOrDefault<string?>(2), cancellationToken)
			.ConfigureAwait(true);

		// The session may have changed while loading
		if (data is null || !ReferenceEquals(GPlots.GetPlot(plot.Id), plot))
			return context.Return();

		var countBefore = plot.Instances.Count;
		var (skippedInstances, skippedValues) =
			SaveConverter.FromSaveData(plot.Instances.Source, data, GdProperties.Check);

		Log.Information(
			"Loaded {Name} into plot {PlotId}: added {Added} instance(s), skipped {SkippedInstances} instance(s) and " +
			"{SkippedValues} property value(s)",
			name, plot.Id, plot.Instances.Count - countBefore, skippedInstances, skippedValues);

		return context.Return();
	}

	private static async ValueTask<int> save_creation(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var name = context.GetArgument<string>(0);
		var table = context.GetArgumentOrDefault<LuaTable?>(1);

		if (
			GetCreationPath(name) is not { } path || !TryReadSaveRequest(table, out var request) ||
			FindPlot(request.PlotId, nameof(save_creation)) is not { } plot)
			return context.Return();

		if (plot.Instances.Count is 0)
		{
			Log.Error("Plot {PlotId} has no instances to save", plot.Id);
			return context.Return();
		}

		var options = request.ToOptions(plot.Instances.Count);

		var stopwatch = Stopwatch.StartNew();

		(int Count, string? BackupPath) saved;

		PauseBudget();

		try
		{
			saved = await CreationSaves.SaveAsync(plot, path, options, request.Format, cancellationToken)
				.ConfigureAwait(true);
		}
		catch (Exception exception) when (CreationSaves.IsSaveError(exception))
		{
			Log.Error("Failed to save {Name}: {Error}", name, exception.Message);
			return context.Return();
		}
		finally
		{
			ResumeBudget();
		}

		stopwatch.Stop();
		Log.Information(
			"Saved {Count} instance(s) from plot {PlotId} to {Path} in {ElapsedMs:F3} ms",
			saved.Count, plot.Id, path, stopwatch.Elapsed.TotalMilliseconds);

		if (saved.BackupPath is { } backupPath)
			Log.Warning("Overwrote {Name}; the previous version is now {Backup}", name, Path.GetFileName(backupPath));

		return context.Return();
	}

	private static async ValueTask<int> rm_creation(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var name = context.GetArgument<string>(0);
		var isPermanent = context.GetArgumentOrDefault(1, false);

		if (GetCreationPath(name) is not { } path)
			return context.Return();

		if (!File.Exists(path))
		{
			Log.Error("No saved creation named {Name} (see {Function}())", name, nameof(dmp_saves));
			return context.Return();
		}

		var backupPath = CreationSaves.GetBackupPath(path);
		var hasBackup = File.Exists(backupPath);

		var isRemoved = isPermanent
			? await DeletePermanentlyAsync(path, hasBackup, cancellationToken).ConfigureAwait(true)
			: MoveToTrash(path);

		if (isRemoved && hasBackup)
			Log.Information("Its backup {Backup} remains", Path.GetFileName(backupPath));

		return context.Return();
	}

	// Reversible from the OS's trash, so it needs no confirmation
	private static bool MoveToTrash(string path)
	{
		var fileName = Path.GetFileName(path);
		var result = OS.MoveToTrash(path);

		if (result is not Error.Ok)
		{
			Log.Error("Failed to move {File} to the trash: {Error}", fileName, result);
			return false;
		}

		Log.Information("Moved {File} to the trash", fileName);
		return true;
	}

	private static async Task<bool> DeletePermanentlyAsync(
		string path, bool hasBackup, CancellationToken cancellationToken)
	{
		var fileName = Path.GetFileName(path);
		var question = $"Permanently delete the saved creation {fileName}?\n\nThis cannot be undone";

		var prompt = hasBackup
			? $"{question}, though its backup {Path.GetFileName(CreationSaves.GetBackupPath(path))} stays."
			: $"{question}.";

		bool isConfirmed;

		try
		{
			isConfirmed = await ConfirmAsync(DeletionTitle, prompt, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			Log.Information("Kept {File}; its dialog no longer does anything", fileName);
			throw;
		}

		if (!isConfirmed || !File.Exists(path))
		{
			Log.Information("Kept {File}", fileName);
			return false;
		}

		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Log.Error("Failed to delete {File}: {Error}", fileName, exception.Message);
			return false;
		}

		Log.Information("Permanently deleted {File}", fileName);
		return true;
	}

	private static async Task<CreationSaveData?> LoadCreationAsync(
		string name, string? password, CancellationToken cancellationToken)
	{
		// Any path loads, and one that isn't rooted starts from the saves, as their names do
		var path = Path.GetFullPath(
			WithDefaultExtension(name, CreationSaves.BinaryExtension), ProjectSettings.GlobalizePath(CreationsDir));

		if (!File.Exists(path))
		{
			Log.Error("No creation at {Path} (see {Function}() for the saved ones)", path, nameof(dmp_saves));
			return null;
		}

		PauseBudget();

		try
		{
			return await CreationSaves.LoadAsync(path, password, cancellationToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (CreationSaves.IsSaveError(exception))
		{
			Log.Error("Failed to load {Name}: {Error}", name, exception.Message);
			return null;
		}
		finally
		{
			ResumeBudget();
		}
	}

	// Drops what AddInstancesAction would reject a whole batch for (unknown assets, invalid values), like loc_ loads
	private static (List<InstanceSpec> Specs, int SkippedInstances, int SkippedValues) ToSpecs(CreationSaveData data)
	{
		var specs = new List<InstanceSpec>();
		var (skippedInstances, skippedValues) = (0, 0);

		foreach (var instance in data.Instances)
		{
			if (GAssets.GetAsset(instance.AssetId) is not { } asset)
			{
				skippedInstances++;
				continue;
			}

			var current = asset.Source.Properties;
			var properties = new Dictionary();

			foreach (var (key, value) in instance.Properties?.AsEnumerable() ?? [])
				if (current.TryGetValue(key, out var existing) && GdProperties.Check(key, value, existing) is null)
					properties[key] = value.ToGodot();
				else
					skippedValues++;

			var rotation = instance.Rotation.ToGodot();

			if (!rotation.IsNormalized())
				rotation = rotation.Normalized();

			specs.Add(new InstanceSpec(instance.AssetId, instance.Position.ToGodot(), rotation, properties));
		}

		return (specs, skippedInstances, skippedValues);
	}

	private static bool TryReadSaveRequest(LuaTable? table, out SaveRequest request)
	{
		request = new SaveRequest();

		foreach (var (key, value) in table ?? [])
		{
			var text = value.Type is LuaValueType.String ? value.Read<string>() : null;
			var number = ToInt(value);

			switch (key.Type is LuaValueType.String ? key.Read<string>() : null)
			{
				case PlotIdKey when number is { } id:
					request = request with { PlotId = id };
					break;

				case PresetKey when string.Equals(text, OptimalPreset, StringComparison.OrdinalIgnoreCase):
					request = request with { IsOptimal = true };
					break;

				case FormatKey when ToEnum(value, Enum.GetValues<SaveFormat>()) is { } format:
					request = request with { Format = format };
					break;

				case CompressionKey when ToEnum(value, Enum.GetValues<CompressionType>()) is { } compression:
					request = request with { Compression = compression };
					break;

				case LevelKey when number is { } level:
					request = request with { Level = level };
					break;

				case PasswordKey when text is { Length: > 0 }:
					request = request with { Password = text };
					break;

				case ChecksumKey when value.Type is LuaValueType.Boolean:
					request = request with { UseChecksum = value.Read<bool>() };
					break;

				default:
					LogInvalidOption(key, value, SaveKeys);
					return false;
			}
		}

		return true;
	}

	private static async Task<string> DescribeSaveAsync(FileInfo file, CancellationToken cancellationToken)
	{
		var size = ByteFormat.Humanize((ulong)file.Length);
		var line = string.Create(
			CultureInfo.InvariantCulture, $"{file.Name} ({size}, modified {file.LastWriteTime:yyyy-MM-dd HH:mm:ss})");

		try
		{
			var summary = await CreationSaves.SummarizeAsync(file.FullName, cancellationToken).ConfigureAwait(true);
			return $"{line}: {FormatSummary(summary)}";
		}
		catch (Exception exception) when (CreationSaves.IsSaveError(exception))
		{
			return $"{line}: unreadable ({exception.Message})";
		}
	}

	private static string FormatSummary(SaveSummary summary)
	{
		var envelope = summary.Compression is CompressionType.None
			? summary.HasChecksum ? "checksummed" : "uncompressed"
			: summary.HasChecksum
				? $"{summary.Compression}, checksummed"
				: summary.Compression.ToString();

		if (summary.IsEncrypted)
			return $"encrypted, {envelope}";

		return string.Create(
			CultureInfo.InvariantCulture,
			$"{summary.Format}, {envelope}, {summary.InstanceCount} instance(s), created {summary.UtcCreatedAt:u}");
	}

	private static string? GetCreationPath(string name) =>
		GetUserFilePath(CreationsDir, name, CreationSaves.BinaryExtension);

	/// <summary>Asks a Yes / No question, true only for an explicit Yes.</summary>
	/// <remarks>
	///     The dialog blocks its thread, so it runs on the thread pool. A dialog that can't open reads as No, and
	///     canceling stops the wait, not the dialog.
	/// </remarks>
	private static async Task<bool> ConfirmAsync(string title, string prompt, CancellationToken cancellationToken)
	{
		PauseBudget();

		try
		{
			return await Task.Run(() => Confirm(title, prompt), CancellationToken.None)
				.WaitAsync(cancellationToken)
				.ConfigureAwait(true);
		}
		finally
		{
			ResumeBudget();
		}
	}

	private static bool Confirm(string title, string prompt)
	{
		try
		{
			return YesNoDialog.Ask(title, prompt, MessageBoxIconType.Warning, false);
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Failed to show the {Title} dialog", title);
			return false;
		}
	}

	/// <summary>What save_creation is asked for: unset options follow the preset, and the format the name.</summary>
	private readonly record struct SaveRequest(
		int? PlotId,
		bool IsOptimal,
		SaveFormat? Format,
		CompressionType? Compression,
		int? Level,
		string? Password,
		bool? UseChecksum)
	{
		public SaveOptions ToOptions(int instanceCount)
		{
			var preset = IsOptimal ? SaveOptions.Optimal(instanceCount) : SaveOptions.Default;

			return preset with
			{
				Compression = Compression ?? preset.Compression,
				CompressionLevel = Level ?? preset.CompressionLevel,
				Encryption = Password is null ? null : new SaveEncryption.Password(Password),
				UseChecksum = UseChecksum ?? preset.UseChecksum
			};
		}
	}
}
