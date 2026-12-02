using System.Security.Cryptography;
using System.Text;
using Backend.Services.Interfaces;

namespace Backend.Services;

public sealed class RefreshTokenHasher : IRefreshTokenHasher {
    public string Hash(string refreshToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}
