using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using TaskManagement.Application.Auth;

namespace TaskManagement.Api.Auth;

public sealed class AspNetPasswordService : IPasswordService
{
    private const string Context = "TaskManagement";
    private readonly PasswordHasher<string> _hasher = new();
    private readonly string _dummyHash;

    public AspNetPasswordService() => _dummyHash = Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    public string Hash(string password) => _hasher.HashPassword(Context, password);

    public bool Verify(string? hash, string password)
    {
        var result = _hasher.VerifyHashedPassword(Context, hash ?? _dummyHash, password);
        return hash is not null && result != PasswordVerificationResult.Failed;
    }
}
