namespace EnsembleRoot.Common.Utils;

/// <summary>Holds hang detection back, e.g., while the main thread blocks on a dialog on purpose.</summary>
public static class HangDetection
{
	public static readonly OwnershipFlag Suspension = new();

	public static bool IsSuspended => Suspension.IsSet;
}
