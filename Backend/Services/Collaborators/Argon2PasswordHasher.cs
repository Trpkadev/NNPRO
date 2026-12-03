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
    private static readonly SemaphoreSlim HashLimiter = new(2, 2);

    private readonly Lazy<string> _timingEqualizationHash = new(() => HashInternal("dummy-password-timing-equalizer"));

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return HashInternal(password);
    }

    public PasswordCheckResult Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(passwordHash))
            return PasswordCheckResult.Failed;

        if (passwordHash.StartsWith("$2a$", StringComparison.Ordinal) || passwordHash.StartsWith("$2b$", StringComparison.Ordinal) || passwordHash.StartsWith("$2y$", StringComparison.Ordinal))
            return BCrypt.Net.BCrypt.Verify(password, passwordHash) ? PasswordCheckResult.SuccessRehashNeeded : PasswordCheckResult.Failed;

        return passwordHash.StartsWith("$argon2id$", StringComparison.Ordinal) ? VerifyArgon2Id(password, passwordHash) : PasswordCheckResult.Failed;
    }

    public string HashPasswordForTimingEqualization() => _timingEqualizationHash.Value;

    private static string HashInternal(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] hash = ComputeArgon2Id(password, salt, MemorySizeKiB, Iterations, Parallelism, HashLength);

        string saltB64 = Convert.ToBase64String(salt).TrimEnd('=');
        string hashB64 = Convert.ToBase64String(hash).TrimEnd('=');

        return $"$argon2id$v=19$m={MemorySizeKiB},t={Iterations},p={Parallelism}${saltB64}${hashB64}";
    }

    private static PasswordCheckResult VerifyArgon2Id(string password, string encodedHash)
    {
        string[] parts = encodedHash.Split('$');
        if (parts is not [_, _, "v=19", _, _, _] || !TryParseParameters(parts[3], out int memory, out int iterations, out int parallelism))
            return PasswordCheckResult.Failed;

        byte[] salt;
        byte[] expectedHash;
        try
        {
            salt = FromUnpaddedBase64(parts[4]);
            expectedHash = FromUnpaddedBase64(parts[5]);
        }
        catch (FormatException)
        {
            return PasswordCheckResult.Failed;
        }

        byte[] actualHash = ComputeArgon2Id(password, salt, memory, iterations, parallelism, expectedHash.Length);

        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
            return PasswordCheckResult.Failed;

        bool needsRehash = memory < MemorySizeKiB || iterations < Iterations || parallelism < Parallelism;
        return needsRehash ? PasswordCheckResult.SuccessRehashNeeded : PasswordCheckResult.Success;
    }

    private static byte[] ComputeArgon2Id(string password, byte[] salt, int memoryKiB, int iterations, int parallelism, int outputLength)
    {
        HashLimiter.Wait();
        try
        {
            using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password)) {
                Salt = salt,
                MemorySize = memoryKiB,
                Iterations = iterations,
                DegreeOfParallelism = parallelism
            };

            return argon2.GetBytes(outputLength);
        }
        finally
        {
            HashLimiter.Release();
        }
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