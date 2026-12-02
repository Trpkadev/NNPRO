using System.Security.Cryptography;
using System.Text;
using Backend.Services.Collaborators.Interfaces;

namespace Backend.Services.Collaborators;

public sealed class RefreshTokenHasher : IRefreshTokenHasher {
    public string Hash(string refreshToken) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}