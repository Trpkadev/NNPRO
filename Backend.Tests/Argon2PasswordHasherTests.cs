using System.Security.Cryptography;
using Backend.Configuration;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Konscious.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class Argon2PasswordHasherTests {
    private static readonly IOptions<PasswordHashingOptions> DefaultOptions = Options.Create(new PasswordHashingOptions {
        MemorySizeKiB = 19456,
        Iterations = 2,
        Parallelism = 1,
        MaxConcurrentHashes = 2
    });

    private static Argon2Hasher CreateHasher() => new(DefaultOptions);

    [Fact]
    public async Task HashAsync_rejects_empty_or_null()
    {
        var hasher = CreateHasher();

        await Assert.ThrowsAsync<ArgumentException>(() => hasher.HashAsync("", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => hasher.HashAsync(null!, CancellationToken.None));
    }

    [Fact]
    public async Task Hash_then_verify_roundtrip()
    {
        var hasher = CreateHasher();
        string hash = await hasher.HashAsync("CorrectHorseBatteryStaple!", CancellationToken.None);

        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash);
        Assert.Equal(HashCheckResult.Success, await hasher.VerifyAsync("CorrectHorseBatteryStaple!", hash, CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("WrongPassword", hash, CancellationToken.None));
    }

    [Fact]
    public async Task Verify_fails_on_empty_or_garbage_hashes()
    {
        var hasher = CreateHasher();
        string hash = await hasher.HashAsync("password", CancellationToken.None);

        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("", hash, CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("password", "", CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("pwd", "unknown-format", CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("pwd", "$argon2id$v=18$m=19456,t=2,p=1$AA$AA", CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("pwd", "$argon2id$v=19$m=0,t=2,p=1$AA$AA", CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("pwd", "$argon2id$v=19$m=19456,t=2,p=1$***bad***$AA", CancellationToken.None));
    }

    [Fact]
    public async Task Verify_weaker_but_valid_params_asks_for_rehash()
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using var argon = new Argon2id([.. "WeakParamPass"u8]) {
            Salt = salt,
            MemorySize = 8192,
            Iterations = 1,
            DegreeOfParallelism = 1
        };
        string encoded = $"$argon2id$v=19$m=8192,t=1,p=1$" + $"{Convert.ToBase64String(salt).TrimEnd('=')}$" + $"{Convert.ToBase64String(await argon.GetBytesAsync(32)).TrimEnd('=')}";

        var hasher = CreateHasher();
        Assert.Equal(HashCheckResult.SuccessRehashNeeded, await hasher.VerifyAsync("WeakParamPass", encoded, CancellationToken.None));
        Assert.Equal(HashCheckResult.Failed, await hasher.VerifyAsync("nope", encoded, CancellationToken.None));
    }

    [Fact]
    public void Timing_equalization_hash_is_cached()
    {
        var hasher = CreateHasher();
        string a = hasher.HashForTimingEqualization();
        string b = hasher.HashForTimingEqualization();

        Assert.Equal(a, b);
        Assert.StartsWith("$argon2id$v=19$", a);
    }
}