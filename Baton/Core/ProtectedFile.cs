using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Baton.Core
{
    // 지금 계정만 열 수 있는 작업 폴더별 설정 파일이다. Windows에서는 DPAPI로 암호화하고, 리눅스에서는 암호화 없이 파일 권한으로 막는다.
    internal static class ProtectedFile
    {
        private const uint ForbidUserInterface = 1;

        internal static string PathFor(string directory, string folder, string extension)
        {
            var absolutePath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            // 리눅스에서는 대소문자만 다른 경로도 서로 다른 폴더다.
            if (OperatingSystem.IsWindows() == true)
            {
                absolutePath = absolutePath.ToUpperInvariant();
            }
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(absolutePath)));
            return Path.Combine(DataFolder.DirectoryPath, folder, key + extension);
        }

        internal static void CreateFolder(string path)
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(path);
                return;
            }
            Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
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
            CreateFolder(Path.GetDirectoryName(path));
            var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }
            try
            {
                using (FileStream stream = new(temporaryPath, options))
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
            if (OperatingSystem.IsWindows() == false)
            {
                return bytes;
            }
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
