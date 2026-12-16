using System;
using System.IO;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Классическая шапка проводника Windows 11.
    ///
    /// Штатная Windows.UI.FileExplorer.dll отвечает за новый XAML-остров
    /// шапки. Если в InProcServer32 указать заведомо несуществующую
    /// библиотеку (маркер <c>wotbo</c>), проводник не поднимает XAML-шапку
    /// и возвращается к классической ленте. Отдельный FixByVlado.dll не нужен.
    /// </summary>
    public sealed class Win11HeaderTweak : TweakBase
    {
        private const string HeaderMarker = "wotbo";
        private static readonly string OriginalDll = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            @"System32\Windows.UI.FileExplorer.dll");

        public override string Id { get { return "ui.win11header"; } }
        public override string Category { get { return "UI"; } }

        private static string InProcPath
        {
            get { return RegistryPaths.Win11HeaderClsid + @"\InProcServer32"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            object current = context.Registry.GetValue(
                RegistryHive.ClassesRoot, InProcPath, string.Empty);
            string value = Convert.ToString(current) ?? string.Empty;

            // Старые версии писали FixByVlado: считаем это применённым
            // состоянием, чтобы откат мог вернуть штатную библиотеку.
            return value.IndexOf(HeaderMarker, StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("FixByVlado", StringComparison.OrdinalIgnoreCase) >= 0
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            context.BackupRegistryKey(RegistryHive.ClassesRoot, RegistryPaths.Win11HeaderClsid);
            context.Registry.WriteValue(
                RegistryHive.ClassesRoot,
                InProcPath,
                string.Empty,
                HeaderMarker,
                RegistryValueKind.String);

            object check = context.Registry.GetValue(RegistryHive.ClassesRoot, InProcPath, string.Empty);
            if (Convert.ToString(check).IndexOf(HeaderMarker, StringComparison.OrdinalIgnoreCase) < 0)
            {
                throw new TweakApplyException(
                    "Не удалось включить классическую шапку: InProcServer32 не изменился.");
            }

            RestartExplorer(context);
        }

        public override void Rollback(TweakContext context)
        {
            // Если бэкапа нет (старая версия), возвращаем системный DLL.
            if (!context.Store.HasBackup(Id))
            {
                context.Registry.WriteValue(
                    RegistryHive.ClassesRoot,
                    InProcPath,
                    string.Empty,
                    OriginalDll,
                    RegistryValueKind.String);
            }

            // Перезапуск Explorer выполняет afterRollback уже после TweakScope.Restore,
            // иначе оболочка стартует со старым значением InProcServer32.
        }

        public static void RestartExplorer(TweakContext context)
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
