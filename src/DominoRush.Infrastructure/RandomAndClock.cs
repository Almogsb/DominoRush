using System.Buffers.Binary;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using DominoRush.Domain;

namespace DominoRush.Infrastructure;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class CryptoIdGenerator : IIdGenerator
{
    public string NewId(string prefix)
    {
        if (string.IsNullOrEmpty(prefix) || !prefix.All(char.IsAsciiLetterLower))
        {
            throw new ArgumentException("Id prefixes are lowercase ASCII letters.", nameof(prefix));
        }

        return prefix + "_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
    }
}

/// <summary>
/// HMAC-SHA256 in counter mode, keyed by the local server key: block_i = HMAC(key, context || i).
/// Deterministic for a given key and context, unpredictable without the key.
/// </summary>
public sealed class HmacRandomStreamFactory : IRandomStreamFactory
{
    public const int KeyLength = 32;

    private readonly byte[] _key;

    public HmacRandomStreamFactory(byte[] key)
    {
        if (key.Length != KeyLength)
        {
            throw new ArgumentException("The random key must be 32 bytes.", nameof(key));
        }

        _key = key.ToArray();
    }

    public IRandomStream Create(string purpose, string randomContextId)
    {
        // The length prefix keeps (purpose, context) pairs unambiguous.
        string context = $"{purpose.Length}:{purpose}|{randomContextId}";
        return new HmacRandomStream(_key, Encoding.UTF8.GetBytes(context));
    }

    private sealed class HmacRandomStream : IRandomStream
    {
        private const int BlockSize = 32;
        private readonly byte[] _key;
        private readonly byte[] _input;
        private readonly byte[] _block = new byte[BlockSize];
        private ulong _counter;
        private int _offset = BlockSize;

        public HmacRandomStream(byte[] key, byte[] context)
        {
            _key = key;
            _input = new byte[context.Length + sizeof(ulong)];
            context.CopyTo(_input, 0);
        }

        public void NextBytes(Span<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                if (_offset == BlockSize)
                {
                    BinaryPrimitives.WriteUInt64BigEndian(_input.AsSpan(_input.Length - sizeof(ulong)), _counter++);
                    HMACSHA256.HashData(_key, _input, _block);
                    _offset = 0;
                }

                int count = Math.Min(buffer.Length, BlockSize - _offset);
                _block.AsSpan(_offset, count).CopyTo(buffer);
                _offset += count;
                buffer = buffer[count..];
            }
        }

        public ulong NextUInt64()
        {
            Span<byte> bytes = stackalloc byte[sizeof(ulong)];
            NextBytes(bytes);
            return BinaryPrimitives.ReadUInt64BigEndian(bytes);
        }

        public long NextInt64(long exclusiveMax)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(exclusiveMax);
            return (long)NextBelow((ulong)exclusiveMax);
        }

        public long NextInt64Inclusive(long minInclusive, long maxInclusive)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxInclusive, minInclusive);
            unchecked
            {
                ulong span = (ulong)maxInclusive - (ulong)minInclusive + 1;
                return span == 0 ? (long)NextUInt64() : minInclusive + (long)NextBelow(span);
            }
        }

        // Rejection sampling over the largest multiple of `range` below 2^64 removes modulo bias.
        private ulong NextBelow(ulong range)
        {
            ulong threshold = unchecked(0UL - range) % range;
            while (true)
            {
                ulong value = NextUInt64();
                if (value >= threshold)
                {
                    return value % range;
                }
            }
        }
    }
}

/// <summary>Local server key for the random streams. Lives in the gitignored data directory.</summary>
/// <summary>Protects the local random key at rest. Windows DPAPI is the default; a no-op exists for tests on other hosts.</summary>
public interface IKeyProtector
{
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] protectedBytes);
}

[SupportedOSPlatform("windows")]
public sealed class DpapiKeyProtector : IKeyProtector
{
    public byte[] Protect(byte[] plaintext) =>
        ProtectedData.Protect(plaintext, optionalEntropy: null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] protectedBytes)
    {
        try
        {
            return ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException("The local random key cannot be unprotected: wrong Windows user, another machine, or a tampered file.", ex);
        }
    }
}

public sealed class NoKeyProtector : IKeyProtector
{
    public byte[] Protect(byte[] plaintext) => plaintext;
    public byte[] Unprotect(byte[] protectedBytes) => protectedBytes;
}

/// <summary>Local server key for the random streams. Lives in the gitignored data directory, encrypted at rest.</summary>
public static class ServerKeyStore
{
    private static readonly byte[] Magic = "DRKEY2\n"u8.ToArray();

    public static byte[] LoadOrCreate(string path, AtomicFileWriter writer, IKeyProtector? protector = null)
    {
        protector ??= OperatingSystem.IsWindows() ? new DpapiKeyProtector() : new NoKeyProtector();
        if (File.Exists(path))
        {
            byte[] stored = File.ReadAllBytes(path);
            if (stored.AsSpan().StartsWith(Magic))
            {
                byte[] key = protector.Unprotect(stored[Magic.Length..]);
                if (key.Length != HmacRandomStreamFactory.KeyLength)
                {
                    throw new InvalidDataException("The local random key file is invalid.");
                }

                return key;
            }

            // Legacy plain key: keep it working and encrypt it in place once.
            if (stored.Length == HmacRandomStreamFactory.KeyLength)
            {
                writer.WriteAllBytes(path, Envelope(protector, stored), keepBackup: false);
                return stored;
            }

            throw new InvalidDataException("The local random key file is invalid.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        byte[] created = RandomNumberGenerator.GetBytes(HmacRandomStreamFactory.KeyLength);
        writer.WriteAllBytes(path, Envelope(protector, created), keepBackup: false);
        return created;
    }

    private static byte[] Envelope(IKeyProtector protector, byte[] key) =>
        [.. Magic, .. protector.Protect(key)];
}

