using System.Security.Cryptography;
using System.Text;
using Backend.Services.Collaborators.Interfaces;
using Konscious.Security.Cryptography;

namespace Backend.Services.Collaborators;

public sealed class Argon2PasswordHasher : IPasswordHasher {

    //OWASP recommended minimum
    private const int MemorySizeKiB = 19456; // 19 MiB * 2 allowed concurrent hashings
    private const int Iterations = 2;
    private const int Parallelism = 1;
    private const int SaltLength = 16;
    private const int HashLength = 32;
    private static readonly SemaphoreSlim HashLimiter = new(Math.Max(2, Environment.ProcessorCount), Math.Max(2, Environment.ProcessorCount));

    private readonly Lazy<string> _timingEqualizationHash = new(() => HashSync("dummy-password-timing-equalizer"));

    public Task<string> HashAsync(string password, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return HashInternalAsync(password, ct);
    }

    public Task<PasswordCheckResult> VerifyAsync(string password, string passwordHash, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(passwordHash))
            return Task.FromResult(PasswordCheckResult.Failed);

        if (passwordHash.StartsWith("$2a$", StringComparison.Ordinal) || passwordHash.StartsWith("$2b$", StringComparison.Ordinal) || passwordHash.StartsWith("$2y$", StringComparison.Ordinal))
            return VerifyBCryptAsync(password, passwordHash, ct);

        return passwordHash.StartsWith("$argon2id$", StringComparison.Ordinal)
            ? VerifyArgon2IdAsync(password, passwordHash, ct)
            : Task.FromResult(PasswordCheckResult.Failed);
    }

    public string HashPasswordForTimingEqualization() => _timingEqualizationHash.Value;

    private async static Task<PasswordCheckResult> VerifyBCryptAsync(string password, string passwordHash, CancellationToken ct)
    {
        await HashLimiter.WaitAsync(ct);
        try
        {
            bool valid = await Task.Run(() => BCrypt.Net.BCrypt.Verify(password, passwordHash), ct);
            return valid ? PasswordCheckResult.SuccessRehashNeeded : PasswordCheckResult.Failed;
        }
        finally
        {
            HashLimiter.Release();
        }
    }

    private async static Task<string> HashInternalAsync(string password, CancellationToken ct)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = await ComputeArgon2IdAsync(password, salt, MemorySizeKiB, Iterations, Parallelism, HashLength, ct);
        return $"$argon2id$v=19$m={MemorySizeKiB},t={Iterations},p={Parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
    }

    private static string HashSync(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = ComputeArgon2IdCore(password, salt, MemorySizeKiB, Iterations, Parallelism, HashLength);
        return $"$argon2id$v=19$m={MemorySizeKiB},t={Iterations},p={Parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
    }

    private async static Task<PasswordCheckResult> VerifyArgon2IdAsync(string password, string encodedHash, CancellationToken ct)
    {
        string[] parts = encodedHash.Split('$');
        if (parts is not [_, _, "v=19", _, _, _] || !TryParseParameters(parts[3], out int memory, out int iterations, out int parallelism))
            return PasswordCheckResult.Failed;

        byte[] salt, expectedHash;
        try
        {
            salt = FromUnpaddedBase64(parts[4]);
            expectedHash = FromUnpaddedBase64(parts[5]);
        }
        catch (FormatException)
        {
            return PasswordCheckResult.Failed;
        }

        byte[] actualHash = await ComputeArgon2IdAsync(password, salt, memory, iterations, parallelism, expectedHash.Length, ct);
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
            return PasswordCheckResult.Failed;

        bool needsRehash = memory < MemorySizeKiB || iterations < Iterations || parallelism < Parallelism;
        return needsRehash ? PasswordCheckResult.SuccessRehashNeeded : PasswordCheckResult.Success;
    }

    private async static Task<byte[]> ComputeArgon2IdAsync(string password, byte[] salt, int memoryKiB, int iterations, int parallelism, int outputLength, CancellationToken ct)
    {
        await HashLimiter.WaitAsync(ct);
        try
        {
            return await Task.Run(() => ComputeArgon2IdCore(password, salt, memoryKiB, iterations, parallelism, outputLength), ct);
        }
        finally
        {
            HashLimiter.Release();
        }
    }

    private static byte[] ComputeArgon2IdCore(string password, byte[] salt, int memoryKiB, int iterations, int parallelism, int outputLength)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password)) {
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