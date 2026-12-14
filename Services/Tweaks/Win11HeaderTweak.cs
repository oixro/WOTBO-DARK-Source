using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Возврат старой шапки проводника Windows 11. Требует готовый
    /// FixByVlado.dll: без него запись CLSID ломает проводник, поэтому
    /// твик громко отказывается работать на чистой системе.
    /// </summary>
    public sealed class Win11HeaderTweak : TweakBase
    {
        private static readonly string DefaultDll = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"System32\FixByVlado.dll");
        private static readonly string OriginalDll = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"System32\Windows.UI.FileExplorer.dll");

        public override string Id { get { return "ui.win11header"; } }
        public override string Category { get { return "UI"; } }

        public override TweakState Detect(TweakContext context)
        {
            if (!File.Exists(DefaultDll))
            {
                return TweakState.Unavailable;
            }

            object current = context.Registry.GetValue(
                RegistryHive.ClassesRoot,
                RegistryPaths.Win11HeaderClsid + @"\InProcServer32",
                string.Empty);

            return Convert.ToString(current).IndexOf("FixByVlado", StringComparison.OrdinalIgnoreCase) >= 0
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            if (!File.Exists(DefaultDll))
            {
                throw new TweakApplyException(
                    "Не найден " + DefaultDll + ".\n\n" +
                    "Без этого DLL твик сломает проводник. Скопируйте FixByVlado.dll в System32 и повторите.");
            }

            context.BackupRegistryKey(RegistryHive.ClassesRoot, RegistryPaths.Win11HeaderClsid);
            context.Registry.WriteValue(
                RegistryHive.ClassesRoot,
                RegistryPaths.Win11HeaderClsid + @"\InProcServer32",
                string.Empty,
                DefaultDll,
                RegistryValueKind.String);
            RestartExplorer(context);
        }

        public override void Rollback(TweakContext context)
        {
            // Если бэкапа нет (старая версия), возвращаем системный DLL.
            if (!context.Store.HasBackup(Id))
            {
                context.Registry.WriteValue(
                    RegistryHive.ClassesRoot,
                    RegistryPaths.Win11HeaderClsid + @"\InProcServer32",
                    string.Empty,
                    OriginalDll,
                    RegistryValueKind.String);
            }

            RestartExplorer(context);
        }

        private static void RestartExplorer(TweakContext context)
        {
            try
            {
                context.Processes.RunAsync("taskkill.exe", "/f /im explorer.exe", 10000, null)
                    .GetAwaiter()
                    .GetResult();
            }
            catch
            {
            }

            context.Processes.StartCaptured("explorer.exe");
        }
    }
}
