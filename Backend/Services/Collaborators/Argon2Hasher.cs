using System.Security.Cryptography;
using System.Text;
using Backend.Services.Collaborators.Interfaces;
using Konscious.Security.Cryptography;

namespace Backend.Services.Collaborators;

public sealed class Argon2Hasher : IHasher {
    private const int MinMemoryKiB = 8 * 1024; // 8 MB
    private const int MaxMemoryKiB = 256 * 1024; // 256 MB
    private const int MinIterations = 1;
    private const int MaxIterations = 10;
    private const int MinDegreeOfParallelism = 1;
    private const int MaxDegreeOfParallelism = 8;

    //OWASP recommended minimum
    private const int MemorySizeKiB = 19456; // 19 MiB * 2 allowed concurrent hashings
    private const int Iterations = 2;
    private const int Parallelism = 1;
    private const int SaltLength = 16;
    private const int HashLength = 32;
    private static readonly SemaphoreSlim HashLimiter = new(Math.Max(2, Environment.ProcessorCount), Math.Max(2, Environment.ProcessorCount));

    private readonly Lazy<string> _timingEqualizationHash = new(() => HashSync("dummy-passphrase-timing-equalizer"));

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

    private async static Task<string> HashInternalAsync(string passphrase, CancellationToken ct)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = await ComputeArgon2IdAsync(passphrase, salt, MemorySizeKiB, Iterations, Parallelism, HashLength, ct);
        return $"$argon2id$v=19$m={MemorySizeKiB},t={Iterations},p={Parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
    }

    private static string HashSync(string passphrase)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = ComputeArgon2IdCore(passphrase, salt, MemorySizeKiB, Iterations, Parallelism, HashLength);
        return $"$argon2id$v=19$m={MemorySizeKiB},t={Iterations},p={Parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
    }

    private async static Task<HashCheckResult> VerifyArgon2IdAsync(string passphrase, string encodedHash, CancellationToken ct)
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

        bool needsRehash = memory < MemorySizeKiB || iterations < Iterations || parallelism < Parallelism;
        return needsRehash ? HashCheckResult.SuccessRehashNeeded : HashCheckResult.Success;
    }

    private async static Task<byte[]> ComputeArgon2IdAsync(string passphrase, byte[] salt, int memoryKiB, int iterations, int parallelism, int outputLength, CancellationToken ct)
    {
        await HashLimiter.WaitAsync(ct);
        try
        {
            return await Task.Run(() => ComputeArgon2IdCore(passphrase, salt, memoryKiB, iterations, parallelism, outputLength), ct);
        }
        finally
        {
            HashLimiter.Release();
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

            if (!AreParametersWithinBounds(memory, iterations, parallelism))
                return false;
        }

        return memory > 0 && iterations > 0 && parallelism > 0;
    }

    private static byte[] FromUnpaddedBase64(string base64)
    {
        int mod = base64.Length % 4;
        if (mod > 0)
            base64 = base64.PadRight(base64.Length + (4 - mod), '=');

        return Convert.FromBase64String(base64);
    }
}