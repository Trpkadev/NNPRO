using Backend.Services.Collaborators;

namespace Backend.Tests;

public class RefreshTokenHasherTests {
    [Fact]
    public void Hash_is_stable_uppercase_sha256_hex()
    {
        var hasher = new RefreshTokenHasher();

        string a = hasher.Hash("sample-refresh-token");
        string b = hasher.Hash("sample-refresh-token");
        string other = hasher.Hash("different-token");

        Assert.Equal(a, b);
        Assert.NotEqual(a, other);
        Assert.Equal(64, a.Length);
        Assert.Equal(a.ToUpperInvariant(), a);
    }
}