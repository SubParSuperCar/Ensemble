using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Serilog;

namespace EnsembleRoot.Common.Text;

/// <summary>Masks profanity in text, such as chat messages. Thread-safe.</summary>
/// <remarks>
///     Uses David Sojevic's English profanity-list (MIT; see ProfanityList.LICENSE.txt), matching case-insensitively
///     and through common substitutions (e.g., "4" for "a"). Entries also match inside words, masking the whole word,
///     unless they set <c>allow_partial</c> to false. The bundled copy sets it on the entries whose partial matches hit
///     ordinary words (e.g., "class" or "grape"); those only match as words, optionally inflected. Each entry's
///     exceptions (e.g., "sp*" for "sparse") are honored, and each entry's severity is weighed against
///     <see cref="MinSeverity" />. Text is folded before matching (accents dropped, fullwidth and look-alike letters
///     read as Latin), and words spelled out a letter at a time (e.g., "d a m n") match as words.
///     <para>
///         The list is embedded GZip-compressed, so its terms can't be read or searched in the source. Convert it
///         with .github/scripts/profanity-list.sh.
///     </para>
/// </remarks>
public static class ProfanityFilter
{
	public const string Redacted = "<Redacted>";
	public const string Failed = "<Filter Error>";

	private const char Mask = '#';

	// The only lone character that Normalize throws for
	private const char Noncharacter = '\uFFFE';

	private const string ListResourceName = "EnsembleRoot.Common.Text.ProfanityList.json.gz";
	private const string CoreGroup = "core";

	private const string WordStart = @"(?<![\p{L}\p{N}])";
	private const string WordEnd = @"(?![\p{L}\p{N}])";
	private const string Separators = @"[\W_]*";

	// Optionally doubles the last letter, as in "stopped"
	private const string Inflection = @"(?:(?<=(?<last>.))\k<last>?(?:s|es|ed|er|ers|ing|y))?";

	private const RegexOptions PatternOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(RegexMatchTimeoutMs);

	// At least three lone letters or digits, as two-letter runs are common in ordinary text ("a I")
	private static readonly Regex SpelledOut = new(
		@"(?<![\p{L}\p{N}])(?:[\p{L}\p{N}][\W_]+){2,}[\p{L}\p{N}](?![\p{L}\p{N}])", PatternOptions, MatchTimeout);

	// Cyrillic and Greek letters drawn like Latin ones, which compatibility folding leaves alone
	private static readonly Dictionary<char, char> LookAlikes = new()
	{
		['\u0430'] = 'a', ['\u0435'] = 'e', ['\u043E'] = 'o', ['\u0440'] = 'p', ['\u0441'] = 'c', ['\u0443'] = 'y',
		['\u0445'] = 'x', ['\u0455'] = 's', ['\u0456'] = 'i', ['\u0458'] = 'j', ['\u0410'] = 'A', ['\u0412'] = 'B',
		['\u0415'] = 'E', ['\u041A'] = 'K', ['\u041C'] = 'M', ['\u041D'] = 'H', ['\u041E'] = 'O', ['\u0420'] = 'P',
		['\u0421'] = 'C', ['\u0422'] = 'T', ['\u0425'] = 'X', ['\u03B1'] = 'a', ['\u03BF'] = 'o', ['\u03BD'] = 'v',
		['\u03C1'] = 'p', ['\u0391'] = 'A', ['\u0392'] = 'B', ['\u0395'] = 'E', ['\u0397'] = 'H', ['\u0399'] = 'I',
		['\u039A'] = 'K', ['\u039C'] = 'M', ['\u039D'] = 'N', ['\u039F'] = 'O', ['\u03A1'] = 'P', ['\u03A4'] = 'T',
		['\u03A7'] = 'X'
	};

	private static readonly Dictionary<char, string> Substitutes = new()
	{
		['a'] = "4@",
		['b'] = "8",
		['e'] = "3",
		['g'] = "9",
		['i'] = "1!",
		['l'] = "1",
		['o'] = "0",
		['s'] = "5$",
		['t'] = "7"
	};

	private static readonly Lazy<Entry[]> Entries = new(Load);

	private static int _hasLoggedLoadFailure;

	/// <summary>
	///     The least severe entries masked, on the list's scale from 1 (mild, so every entry) to 4 (severe entries
	///     only).
	/// </summary>
	public static int MinSeverity { get; set; } = 1;

	/// <summary>Loads the list on the thread pool, so the first <see cref="Censor" /> call doesn't stall.</summary>
	public static void Preload() =>
		_ = Task.Run(static () =>
		{
			try
			{
				_ = Entries.Value;
			}
			catch (Exception exception)
			{
				LogLoadFailure(exception);
			}
		});

	/// <summary>
	///     Masks the profanity in <paramref name="text" /> with <see cref="Mask" /> characters, or returns
	///     <see cref="Redacted" /> if no letter or digit would remain unmasked, or <see cref="Failed" /> if matching
	///     times out or the list failed to load.
	/// </summary>
	public static string Censor(string text)
	{
		Entry[] entries;

		try
		{
			entries = Entries.Value;
		}
		catch (Exception exception)
		{
			LogLoadFailure(exception);
			return Failed;
		}

		var (folded, origins) = Fold(text);

		List<(int Start, int End)> ranges;

		try
		{
			ranges = [.. FindProfanity(entries, folded)];

			foreach (Match run in SpelledOut.Matches(folded))
				if (FindProfanity(entries, string.Concat(run.Value.Where(char.IsLetterOrDigit))).Any())
					ranges.Add((run.Index, run.Index + run.Length));
		}
		catch (RegexMatchTimeoutException exception)
		{
			Log.Warning(exception, "Profanity filter timed out (Length={Length})", text.Length);
			return Failed;
		}

		if (ranges is [])
			return text;

		var censored = text.ToCharArray();

		// Back onto the text, with any marks trailing the last letter
		foreach (var (start, end) in ranges)
		{
			var (from, to) = (origins?[start] ?? start, (origins?[end - 1] ?? end - 1) + 1);

			while (to < text.Length && CharUnicodeInfo.GetUnicodeCategory(text[to]) is UnicodeCategory.NonSpacingMark)
				to++;

			censored.AsSpan(from, to - from).Fill(Mask);
		}

		return Array.Exists(censored, char.IsLetterOrDigit) ? new string(censored) : Redacted;
	}

	// The lazy list caches its load failure, so it would otherwise log on every call
	private static void LogLoadFailure(Exception exception)
	{
		if (Interlocked.Exchange(ref _hasLoggedLoadFailure, 1) is 0)
			Log.Error(exception, "Failed to load the profanity list");
	}

	private static IEnumerable<(int Start, int End)> FindProfanity(Entry[] entries, string text)
	{
		foreach (var entry in entries.Where(static entry => entry.Severity >= MinSeverity))
			for (var match = entry.Pattern.Match(text); match.Success; match = match.NextMatch())
			{
				var core = match.Groups[CoreGroup];

				if (entry.IsException(text, core.Index, core.Length))
					continue;

				var (start, end) = (match.Index, match.Index + match.Length);
				yield return entry.AllowsPartial ? ExpandToWord(text, start, end) : (start, end);
			}
	}

	// Each folded character keeps the index of the one it came from, or none while the text is plain ASCII
	private static (string Folded, int[]? Origins) Fold(string text)
	{
		if (Ascii.IsValid(text))
			return (text, null);

		var folded = new StringBuilder(text.Length);
		var origins = new List<int>(text.Length);

		for (var i = 0; i < text.Length; i++)
		{
			var c = text[i];

			// Compatibility forms (fullwidth letters) decompose to ordinary ones, and accents to marks, which go
			var parts = LookAlikes.TryGetValue(c, out var latin) ? latin.ToString()
				: char.IsAscii(c) || char.IsSurrogate(c) || c is Noncharacter ? c.ToString()
				: c.ToString().Normalize(NormalizationForm.FormKD);

			// ReSharper disable once ForeachCanBePartlyConvertedToQueryUsingAnotherGetEnumerator
			foreach (var part in parts)
				if (CharUnicodeInfo.GetUnicodeCategory(part) is not UnicodeCategory.NonSpacingMark)
				{
					folded.Append(part);
					origins.Add(i);
				}
		}

		return (folded.ToString(), [.. origins]);
	}

	private static (int Start, int End) ExpandToWord(string text, int start, int end)
	{
		while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
			start--;

		while (end < text.Length && char.IsLetterOrDigit(text[end]))
			end++;

		return (start, end);
	}

	private static Entry[] Load()
	{
		using var compressed =
			typeof(ProfanityFilter).Assembly.GetManifestResourceStream(ListResourceName) ??
			throw new InvalidOperationException($"Embedded resource {ListResourceName} not found.");

		using var json = new GZipStream(compressed, CompressionMode.Decompress);
		using var document = JsonDocument.Parse(json);

		return [.. document.RootElement.EnumerateArray().Select(CreateEntry)];
	}

	private static Entry CreateEntry(JsonElement element)
	{
		var allowsPartial = !element.TryGetProperty("allow_partial", out var allowPartial) || allowPartial.GetBoolean();
		var alternatives = string.Join('|', element.GetProperty("match").GetString()!.Split('|').Select(ToPattern));
		var core = $"(?<{CoreGroup}>{alternatives})";

		var exceptions = element.TryGetProperty("exceptions", out var exceptionArray)
			? exceptionArray.EnumerateArray().Select(static exception => exception.GetString()!.Split('*', 2))
				.Select(static parts => (parts[0], parts[1]))
				.ToArray()
			: [];

		return new Entry(
			new Regex(allowsPartial ? core : WordStart + core + Inflection + WordEnd, PatternOptions, MatchTimeout),
			element.GetProperty("severity").GetInt32(), allowsPartial, exceptions);
	}

	// In the list's syntax, "*" repeats the previous character, and spaces, hyphens, and dots separate words
	private static string ToPattern(string match)
	{
		var pattern = new StringBuilder();

		foreach (var c in match)
			switch (c)
			{
				case '*':
					pattern.Append('+');
					break;

				case ' ' or '-' or '.':
					pattern.Append(Separators);
					break;

				default:
					var characters = c + Substitutes.GetValueOrDefault(c, string.Empty);
					pattern.Append('[').Append(Regex.Escape(characters)).Append(']');
					break;
			}

		return pattern.ToString();
	}

	private sealed record Entry(
		Regex Pattern,
		int Severity,
		bool AllowsPartial,
		(string Prefix, string Suffix)[] Exceptions)
	{
		public bool IsException(string text, int index, int length) =>
			Exceptions.Any(exception =>
				index >= exception.Prefix.Length &&
				text.AsSpan(index - exception.Prefix.Length, exception.Prefix.Length)
					.Equals(exception.Prefix, StringComparison.OrdinalIgnoreCase) &&
				text.AsSpan(index + length).StartsWith(exception.Suffix, StringComparison.OrdinalIgnoreCase));
	}
}
