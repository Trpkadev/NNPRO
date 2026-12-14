using System.Security.Cryptography;
using System.Text;
using Backend.Configuration;
using Backend.Services.Collaborators.Interfaces;
using Konscious.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class Argon2Hasher(IOptions<PasswordHashingOptions> options) : IHasher, IDisposable {
    internal const int MinMemoryKiB = 8 * 1024; // 8 MiB
    internal const int MaxMemoryKiB = 256 * 1024; // 256 MiB
    internal const int MinIterations = 1;
    internal const int MaxIterations = 10;
    internal const int MinDegreeOfParallelism = 1;
    internal const int MaxDegreeOfParallelism = 8;

    private const int SaltLength = 16;
    private const int HashLength = 32;

    private readonly SemaphoreSlim _hashLimiter = new(options.Value.MaxConcurrentHashes, options.Value.MaxConcurrentHashes);
    private readonly Lazy<string> _timingEqualizationHash = new(() => HashSync("dummy-passphrase-timing-equalizer", options.Value));

    public void Dispose() => _hashLimiter.Dispose();

    public Task<string> HashAsync(string passphrase, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(passphrase);
        return HashInternalAsync(passphrase, ct);
    }

    public Task<HashCheckResult> VerifyAsync(string passphrase, string passphraseHash, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(passphrase) || string.IsNullOrEmpty(passphraseHash))
            return Task.FromResult(HashCheckResult.Failed);

        return passphraseHash.StartsWith("$argon2id$", StringComparison.Ordinal)
            ? VerifyArgon2IdAsync(passphrase, passphraseHash, ct)
            : Task.FromResult(HashCheckResult.Failed);
    }

    public string HashForTimingEqualization() => _timingEqualizationHash.Value;

    private static bool AreParametersWithinBounds(int memoryKiB, int iterations, int parallelism) =>
        memoryKiB is >= MinMemoryKiB and <= MaxMemoryKiB
        && iterations is >= MinIterations and <= MaxIterations
        && parallelism is >= MinDegreeOfParallelism and <= MaxDegreeOfParallelism;

    private async Task<string> HashInternalAsync(string passphrase, CancellationToken ct)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = await ComputeArgon2IdAsync(passphrase, salt, options.Value.MemorySizeKiB, options.Value.Iterations, options.Value.Parallelism, HashLength, ct);
        return FormatHash(salt, hash, options.Value);
    }

    private static string HashSync(string passphrase, PasswordHashingOptions opts)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = ComputeArgon2IdCore(passphrase, salt, opts.MemorySizeKiB, opts.Iterations, opts.Parallelism, HashLength);
        return FormatHash(salt, hash, opts);
    }

    private async Task<HashCheckResult> VerifyArgon2IdAsync(string passphrase, string encodedHash, CancellationToken ct)
    {
        string[] parts = encodedHash.Split('$');
        if (parts is not [_, _, "v=19", _, _, _] || !TryParseParameters(parts[3], out int memory, out int iterations, out int parallelism))
            return HashCheckResult.Failed;

        byte[] salt, expectedHash;
        try
        {
            salt = FromUnpaddedBase64(parts[4]);
            expectedHash = FromUnpaddedBase64(parts[5]);
        }
        catch (FormatException)
        {
            return HashCheckResult.Failed;
        }

        byte[] actualHash = await ComputeArgon2IdAsync(passphrase, salt, memory, iterations, parallelism, expectedHash.Length, ct);
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
            return HashCheckResult.Failed;

        bool needsRehash = memory < options.Value.MemorySizeKiB || iterations < options.Value.Iterations || parallelism < options.Value.Parallelism;
        return needsRehash ? HashCheckResult.SuccessRehashNeeded : HashCheckResult.Success;
    }

    private async Task<byte[]> ComputeArgon2IdAsync(string passphrase, byte[] salt, int memoryKiB, int iterations, int parallelism, int outputLength, CancellationToken ct)
    {
        await _hashLimiter.WaitAsync(ct);
        try
        {
            return await Task.Run(() => ComputeArgon2IdCore(passphrase, salt, memoryKiB, iterations, parallelism, outputLength), ct);
        }
        finally
        {
            _hashLimiter.Release();
        }
    }

    private static byte[] ComputeArgon2IdCore(string passphrase, byte[] salt, int memoryKiB, int iterations, int parallelism, int outputLength)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(passphrase)) {
            Salt = salt,
            MemorySize = memoryKiB,
            Iterations = iterations,
            DegreeOfParallelism = parallelism
        };

        return argon2.GetBytes(outputLength);
    }

    private static bool TryParseParameters(string paramSection, out int memory, out int iterations, out int parallelism)
    {
        memory = 0;
        iterations = 0;
        parallelism = 0;

        foreach (string pair in paramSection.Split(','))
        {
            string[] kv = pair.Split('=');
            if (kv.Length != 2 || !int.TryParse(kv[1], out int value) || value <= 0)
                return false;

            switch (kv[0])
            {
                case "m": memory = value; break;

                case "t": iterations = value; break;

                case "p": parallelism = value; break;

                default: return false;
            }
        }

        return AreParametersWithinBounds(memory, iterations, parallelism);
    }

    private static byte[] FromUnpaddedBase64(string base64)
    {
        int mod = base64.Length % 4;
        if (mod > 0)
            base64 = base64.PadRight(base64.Length + (4 - mod), '=');

        return Convert.FromBase64String(base64);
    }

    private static string FormatHash(byte[] salt, byte[] hash, PasswordHashingOptions opts) => $"$argon2id$v=19$m={opts.MemorySizeKiB},t={opts.Iterations},p={opts.Parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
}