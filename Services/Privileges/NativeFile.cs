using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WOTBO.App.Logging;

namespace WOTBO.Services.Privileges
{
    /// <summary>
    /// Прямые Win32-операции с файлами без запуска cmd.exe/copy/del.
    /// Используются под TrustedInstallerScope для системных файлов.
    /// </summary>
    public static class NativeFile
    {
        public const int ErrorFileNotFound = 2;
        public const int ErrorPathNotFound = 3;
        public const int ErrorAccessDenied = 5;

        private const uint INVALID_FILE_ATTRIBUTES = 0xFFFFFFFF;
        private const uint FILE_ATTRIBUTE_READONLY = 0x00000001;
        private const uint FILE_ATTRIBUTE_HIDDEN = 0x00000002;
        private const uint FILE_ATTRIBUTE_SYSTEM = 0x00000004;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

        private const uint MOVEFILE_REPLACE_EXISTING = 0x00000001;
        private const uint MOVEFILE_WRITE_THROUGH = 0x00000008;

        public static bool Exists(string path)
        {
            return GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES;
        }

        public static void CopyWithAttributes(string source, string target, bool system, bool hidden)
        {
            ClearBlockingAttributes(target);

            if (!CopyFileW(source, target, false))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            uint attributes = GetFileAttributesW(target);
            if (attributes == INVALID_FILE_ATTRIBUTES)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            uint desired = attributes;
            if (hidden)
            {
                desired |= FILE_ATTRIBUTE_HIDDEN;
            }

            if (system)
            {
                desired |= FILE_ATTRIBUTE_SYSTEM;
            }

            if (desired != attributes && !SetFileAttributesW(target, desired))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        public static void DeleteForce(string path)
        {
            uint attributes = GetFileAttributesW(path);
            if (attributes == INVALID_FILE_ATTRIBUTES)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == ErrorFileNotFound || error == ErrorPathNotFound)
                {
                    return;
                }

                throw new Win32Exception(error);
            }

            uint cleared = attributes & ~FILE_ATTRIBUTE_READONLY;
            if (cleared != attributes)
            {
                if (cleared == 0)
                {
                    cleared = FILE_ATTRIBUTE_NORMAL;
                }

                if (!SetFileAttributesW(path, cleared))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
            }

            if (!DeleteFileW(path))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == ErrorFileNotFound || error == ErrorPathNotFound)
                {
                    return;
                }

                throw new Win32Exception(error);
            }
        }

        public static void MoveReplace(string source, string target)
        {
            ClearBlockingAttributes(target);
            if (!MoveFileExW(
                source,
                target,
                MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        public static void MoveNoReplace(string source, string target)
        {
            if (!MoveFileExW(source, target, MOVEFILE_WRITE_THROUGH))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        private static void ClearBlockingAttributes(string path)
        {
            uint attributes = GetFileAttributesW(path);
            if (attributes == INVALID_FILE_ATTRIBUTES)
            {
                return;
            }

            uint cleared = attributes & ~(FILE_ATTRIBUTE_READONLY | FILE_ATTRIBUTE_SYSTEM | FILE_ATTRIBUTE_HIDDEN);
            if (cleared == attributes)
            {
                return;
            }

            if (cleared == 0)
            {
                cleared = FILE_ATTRIBUTE_NORMAL;
            }

            if (!SetFileAttributesW(path, cleared))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CopyFileW(string existingFileName, string newFileName, bool failIfExists);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileExW(string existingFileName, string newFileName, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetFileAttributesW(string fileName, uint fileAttributes);
    }

    /// <summary>
    /// Файловые операции с ленивым переходом на TrustedInstaller: сначала
    /// пробуем от администратора, и только при отказе доступа (код 5)
    /// повторяем под токеном TI. Подходит для иконок в Program Files/Users/Windows.
    /// </summary>
    public static class PrivilegedFile
    {
        public static void CopyWithAttributes(
            IAppLogger log,
            string category,
            string source,
            string target,
            bool system,
            bool hidden)
        {
            IAppLogger logger = log ?? new NullAppLogger();
            string suffix = system ? " (Hidden+System)" : " (Hidden)";
            var watch = Stopwatch.StartNew();

            try
            {
                NativeFile.CopyWithAttributes(source, target, system, hidden);
                logger.Debug(
                    category,
                    "копирование " + target + suffix + " выполнено за " + watch.ElapsedMilliseconds + " мс");
                return;
            }
            catch (Win32Exception exception) when (exception.NativeErrorCode == NativeFile.ErrorAccessDenied)
            {
                logger.Info(
                    category,
                    "нет доступа к " + target + ", повторяю копирование через TrustedInstaller");
            }
            catch (Win32Exception exception)
            {
                logger.Error(
                    category,
                    "не удалось скопировать " + source + " -> " + target + ": "
                    + Win32ErrorText.Describe(exception),
                    exception);
                throw;
            }

            watch.Restart();
            try
            {
                using (TrustedInstaller.Enter(logger, category, "копирование " + target))
                {
                    NativeFile.CopyWithAttributes(source, target, system, hidden);
                }

                logger.Info(
                    category,
                    "[TI] копирование " + source + " -> " + target + suffix
                    + " — выполнено за " + watch.ElapsedMilliseconds + " мс");
            }
            catch (Exception exception)
            {
                logger.Error(
                    category,
                    "[TI] не удалось скопировать " + target + " за " + watch.ElapsedMilliseconds
                    + " мс: " + Win32ErrorText.Describe(exception),
                    exception);
                throw;
            }
        }
    }
}
