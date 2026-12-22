using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Baton.Core;

namespace Baton.Server.Internals
{
    // 원격 서버의 인증서와 접속 키는 다시 시작해도 유지한다. 로컬 전용 서버는 시작할 때마다 새로 만든다.
    internal class ServerIdentity
    {
        public byte[] Certificate { get; set; } = [];
        public string Key { get; set; } = string.Empty;

        internal static string PathFor(string directory)
        {
            return ProtectedFile.PathFor(directory, "Servers", ".identity");
        }

        internal static ServerIdentity Create()
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            CertificateRequest request = new("CN=Baton", key, HashAlgorithmName.SHA256);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(20));
            return new() { Certificate = certificate.Export(X509ContentType.Pkcs12), Key = AccessKey.Create(certificate) };
        }

        internal static ServerIdentity LoadOrCreate(string directory)
        {
            var path = PathFor(directory);
            var bytes = ProtectedFile.Read(path);
            if (bytes != null)
            {
                return JsonSerializer.Deserialize<ServerIdentity>(bytes);
            }
            var identity = Create();
            ProtectedFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(identity));
            return identity;
        }

        // Windows의 TLS 서버는 메모리 전용 개인 키를 사용할 수 없으므로 기본 키 저장 방식으로 연다.
        internal X509Certificate2 OpenCertificate()
        {
            return X509CertificateLoader.LoadPkcs12(Certificate, null);
        }
    }
}
