using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;
using WOTBO.App.Logging;

namespace WOTBO.App
{
    /// <summary>
    /// Одна строка состояния системы в начале каждого запуска. По ней можно
    /// понять, на какой Windows, с какими правами и в каком режиме работала
    /// программа, не переспрашивая пользователя.
    /// </summary>
    public static class AppDiagnostics
    {
        public static void WriteSessionHeader(string mode)
        {
            try
            {
                Version version = Assembly.GetEntryAssembly() == null
                    ? null
                    : Assembly.GetEntryAssembly().GetName().Version;

                string build = ReadVersion("CurrentBuild");
                string display = ReadVersion("DisplayVersion");
                string ubr = ReadVersion("UBR");

                bool admin = false;
                try
                {
                    admin = new WindowsPrincipal(WindowsIdentity.GetCurrent())
                        .IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch
                {
                }

                string dpi = "?";
                try
                {
                    using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                    {
                        dpi = graphics.DpiX.ToString("0", CultureInfo.InvariantCulture);
                    }
                }
                catch
                {
                }

                Process process = Process.GetCurrentProcess();

                Log.Info("Session", "=== WOTBO " + (version ?? new Version(0, 0)) + " ===");
                Log.Info("Session", "mode=" + mode + ", pid=" + process.Id + ", session=" + process.SessionId);
                Log.Info("Session", "os=" + Environment.OSVersion.VersionString
                    + ", build=" + build + "." + ubr + ", display=" + display);
                Log.Info("Session", "arch=" + (Environment.Is64BitOperatingSystem ? "x64" : "x86")
                    + ", process64=" + Environment.Is64BitProcess + ", admin=" + admin);
                Log.Info("Session", "dotnet=" + Environment.Version
                    + ", culture=" + CultureInfo.CurrentCulture.Name
                    + ", ui=" + CultureInfo.CurrentUICulture.Name);
                Log.Info("Session", "screen="
                    + (Screen.PrimaryScreen == null ? "?" : Screen.PrimaryScreen.Bounds.ToString())
                    + ", dpi=" + dpi);
                Log.Info("Session", "exe=" + Application.ExecutablePath
                    + ", cwd=" + Environment.CurrentDirectory);
                Log.Info("Session", "command=" + Environment.CommandLine);
                Log.Info("Session", "log=" + Log.Instance.FilePath);
            }
            catch (Exception exception)
            {
                Log.Warn("Session", "не удалось записать диагностику: " + exception.Message);
            }
        }

        private static string ReadVersion(string name)
        {
            try
            {
                using (RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    object value = key == null ? null : key.GetValue(name);
                    return value == null
                        ? "?"
                        : Convert.ToString(value, CultureInfo.InvariantCulture);
                }
            }
            catch
            {
                return "?";
            }
        }
    }
}
