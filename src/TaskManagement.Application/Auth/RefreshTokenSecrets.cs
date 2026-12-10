using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace TaskManagement.Application.Auth;

public static class RefreshTokenSecrets
{
    public const int EncodedLength = 43;

    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(secret));
}
