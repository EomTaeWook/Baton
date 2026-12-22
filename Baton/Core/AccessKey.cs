using System.Buffers.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Baton.Core
{
    // 접속 키 앞 32바이트는 서버 인증서의 SHA-256이고 뒤 32바이트는 난수다. 키 하나로 서버와 클라이언트를 서로 확인한다.
    internal static class AccessKey
    {
        private const int FingerprintLength = 32;
        private const int SecretLength = 32;

        internal static string Create(X509Certificate2 certificate)
        {
            byte[] key = [.. SHA256.HashData(certificate.RawData), .. RandomNumberGenerator.GetBytes(SecretLength)];
            return Base64Url.EncodeToString(key);
        }

        internal static bool IsValid(string key)
        {
            if (Base64Url.IsValid(key.AsSpan(), out var length) == false)
            {
                return false;
            }
            return length == FingerprintLength + SecretLength;
        }

        internal static byte[] ReadFingerprint(string key)
        {
            return Base64Url.DecodeFromChars(key)[..FingerprintLength];
        }

        internal static bool Matches(string supplied, string expected)
        {
            if (string.IsNullOrEmpty(expected) == true)
            {
                return false;
            }
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied ?? string.Empty), Encoding.UTF8.GetBytes(expected));
        }
    }
}
