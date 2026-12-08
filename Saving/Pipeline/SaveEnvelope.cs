using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace EnsembleRoot.Saving.Pipeline;

internal enum KdfFunction : byte
{
	None,
	Argon2Id
}

[Flags]
internal enum SaveFlags : byte
{
	None = 0,
	Checksum = 1 << 0
}

[StructLayout(LayoutKind.Auto)]
internal readonly record struct KdfParameters(
	KdfFunction Function,
	int MemoryKiB,
	int Iterations,
	int DegreeOfParallelism)
{
	public static KdfParameters None => new(KdfFunction.None, 0, 0, 0);

	public static KdfParameters Argon2Id(int memoryKiB, int iterations, int degreeOfParallelism) =>
		new(KdfFunction.Argon2Id, memoryKiB, iterations, degreeOfParallelism);
}

/// <remarks>
///     Layout: magic, then version, compression, encryption, and flags bytes; the SHA-256 checksum if flagged; and, if
///     encrypted, the KDF block (function, memory KiB, iterations, parallelism, salt length) followed by the salt.
///     Integers are little-endian. The whole header is the AES-GCM associated data; the nonce and tag precede the
///     ciphertext. A save without compression, encryption, or a checksum has no envelope, just its payload.
/// </remarks>
internal static class SaveEnvelope
{
	public const int NonceSize = 12;
	public const int TagSize = 16;
	public const int ChecksumSize = 32;

	private const byte Version = 0; // TODO: Bump versions when out of alpha
	private const int PrefixSize = 8;
	private const int KdfBlockSize = 11;

	private static ReadOnlySpan<byte> Magic => "ENSV"u8;

	public static byte[] WriteHeader(
		Stream stream, CompressionType compression, EncryptionType encryption, ReadOnlySpan<byte> checksum,
		KdfParameters kdf, ReadOnlySpan<byte> salt)
	{
		var isEncrypted = encryption is not EncryptionType.None;
		var hasChecksum = !checksum.IsEmpty;

		var header = new byte[
			PrefixSize + (hasChecksum ? ChecksumSize : 0) + (isEncrypted ? KdfBlockSize + salt.Length : 0)];

		Magic.CopyTo(header);
		header[4] = Version;
		header[5] = (byte)compression;
		header[6] = (byte)encryption;
		header[7] = (byte)(hasChecksum ? SaveFlags.Checksum : SaveFlags.None);

		var offset = PrefixSize;

		if (hasChecksum)
		{
			checksum.CopyTo(header.AsSpan(offset));
			offset += ChecksumSize;
		}

		if (isEncrypted)
		{
			header[offset] = (byte)kdf.Function;
			BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(offset + 1), (uint)kdf.MemoryKiB);
			BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(offset + 5), (uint)kdf.Iterations);
			header[offset + 9] = (byte)kdf.DegreeOfParallelism;
			header[offset + 10] = checked((byte)salt.Length);
			salt.CopyTo(header.AsSpan(offset + 11));
		}

		stream.Write(header);
		return header;
	}

	/// <summary>Reads the header, or leaves the stream where it was for a save without one.</summary>
	public static bool TryReadHeader(Stream stream, out Header header)
	{
		var start = stream.Position;
		Span<byte> prefix = stackalloc byte[PrefixSize];

		if (stream.ReadAtLeast(prefix, PrefixSize, false) < PrefixSize || !prefix[..4].SequenceEqual(Magic))
		{
			stream.Position = start;
			header = default;
			return false;
		}

		try
		{
			header = ReadHeader(stream, prefix);
		}
		catch (EndOfStreamException exception)
		{
			throw new InvalidDataException("Save envelope is truncated.", exception);
		}

		return true;
	}

	private static Header ReadHeader(Stream stream, ReadOnlySpan<byte> prefix)
	{
		if (prefix[4] is not Version)
			throw new InvalidDataException($"Unsupported save envelope version: {prefix[4]}.");

		var compression = (CompressionType)prefix[5];
		var encryption = (EncryptionType)prefix[6];
		var flags = (SaveFlags)prefix[7];

		if (!Enum.IsDefined(compression))
			throw new InvalidDataException($"Unsupported compression type: {prefix[5]}.");

		// A flag this build doesn't know may change how the payload reads
		if ((flags & ~SaveFlags.Checksum) is not SaveFlags.None)
			throw new InvalidDataException($"Unsupported save flags: {prefix[7]}.");

		using var authenticated = new MemoryStream();
		authenticated.Write(prefix);

		byte[]? checksum = null;

		if (flags.HasFlag(SaveFlags.Checksum))
		{
			checksum = new byte[ChecksumSize];
			stream.ReadExactly(checksum);
			authenticated.Write(checksum);
		}

		if (encryption is EncryptionType.None)
			return new Header(compression, encryption, checksum, KdfParameters.None, [], authenticated.ToArray());

		if (encryption is not EncryptionType.Aes256Gcm)
			throw new InvalidDataException($"Unsupported encryption type: {prefix[6]}.");

		Span<byte> kdfBlock = stackalloc byte[KdfBlockSize];
		stream.ReadExactly(kdfBlock);
		authenticated.Write(kdfBlock);

		var kdfParameters = new KdfParameters(
			(KdfFunction)kdfBlock[0],
			(int)BinaryPrimitives.ReadUInt32LittleEndian(kdfBlock[1..]),
			(int)BinaryPrimitives.ReadUInt32LittleEndian(kdfBlock[5..]),
			kdfBlock[9]);

		var salt = new byte[kdfBlock[10]];
		stream.ReadExactly(salt);
		authenticated.Write(salt);

		return new Header(compression, encryption, checksum, kdfParameters, salt, authenticated.ToArray());
	}

	public readonly record struct Header(
		CompressionType Compression,
		EncryptionType Encryption,
		byte[]? Checksum,
		KdfParameters Kdf,
		byte[] Salt,
		byte[] AssociatedData);
}
