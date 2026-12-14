using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Пакет regpack: w10/w11 AIO, folder network, REG_AIO.</summary>
    public sealed class RegpackTweak : TweakBase
    {
        public override string Id
        {
            get { return "main.regpack"; }
        }

        public override string Category
        {
            get { return "Main"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            return context.Store.IsApplied(Id)
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            bool win10 = context.WindowsVersion.Detect().IsWindows10;
            string root = context.Workspace.Regpack;

            if (win10)
            {
                RunReg(context, Path.Combine(root, "w10", "w10_AIO.reg"), false, true);
            }
            else
            {
                RunReg(context, Path.Combine(root, "w11", "w11_AIO.reg"), true, true);
            }

            RunReg(context, Path.Combine(root, "foldernetworkX.reg"), true, true);
            RunReg(context, Path.Combine(root, "REG_AIO.reg"), false, true);

            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.VideoSettings,
                RegistryPaths.EnableAutoEnhanceDuringPlayback,
                0,
                RegistryValueKind.DWord);
        }

        public override void Rollback(TweakContext context)
        {
            bool win10 = context.WindowsVersion.Detect().IsWindows10;
            string root = context.Workspace.Regpack;

            if (win10)
            {
                RunReg(context, Path.Combine(root, "w10", "w10_AIO_RESTORE.reg"), false, false);
            }
            else
            {
                // В regpack.zip нет restore\win11widgets_restore.bat — если
                // файла нет, это не ошибка, остальное откатывается бэкапом.
                string widgets = Path.Combine(root, "restore", "win11widgets_restore.bat");
                if (File.Exists(widgets))
                {
                    RunBatch(context, widgets);
                }
                else
                {
                    context.Log.Info("Tweak:main.regpack", "win11widgets_restore.bat отсутствует в архиве — пропуск");
                }

                RunReg(context, Path.Combine(root, "w11", "w11_AIO_RESTORE.reg"), true, false);
            }

            RunReg(context, Path.Combine(root, "foldernetworkX_restore.reg"), true, false);
            RunReg(context, Path.Combine(root, "REG_AIO_RESTORE.reg"), false, false);

            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.VideoSettings,
                RegistryPaths.EnableAutoEnhanceDuringPlayback,
                1,
                RegistryValueKind.DWord);
        }

        private static void RunReg(TweakContext context, string path, bool elevated, bool required)
        {
            if (!File.Exists(path))
            {
                if (required)
                {
                    throw new TweakApplyException("Не найден файл regpack: " + path);
                }

                context.Log.Warn("Tweak:main.regpack", "файл не найден: " + path);
                return;
            }

            context.BackupRegFile(path);
            string command = "regedit.exe /s \"" + path + "\"";
            if (elevated)
            {
                context.Processes.RunSuper(command, context.Workspace.SuExecutable);
                return;
            }

            var result = context.Processes
                .RunAsync("cmd.exe", "/c " + command, 120000, null)
                .GetAwaiter()
                .GetResult();
            if (result.ExitCode != 0)
            {
                throw new TweakApplyException(
                    "regedit завершился с кодом " + result.ExitCode + " для " + path + ": " + result.Text);
            }
        }

        private static void RunBatch(TweakContext context, string path)
        {
            var result = context.Processes
                .RunAsync("cmd.exe", "/c \"" + path + "\"", 120000, null)
                .GetAwaiter()
                .GetResult();
            if (result.ExitCode != 0)
            {
                context.Log.Warn("Tweak:main.regpack", "батник завершился с кодом " + result.ExitCode + ": " + path);
            }
        }
    }
}
