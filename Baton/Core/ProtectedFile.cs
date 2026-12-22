using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Baton.Core
{
    // 현재 Windows 계정만 열 수 있도록 DPAPI로 암호화한 작업 폴더별 설정 파일이다.
    internal static class ProtectedFile
    {
        private const uint ForbidUserInterface = 1;

        internal static string PathFor(string directory, string folder, string extension)
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root) == true)
            {
                throw new IOException("Windows 로컬 앱 데이터 폴더를 찾을 수 없습니다.");
            }
            var absolutePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant();
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(absolutePath)));
            return Path.Combine(root, "Workboard", folder, key + extension);
        }

        internal static byte[] Read(string path)
        {
            byte[] encrypted;
            try
            {
                encrypted = File.ReadAllBytes(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
            return Transform(encrypted, path, false);
        }

        internal static void Write(string path, byte[] bytes)
        {
            var encrypted = Transform(bytes, path, true);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(encrypted);
                    stream.Flush(true);
                }
                File.Move(temporaryPath, path, true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        internal static void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (DirectoryNotFoundException)
            {
            }
        }

        private static byte[] Transform(byte[] bytes, string path, bool protect)
        {
            var entropy = Encoding.UTF8.GetBytes(Path.GetFileNameWithoutExtension(path));
            var inputHandle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            GCHandle entropyHandle = default;
            DataBlob output = default;
            try
            {
                entropyHandle = GCHandle.Alloc(entropy, GCHandleType.Pinned);
                DataBlob input = new() { Length = bytes.Length, Data = inputHandle.AddrOfPinnedObject() };
                DataBlob context = new() { Length = entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };
                bool success;
                if (protect == true)
                {
                    success = CryptProtectData(ref input, 0, ref context, 0, 0, ForbidUserInterface, out output);
                }
                else
                {
                    success = CryptUnprotectData(ref input, 0, ref context, 0, 0, ForbidUserInterface, out output);
                }
                if (success == false)
                {
                    throw new CryptographicException();
                }
                var result = new byte[output.Length];
                Marshal.Copy(output.Data, result, 0, output.Length);
                return result;
            }
            finally
            {
                inputHandle.Free();
                if (entropyHandle.IsAllocated == true)
                {
                    entropyHandle.Free();
                }
                if (output.Data != 0)
                {
                    if (protect == false)
                    {
                        Marshal.Copy(new byte[output.Length], 0, output.Data, output.Length);
                    }
                    LocalFree(output.Data);
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            internal int Length;
            internal nint Data;
        }

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(ref DataBlob input, nint description, ref DataBlob entropy, nint reserved, nint prompt, uint flags, out DataBlob output);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(ref DataBlob input, nint description, ref DataBlob entropy, nint reserved, nint prompt, uint flags, out DataBlob output);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern nint LocalFree(nint memory);
    }
}
