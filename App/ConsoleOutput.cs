using System;
using System.Runtime.InteropServices;
using System.Text;

namespace WOTBO.App
{
    /// <summary>
    /// Вывод текста в консоль cmd.exe из WinExe-приложения. У GUI-процесса
    /// своей консоли нет: если stdout не перенаправлен, подключаемся к
    /// консоли родителя, а при перенаправлении пишем в унаследованный поток.
    /// </summary>
    internal static class ConsoleOutput
    {
        private const int AttachParentProcess = -1;
        private const int StdOutputHandle = -11;
        private const uint FileTypeChar = 0x0002;
        private const uint FileTypeUnknown = 0x0000;
        private const uint GenericWrite = 0x40000000;
        private const uint FileShareRead = 0x00000001;
        private const uint FileShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll")]
        private static extern uint GetFileType(IntPtr hFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool WriteConsoleW(
            IntPtr hConsoleOutput,
            string lpBuffer,
            uint nNumberOfCharsToWrite,
            out uint lpNumberOfCharsWritten,
            IntPtr lpReserved);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        public static void Write(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            IntPtr handle = GetStdHandle(StdOutputHandle);
            uint type = GetFileType(handle);

            if (type == FileTypeUnknown)
            {
                if (!AttachConsole(AttachParentProcess))
                {
                    return;
                }

                handle = GetStdHandle(StdOutputHandle);
                type = GetFileType(handle);
            }

            if (handle == IntPtr.Zero || handle == InvalidHandleValue || type == FileTypeUnknown)
            {
                handle = CreateFileW(
                    "CONOUT$",
                    GenericWrite,
                    FileShareRead | FileShareWrite,
                    IntPtr.Zero,
                    OpenExisting,
                    0,
                    IntPtr.Zero);
                type = GetFileType(handle);
            }

            if (handle == IntPtr.Zero || handle == InvalidHandleValue || type == FileTypeUnknown)
            {
                return;
            }

            if (type == FileTypeChar)
            {
                WriteConsole(handle, text);
                return;
            }

            byte[] bytes = Encoding.UTF8.GetBytes(text);
            uint written;
            WriteFile(handle, bytes, (uint)bytes.Length, out written, IntPtr.Zero);
        }

        private static void WriteConsole(IntPtr handle, string text)
        {
            // WriteConsoleW пишет символы Unicode напрямую, поэтому кириллица
            // не зависит от кодовой страницы console. Длинный текст режем на
            // части, чтобы не упереться в лимит одного вызова.
            int offset = 0;
            while (offset < text.Length)
            {
                int count = Math.Min(4096, text.Length - offset);
                uint written;
                if (!WriteConsoleW(
                    handle,
                    text.Substring(offset, count),
                    (uint)count,
                    out written,
                    IntPtr.Zero)
                    || written == 0)
                {
                    return;
                }

                offset += (int)written;
            }
        }
    }
}
