using System.Runtime.InteropServices;
using TinyDialogsNet;

namespace EnsembleRoot.Common.Interop;

/// <summary>A native yes / no message box, through the tinyfd library TinyDialogsNet bundles.</summary>
/// <remarks>
///     TinyDialogsNet 2.0.0 passes tinyfd Yes as the default for <see cref="MessageBoxButton.No" /> in yes / no boxes,
///     so Enter answered Yes; this sets the default itself. Windows and macOS honor it, but tinyfd can't set one for
///     zenity or kdialog, which focus Yes. It blocks the calling thread until answered, and a box that can't open
///     (e.g., without a dialog tool on Linux) asks in the terminal the game runs in, if any, or else answers No. tinyfd
///     rejects quotes, so the message drops them.
/// </remarks>
internal static class YesNoDialog
{
	private const string LibraryName = "tinyfiledialogs";
	private const string DialogType = "yesno";

	// A title tinyfd answers without showing anything: 1 if it can show graphical boxes
	private const string QueryTitle = "tinyfd_query";

	private static bool? _isAvailable;

	/// <summary>
	///     Whether a box can open at all: not where tinyfd finds no dialog tool, or isn't built for the platform (e.g.,
	///     ARM).
	/// </summary>
	public static bool IsAvailable => _isAvailable ??= QueryAvailability();

	/// <exception cref="ArgumentException">The title contains a line break, a tab, or a quote.</exception>
	public static bool Ask(string title, string message, MessageBoxIconType icon, bool isYesDefault)
	{
		if (title.AsSpan().ContainsAny("\n\t'\""))
			throw new ArgumentException("Titles can't contain line breaks, tabs, or quotes.", nameof(title));

		var iconName = icon switch
		{
			MessageBoxIconType.Information => "info",
			MessageBoxIconType.Warning => "warning",
			MessageBoxIconType.Error => "error",
			MessageBoxIconType.Question => "question",
			_ => throw new ArgumentOutOfRangeException(nameof(icon), icon, null)
		};

		var defaultButton = isYesDefault ? 1 : 0;
		message = RemoveQuotes(message);

		var response = OperatingSystem.IsWindows()
			? MessageBoxUtf16(title, message, DialogType, iconName, defaultButton)
			: MessageBoxUtf8(title, message, DialogType, iconName, defaultButton);

		return response is 1;
	}

	/// <summary>Asks on the thread pool, so the calling thread (e.g., the game's) keeps running meanwhile.</summary>
	/// <inheritdoc cref="Ask" />
	public static Task<bool> AskAsync(string title, string message, MessageBoxIconType icon, bool isYesDefault) =>
		Task.Run(() => Ask(title, message, icon, isYesDefault));

	private static bool QueryAvailability()
	{
		try
		{
			var response = OperatingSystem.IsWindows()
				? MessageBoxUtf16(QueryTitle, string.Empty, DialogType, "question", 0)
				: MessageBoxUtf8(QueryTitle, string.Empty, DialogType, "question", 0);

			return response is 1;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return false;
		}
	}

	private static string RemoveQuotes(string text) =>
		text
			.Replace("\"", string.Empty, StringComparison.Ordinal)
			.Replace("'", string.Empty, StringComparison.Ordinal)
			.Replace("`", string.Empty, StringComparison.Ordinal);

#pragma warning disable CA2101, SYSLIB1054
	[DllImport(LibraryName, EntryPoint = "tinyfd_messageBox", CallingConvention = CallingConvention.Cdecl)]
	private static extern int MessageBoxUtf8(
		[MarshalAs(UnmanagedType.LPUTF8Str)] string title, [MarshalAs(UnmanagedType.LPUTF8Str)] string message,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string dialogType, [MarshalAs(UnmanagedType.LPUTF8Str)] string iconType,
		int defaultButton);

	[DllImport(LibraryName, EntryPoint = "tinyfd_messageBoxW", CallingConvention = CallingConvention.Cdecl)]
	private static extern int MessageBoxUtf16(
		[MarshalAs(UnmanagedType.LPWStr)] string title, [MarshalAs(UnmanagedType.LPWStr)] string message,
		[MarshalAs(UnmanagedType.LPWStr)] string dialogType, [MarshalAs(UnmanagedType.LPWStr)] string iconType,
		int defaultButton);
#pragma warning restore CA2101, SYSLIB1054
}
