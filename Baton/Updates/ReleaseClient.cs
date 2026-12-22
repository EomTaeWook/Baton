using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Baton.Localization;

namespace Baton.Updates
{
    // GitHub의 최신 정식 릴리스를 찾고 Baton.exe를 내려받는다. 사용자와 보드의 정보는 보내지 않는다.
    internal static class ReleaseClient
    {
        internal const string PageAddress = "https://github.com/EomTaeWook/Baton/releases/latest";
        private const string QueryAddress = "https://api.github.com/repos/EomTaeWook/Baton/releases/latest";
        private const string DownloadAddress = "https://github.com/EomTaeWook/Baton/releases/download";
        private const string AssetName = "Baton.exe";
        private const string HashPrefix = "sha256:";
        private static readonly HttpClient Client = CreateClient();

        internal static Version CurrentVersion { get; } = Version.Parse(typeof(ReleaseClient).Assembly.GetName().Version.ToString(3));

        // 정식 릴리스가 없으면 null이다.
        internal static async Task<AppRelease> FindLatestAsync(CancellationToken cancellationToken)
        {
            using var response = await Client.GetAsync(QueryAddress, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return ReadRelease(document.RootElement);
        }

        internal static async Task DownloadAsync(AppRelease release, string path, IProgress<int> progress, CancellationToken cancellationToken)
        {
            using var response = await Client.GetAsync(release.Address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using FileStream target = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long received = 0;
            var reported = 0;
            while (true)
            {
                var count = await source.ReadAsync(buffer, cancellationToken);
                if (count == 0)
                {
                    break;
                }
                received += count;
                if (received > release.Size)
                {
                    break;
                }
                hash.AppendData(buffer, 0, count);
                await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                var percentage = (int)(received * 100 / release.Size);
                if (percentage > reported)
                {
                    reported = percentage;
                    progress.Report(percentage);
                }
            }
            if (received != release.Size)
            {
                throw new InvalidDataException(StringHelper.GetString("Update.FileMismatch"));
            }
            if (string.Equals(Convert.ToHexString(hash.GetHashAndReset()), release.Hash, StringComparison.OrdinalIgnoreCase) == false)
            {
                throw new InvalidDataException(StringHelper.GetString("Update.FileMismatch"));
            }
        }

        private static AppRelease ReadRelease(JsonElement release)
        {
            var tag = release.GetProperty("tag_name").GetString();
            if (Version.TryParse(tag.TrimStart('v'), out var version) == false)
            {
                throw new InvalidDataException(StringHelper.GetString("Update.ReleaseInvalid"));
            }
            // 릴리스 태그는 v1.0.1 형식이다. 자릿수가 다르면 지금 버전과 비교할 수 없다.
            if (string.Create(CultureInfo.InvariantCulture, $"v{version.Major}.{version.Minor}.{version.Build}") != tag)
            {
                throw new InvalidDataException(StringHelper.GetString("Update.ReleaseInvalid"));
            }
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != AssetName)
                {
                    continue;
                }
                var digest = asset.GetProperty("digest").GetString() ?? string.Empty;
                if (digest.StartsWith(HashPrefix, StringComparison.Ordinal) == true)
                {
                    return new() { Version = version, Address = $"{DownloadAddress}/{tag}/{AssetName}", Size = asset.GetProperty("size").GetInt64(), Hash = digest[HashPrefix.Length..] };
                }
            }
            throw new InvalidDataException(StringHelper.GetString("Update.ReleaseInvalid"));
        }

        private static HttpClient CreateClient()
        {
            // 내려받기에서는 응답이 시작될 때까지만 이 시간을 적용한다. 받는 동안에는 사용자가 취소할 수 있다.
            HttpClient client = new() { Timeout = TimeSpan.FromSeconds(30) };
            // GitHub API는 User-Agent가 없는 요청을 거절한다.
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Baton");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return client;
        }
    }
}
