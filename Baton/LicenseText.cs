using System.Diagnostics;
using System.Text;

namespace Baton
{
    // 파일 하나로 배포하므로 바통과 외부 구성 요소의 라이선스를 실행 파일에 넣는다. 볼 때는 텍스트 파일로 꺼내 기본 편집기로 연다.
    internal static class LicenseText
    {
        private const string ResourcePrefix = "Baton.Licenses.";

        internal static void Open()
        {
            var path = Path.Combine(Path.GetTempPath(), "Baton-Licenses.txt");
            File.WriteAllText(path, Read(), new UTF8Encoding(true));
            using var editor = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private static string Read()
        {
            var assembly = typeof(LicenseText).Assembly;
            StringBuilder text = new();
            foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            {
                using StreamReader reader = new(assembly.GetManifestResourceStream(name));
                text.AppendLine(reader.ReadToEnd().ReplaceLineEndings().TrimEnd());
                text.AppendLine();
                text.AppendLine();
            }
            return text.ToString();
        }
    }
}
