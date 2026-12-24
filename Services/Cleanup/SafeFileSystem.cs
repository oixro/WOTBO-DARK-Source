using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WOTBO.Services.Cleanup
{
    /// <summary>
    /// Проверки и удаление через handle, а не по строке пути: junction или
    /// symlink нельзя подсунуть между проверкой и удалением.
    /// </summary>
    internal static class SafeFileSystem
    {
        private const uint DeleteAccess = 0x00010000;
        private const uint ReadAttributes = 0x80;
        private const uint WriteAttributes = 0x100;
        private const uint FileListDirectory = 0x00000001;
        private const uint FileTraverse = 0x00000020;
        private const uint Synchronize = 0x00100000;
        private const uint ShareAll = 0x1 | 0x2 | 0x4;
        private const uint OpenExisting = 3;
        private const uint BackupSemantics = 0x02000000;
        private const uint OpenReparsePoint = 0x00200000;
        private const int FileDispositionInfo = 4;
        private const int FileDispositionInfoEx = 21;
        private const uint DispositionDelete = 0x1;
        private const uint DispositionPosix = 0x2;
        private const uint DispositionIgnoreReadOnly = 0x10;

        private const uint FileDirectoryFile = 0x00000001;
        private const uint FileNonDirectoryFile = 0x00000040;
        private const uint FileSynchronousIoNonAlert = 0x00000020;
        private const uint ObjCaseInsensitive = 0x40;
        private const uint FileOpen = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct UnicodeString
        {
            public ushort Length;
            public ushort MaximumLength;
            public IntPtr Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ObjectAttributes
        {
            public int Length;
            public IntPtr RootDirectory;
            public IntPtr ObjectName;
            public uint Attributes;
            public IntPtr SecurityDescriptor;
            public IntPtr SecurityQualityOfService;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoStatusBlock
        {
            public IntPtr Status;
            public IntPtr Information;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint FileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
            public uint VolumeSerialNumber;
            public uint FileSizeHigh;
            public uint FileSizeLow;
            public uint NumberOfLinks;
            public uint FileIndexHigh;
            public uint FileIndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(
            SafeFileHandle handle, StringBuilder path, uint length, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetLongPathNameW(
            string shortPath, StringBuilder longPath, uint length);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(
            SafeFileHandle handle, int infoClass, ref uint info, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(
            SafeFileHandle handle, int infoClass, ref byte info, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(
            SafeFileHandle handle, out ByHandleFileInformation info);

        [DllImport("ntdll.dll")]
        private static extern int NtCreateFile(
            out IntPtr fileHandle,
            uint desiredAccess,
            ref ObjectAttributes objectAttributes,
            out IoStatusBlock ioStatusBlock,
            ref long allocationSize,
            uint fileAttributes,
            uint shareAccess,
            uint createDisposition,
            uint createOptions,
            IntPtr eaBuffer,
            uint eaLength);

        private static SafeFileHandle Open(string path, bool forDelete)
        {
            return CreateFileW(
                @"\\?\" + path,
                ReadAttributes | (forDelete ? DeleteAccess | WriteAttributes : 0),
                ShareAll,
                IntPtr.Zero,
                OpenExisting,
                BackupSemantics | OpenReparsePoint,
                IntPtr.Zero);
        }

        private static string FinalPath(SafeFileHandle handle)
        {
            var buffer = new StringBuilder(1024);
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0)
            {
                return null;
            }

            if (length > buffer.Capacity)
            {
                buffer = new StringBuilder((int)length + 1);
                length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0 || length > buffer.Capacity)
                {
                    return null;
                }
            }

            string text = buffer.ToString();
            if (text.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            {
                return @"\\" + text.Substring(8);
            }

            return text.StartsWith(@"\\?\", StringComparison.Ordinal) ? text.Substring(4) : text;
        }

        private static string LongPath(string path)
        {
            string full = System.IO.Path.GetFullPath(path);
            var buffer = new StringBuilder(1024);
            uint length = GetLongPathNameW(@"\\?\" + full, buffer, (uint)buffer.Capacity);
            if (length == 0 || length > buffer.Capacity)
            {
                return null;
            }

            string text = buffer.ToString();
            return text.StartsWith(@"\\?\", StringComparison.Ordinal) ? text.Substring(4) : text;
        }

        private static string Trim(string path)
        {
            return path.Length > 3 ? path.TrimEnd('\\') : path;
        }

        private static bool SetDisposition(SafeFileHandle handle)
        {
            uint flags = DispositionDelete | DispositionPosix | DispositionIgnoreReadOnly;
            if (SetFileInformationByHandle(handle, FileDispositionInfoEx, ref flags, sizeof(uint)))
            {
                return true;
            }

            // FAT и некоторые сетевые ФС знают только старый вызов.
            byte delete = 1;
            return SetFileInformationByHandle(handle, FileDispositionInfo, ref delete, 1);
        }

        /// <summary>
        /// Реальный путь, если ни один компонент пути не является junction/symlink
        /// и сам элемент не ссылка. Иначе null — такой путь не трогаем.
        /// </summary>
        public static string TrustedPath(string path)
        {
            try
            {
                string expected = LongPath(path);
                if (expected == null)
                {
                    return null;
                }

                using (SafeFileHandle handle = Open(expected, false))
                {
                    if (handle.IsInvalid)
                    {
                        return null;
                    }

                    string real = FinalPath(handle);
                    if (real == null
                        || !string.Equals(Trim(real), Trim(expected), StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    if ((System.IO.File.GetAttributes(expected) & System.IO.FileAttributes.ReparsePoint) != 0)
                    {
                        return null;
                    }

                    return Trim(real);
                }
            }
            catch
            {
                return null;
            }
        }

        public static bool IsInside(string real, string root)
        {
            return string.Equals(real, root, StringComparison.OrdinalIgnoreCase)
                || real.StartsWith(root.EndsWith("\\") ? root : root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Удаляет файл или пустую папку, только если она реально лежит внутри
        /// trustedRoot. Проверка и удаление идут через один handle.
        /// </summary>
        public static bool Delete(string path, string trustedRoot)
        {
            try
            {
                using (SafeFileHandle handle = Open(System.IO.Path.GetFullPath(path), true))
                {
                    if (handle.IsInvalid)
                    {
                        return false;
                    }

                    string real = FinalPath(handle);
                    if (real == null || !IsInside(Trim(real), trustedRoot))
                    {
                        return false;
                    }

                    return SetDisposition(handle);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Удаление дерева через handle каталога: потомки открываются
        /// относительно проверенного handle, а не по полному пути, поэтому
        /// подмена папки на junction во время очистки не выведет удаление
        /// за пределы trustedRoot и не требует FinalPath на каждый файл.
        /// </summary>
        internal sealed class RelativeTreeDeleter : IDisposable
        {
            private readonly SafeFileHandle _root;
            private readonly IntPtr _nameBuffer;
            private readonly IntPtr _unicodeBuffer;

            private RelativeTreeDeleter(SafeFileHandle root)
            {
                _root = root;
                _nameBuffer = Marshal.AllocHGlobal(1024);
                _unicodeBuffer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(UnicodeString)));
            }

            public SafeFileHandle Root
            {
                get { return _root; }
            }

            public static RelativeTreeDeleter Open(string root)
            {
                try
                {
                    SafeFileHandle handle = CreateFileW(
                        @"\\?\" + root,
                        FileListDirectory | FileTraverse | ReadAttributes | Synchronize,
                        ShareAll,
                        IntPtr.Zero,
                        OpenExisting,
                        BackupSemantics | OpenReparsePoint,
                        IntPtr.Zero);
                    if (handle.IsInvalid)
                    {
                        handle.Dispose();
                        return null;
                    }

                    ByHandleFileInformation info;
                    if (!GetFileInformationByHandle(handle, out info)
                        || (info.FileAttributes & (uint)System.IO.FileAttributes.Directory) == 0
                        || (info.FileAttributes & (uint)System.IO.FileAttributes.ReparsePoint) != 0)
                    {
                        handle.Dispose();
                        return null;
                    }

                    string real = FinalPath(handle);
                    if (real == null || !string.Equals(Trim(real), root, StringComparison.OrdinalIgnoreCase))
                    {
                        handle.Dispose();
                        return null;
                    }

                    return new RelativeTreeDeleter(handle);
                }
                catch
                {
                    return null;
                }
            }

            public SafeFileHandle OpenChildDirectory(SafeFileHandle parent, string name)
            {
                IntPtr raw;
                if (!OpenRelative(
                    parent,
                    name,
                    FileListDirectory | FileTraverse | ReadAttributes | DeleteAccess | Synchronize,
                    FileDirectoryFile,
                    out raw))
                {
                    return null;
                }

                var handle = new SafeFileHandle(raw, true);
                ByHandleFileInformation info;
                if (!GetFileInformationByHandle(handle, out info)
                    || (info.FileAttributes & (uint)System.IO.FileAttributes.Directory) == 0
                    || (info.FileAttributes & (uint)System.IO.FileAttributes.ReparsePoint) != 0)
                {
                    handle.Dispose();
                    return null;
                }

                return handle;
            }

            public bool DeleteFile(SafeFileHandle parent, string name)
            {
                IntPtr raw;
                if (!OpenRelative(
                    parent,
                    name,
                    DeleteAccess | ReadAttributes | WriteAttributes | Synchronize,
                    FileNonDirectoryFile,
                    out raw))
                {
                    return false;
                }

                using (var handle = new SafeFileHandle(raw, true))
                {
                    return SetDisposition(handle);
                }
            }

            public bool DeleteDirectory(SafeFileHandle directory)
            {
                return SetDisposition(directory);
            }

            public void Dispose()
            {
                _root.Dispose();
                Marshal.FreeHGlobal(_nameBuffer);
                Marshal.FreeHGlobal(_unicodeBuffer);
            }

            private bool OpenRelative(
                SafeFileHandle parent,
                string name,
                uint access,
                uint options,
                out IntPtr handle)
            {
                handle = IntPtr.Zero;
                int charCount = name.Length;
                if (charCount == 0 || charCount > 255)
                {
                    return false;
                }

                for (int i = 0; i < charCount; i++)
                {
                    Marshal.WriteInt16(_nameBuffer, i * 2, (short)name[i]);
                }

                Marshal.WriteInt16(_nameBuffer, charCount * 2, 0);
                ushort length = (ushort)(charCount * 2);
                var unicode = new UnicodeString
                {
                    Length = length,
                    MaximumLength = (ushort)(length + 2),
                    Buffer = _nameBuffer,
                };
                Marshal.StructureToPtr(unicode, _unicodeBuffer, false);

                var attributes = new ObjectAttributes
                {
                    Length = Marshal.SizeOf(typeof(ObjectAttributes)),
                    RootDirectory = parent.DangerousGetHandle(),
                    ObjectName = _unicodeBuffer,
                    Attributes = ObjCaseInsensitive,
                };
                IoStatusBlock status;
                long allocationSize = 0;
                int result = NtCreateFile(
                    out handle,
                    access,
                    ref attributes,
                    out status,
                    ref allocationSize,
                    0,
                    ShareAll,
                    FileOpen,
                    options | OpenReparsePoint | FileSynchronousIoNonAlert,
                    IntPtr.Zero,
                    0);
                if (result < 0)
                {
                    handle = IntPtr.Zero;
                    return false;
                }

                return true;
            }
        }
    }
}
