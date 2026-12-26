using System.IO.Compression;
using ZstdSharp;

namespace EnsembleRoot.Saving.Pipeline;

internal static class SaveCompression
{
	public static Stream? CreateCompressorOrNull(Stream target, CompressionType type, int? level, long byteCount) =>
		type switch
		{
			CompressionType.None => null,
			CompressionType.Zstandard => CreateZstandardCompressor(target, level, byteCount),
			CompressionType.Brotli => new BrotliStream(target, ToBrotliLevel(level), true),
			_ => throw new ArgumentOutOfRangeException(nameof(type))
		};

	public static Stream? CreateDecompressorOrNull(Stream source, CompressionType type) =>
		type switch
		{
			CompressionType.None => null,
			CompressionType.Zstandard => new DecompressionStream(source, leaveOpen: true),
			CompressionType.Brotli => new BrotliStream(source, CompressionMode.Decompress, true),
			_ => throw new ArgumentOutOfRangeException(nameof(type))
		};

	// Without the size, it prepares for the largest payload its level suits, which takes longer than compressing most
	private static CompressionStream CreateZstandardCompressor(Stream target, int? level, long byteCount)
	{
		var compressor = new CompressionStream(target, level ?? Compressor.DefaultCompressionLevel, leaveOpen: true);
		compressor.SetPledgedSrcSize((ulong)byteCount);

		return compressor;
	}

	private static CompressionLevel ToBrotliLevel(int? level) =>
		level switch
		{
			null or 2 => CompressionLevel.Optimal,
			<= 0 => CompressionLevel.NoCompression,
			1 => CompressionLevel.Fastest,
			_ => CompressionLevel.SmallestSize
		};
}
