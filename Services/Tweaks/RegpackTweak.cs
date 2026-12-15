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
                RunReg(context, Path.Combine(root, "w10", "w10_AIO.reg"), true);
            }
            else
            {
                RunReg(context, Path.Combine(root, "w11", "w11_AIO.reg"), true);
            }

            RunReg(context, Path.Combine(root, "foldernetworkX.reg"), true);
            RunReg(context, Path.Combine(root, "REG_AIO.reg"), true);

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
                RunReg(context, Path.Combine(root, "w10", "w10_AIO_RESTORE.reg"), false);
            }
            else
            {
                // В regpack.zip нет win11widgets_restore.bat: на Win11
                // откатываем только существующий w11_AIO_RESTORE.reg.
                // Точные прежние значения (включая виджеты) вернёт бэкап.
                RunReg(context, Path.Combine(root, "w11", "w11_AIO_RESTORE.reg"), false);
            }

            RunReg(context, Path.Combine(root, "foldernetworkX_restore.reg"), false);
            RunReg(context, Path.Combine(root, "REG_AIO_RESTORE.reg"), false);

            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.VideoSettings,
                RegistryPaths.EnableAutoEnhanceDuringPlayback,
                1,
                RegistryValueKind.DWord);
        }

        private static void RunReg(TweakContext context, string path, bool required)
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
            RegistryRegFile.Import(context.Processes, context.Log, "Tweak:main.regpack", path);
        }

    }
}
