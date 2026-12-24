using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WOTBO.Services.Cleanup
{
    internal struct CleanupMeasure
    {
        public long Bytes;
        public int Files;
    }

    internal struct CleanupDeleteResult
    {
        public long Freed;
        public int Files;
        public int Skipped;

        public static CleanupDeleteResult Empty
        {
            get { return new CleanupDeleteResult(); }
        }
    }

    /// <summary>
    /// Подсчёт и удаление с защитой: не ходим по junction/symlink, не трогаем
    /// личные и системные корни, занятые файлы просто пропускаем.
    /// </summary>
    internal static class CleanupFileOps
    {
        private const int FindExInfoBasic = 1;
        private const int FindExSearchNameMatch = 0;
        private const int FindFirstExLargeFetch = 2;
        private const int Win32FindDataSize = 592;
        private const int OffsetFileAttributes = 0;
        private const int OffsetLastWriteLow = 20;
        private const int OffsetFileSizeHigh = 28;
        private const int OffsetFileSizeLow = 32;
        private const int OffsetFileName = 44;
        private const uint FileAttributeDirectory = 0x10;
        private const uint FileAttributeReparsePoint = 0x400;

        private static readonly IntPtr InvalidFindHandle = new IntPtr(-1);

        private static readonly string[] Protected =
            new[]
        {
            Path.GetPathRoot(CleanupLocations.Windows) ?? @"C:\",
            CleanupLocations.Windows,
            Path.Combine(CleanupLocations.Windows, "System32"),
            Path.Combine(CleanupLocations.Windows, "SysWOW64"),
            CleanupLocations.UserProfile,
            Path.GetDirectoryName(CleanupLocations.UserProfile) ?? string.Empty,
            CleanupLocations.ProgramFiles,
            CleanupLocations.ProgramFilesX86,
            CleanupLocations.ProgramData,
            CleanupLocations.Local,
            CleanupLocations.Roaming,
            CleanupLocations.Downloads,
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        }
        .Where(value => !string.IsNullOrEmpty(value))
        .Select(Normalize)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileExW(
            string name,
            int infoLevel,
            IntPtr findData,
            int searchOp,
            IntPtr searchFilter,
            int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFileW(IntPtr findHandle, IntPtr findData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr findHandle);

        public static bool Exists(string path)
        {
            return !string.IsNullOrEmpty(path)
                && (File.Exists(path) || Directory.Exists(path));
        }

        public static CleanupMeasure Measure(string path, TimeSpan? minAge)
        {
            var result = new CleanupMeasure();
            if (!Exists(path))
            {
                return result;
            }

            string root = SafeFileSystem.TrustedPath(path);
            if (root == null)
            {
                return result;
            }

            DateTime cutoff = Cutoff(minAge);
            try
            {
                if (File.Exists(root))
                {
                    var file = new FileInfo(root);
                    if (file.LastWriteTimeUtc <= cutoff)
                    {
                        result.Bytes = file.Length;
                        result.Files = 1;
                    }

                    return result;
                }

                if (!Directory.Exists(root))
                {
                    return result;
                }

                // Размер и время файла берём из данных каталога FindFirstFileEx,
                // без открытия и без дополнительных запросов атрибутов на каждый
                // файл: сотни тысяч файлов читаются как метаданные, не содержимое.
                long cutoffFileTime = minAge.HasValue ? cutoff.ToFileTimeUtc() : long.MaxValue;
                IntPtr buffer = Marshal.AllocHGlobal(Win32FindDataSize);
                try
                {
                    var stack = new Stack<string>();
                    stack.Push(root);
                    while (stack.Count > 0)
                    {
                        string directory = stack.Pop();
                        IntPtr handle = OpenFind(directory, buffer);
                        if (handle == InvalidFindHandle)
                        {
                            continue;
                        }

                        try
                        {
                            while (true)
                            {
                                uint attributes = (uint)Marshal.ReadInt32(buffer, OffsetFileAttributes);
                                if ((attributes & FileAttributeReparsePoint) == 0)
                                {
                                    if ((attributes & FileAttributeDirectory) != 0)
                                    {
                                        string name = ReadName(buffer);
                                        if (name != "." && name != "..")
                                        {
                                            stack.Push(AppendPath(directory, name));
                                        }
                                    }
                                    else if (ReadFileTime(buffer, OffsetLastWriteLow) <= cutoffFileTime)
                                    {
                                        result.Bytes += ReadFileSize(buffer);
                                        result.Files++;
                                    }
                                }

                                if (!FindNextFileW(handle, buffer))
                                {
                                    break;
                                }
                            }
                        }
                        finally
                        {
                            FindClose(handle);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            catch
            {
                // оставляем то, что успели посчитать
            }

            return result;
        }

        public static CleanupDeleteResult Delete(string path, TimeSpan? minAge)
        {
            var result = new CleanupDeleteResult();
            if (!Exists(path))
            {
                return result;
            }

            string root = SafeFileSystem.TrustedPath(path);
            if (root == null)
            {
                return result;
            }

            try
            {
                Guard(path);
                Guard(root);
            }
            catch
            {
                return result;
            }

            DateTime cutoff = Cutoff(minAge);
            try
            {
                if (File.Exists(root))
                {
                    var file = new FileInfo(root);
                    if (file.LastWriteTimeUtc > cutoff)
                    {
                        return result;
                    }

                    long length = file.Length;
                    if (SafeFileSystem.Delete(root, root))
                    {
                        result.Freed = length;
                        result.Files = 1;
                    }
                    else
                    {
                        result.Skipped++;
                    }

                    return result;
                }

                if (!Directory.Exists(root))
                {
                    return result;
                }

                using (SafeFileSystem.RelativeTreeDeleter deleter =
                    SafeFileSystem.RelativeTreeDeleter.Open(root))
                {
                    if (deleter == null)
                    {
                        return result;
                    }

                    long cutoffFileTime = minAge.HasValue ? cutoff.ToFileTimeUtc() : long.MaxValue;
                    IntPtr buffer = Marshal.AllocHGlobal(Win32FindDataSize);
                    try
                    {
                        DeleteDirectoryContents(
                            deleter, deleter.Root, root, cutoffFileTime, buffer, ref result, false);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
            }
            catch
            {
                // best-effort
                result.Skipped++;
            }

            return result;
        }

        private struct DeleteEntry
        {
            public string Name;
            public long Size;
        }

        private static void DeleteDirectoryContents(
            SafeFileSystem.RelativeTreeDeleter deleter,
            SafeFileHandle directory,
            string directoryPath,
            long cutoffFileTime,
            IntPtr findBuffer,
            ref CleanupDeleteResult result,
            bool deleteSelf)
        {
            var files = new List<DeleteEntry>();
            var subdirectories = new List<string>();
            IntPtr find = OpenFind(directoryPath, findBuffer);
            if (find != InvalidFindHandle)
            {
                try
                {
                    while (true)
                    {
                        uint attributes = (uint)Marshal.ReadInt32(findBuffer, OffsetFileAttributes);
                        if ((attributes & FileAttributeReparsePoint) == 0)
                        {
                            string name = ReadName(findBuffer);
                            if (name != "." && name != "..")
                            {
                                if ((attributes & FileAttributeDirectory) != 0)
                                {
                                    subdirectories.Add(name);
                                }
                                else if (ReadFileTime(findBuffer, OffsetLastWriteLow) <= cutoffFileTime)
                                {
                                    files.Add(new DeleteEntry
                                    {
                                        Name = name,
                                        Size = ReadFileSize(findBuffer),
                                    });
                                }
                            }
                        }

                        if (!FindNextFileW(find, findBuffer))
                        {
                            break;
                        }
                    }
                }
                finally
                {
                    FindClose(find);
                }
            }

            foreach (DeleteEntry file in files)
            {
                if (deleter.DeleteFile(directory, file.Name))
                {
                    result.Freed += file.Size;
                    result.Files++;
                }
                else
                {
                    result.Skipped++;
                }
            }

            foreach (string name in subdirectories)
            {
                using (SafeFileHandle child = deleter.OpenChildDirectory(directory, name))
                {
                    if (child != null)
                    {
                        DeleteDirectoryContents(
                            deleter,
                            child,
                            AppendPath(directoryPath, name),
                            cutoffFileTime,
                            findBuffer,
                            ref result,
                            true);
                    }
                }
            }

            if (deleteSelf)
            {
                deleter.DeleteDirectory(directory);
            }
        }

        /// <summary>Удаляет папку, если после очистки она пуста. Защищённые корни не трогает.</summary>
        public static void RemoveIfEmpty(string path)
        {
            string real = SafeFileSystem.TrustedPath(path);
            if (real == null || !Directory.Exists(real))
            {
                return;
            }

            try
            {
                Guard(real);
            }
            catch
            {
                return;
            }

            SafeFileSystem.Delete(real, real);
        }

        private static IntPtr OpenFind(string directory, IntPtr buffer)
        {
            string pattern = directory.EndsWith("\\", StringComparison.Ordinal)
                ? directory + "*"
                : directory + "\\*";
            if (pattern.Length >= 260 && !pattern.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                pattern = @"\\?\" + pattern;
            }

            return FindFirstFileExW(
                pattern,
                FindExInfoBasic,
                buffer,
                FindExSearchNameMatch,
                IntPtr.Zero,
                FindFirstExLargeFetch);
        }

        private static string ReadName(IntPtr buffer)
        {
            return Marshal.PtrToStringUni(IntPtr.Add(buffer, OffsetFileName)) ?? string.Empty;
        }

        private static long ReadFileTime(IntPtr buffer, int offset)
        {
            long low = (uint)Marshal.ReadInt32(buffer, offset);
            long high = (uint)Marshal.ReadInt32(buffer, offset + 4);
            return (high << 32) | low;
        }

        private static long ReadFileSize(IntPtr buffer)
        {
            long high = (uint)Marshal.ReadInt32(buffer, OffsetFileSizeHigh);
            long low = (uint)Marshal.ReadInt32(buffer, OffsetFileSizeLow);
            return (high << 32) | low;
        }

        private static string AppendPath(string directory, string name)
        {
            return directory.EndsWith("\\", StringComparison.Ordinal)
                ? directory + name
                : directory + "\\" + name;
        }

        private static DateTime Cutoff(TimeSpan? minAge)
        {
            return minAge.HasValue ? DateTime.UtcNow - minAge.Value : DateTime.MaxValue;
        }

        private static string Normalize(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\');
            }
            catch
            {
                return path.TrimEnd('\\');
            }
        }

        private static void Guard(string path)
        {
            string normalized = Normalize(path);
            if (normalized.Length <= 3)
            {
                throw new InvalidOperationException("Отказ: корень диска");
            }

            foreach (string root in Protected)
            {
                if (string.Equals(root, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Отказ: защищённая папка " + path);
                }
            }
        }
    }
}
