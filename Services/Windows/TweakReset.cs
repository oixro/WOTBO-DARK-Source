using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Privileges;
using WOTBO.Services.Tweaks;
using WOTBO.UI;

namespace WOTBO.Services.Windows
{
    /// <summary>
    /// Аварийный сброс: <c>WOTBO.exe --reset-all</c>.
    ///
    /// Откатывает все применённые твики (по бэкапам), возвращает штатный
    /// imageres.dll.mun, если «Синие папки» его подменили, и перезапускает
    /// проводник. Нужен, когда после «полного прохода» система ведёт себя
    /// странно и непонятно, какой именно твик виноват.
    /// </summary>
    public static class TweakReset
    {
        private const string Category = "Reset";

        private static readonly string[] ImageresPaths =
        {
            Path.Combine(AppPaths.Windows, "SystemResources", "imageres.dll.mun"),
            Path.Combine(AppPaths.System32, "imageres.dll"),
        };

        public static void Run()
        {
            try
            {
                Log.Initialize(new AppLogger(AppPaths.LogFilePath));
                AppDiagnostics.WriteSessionHeader("reset-all");
                Log.Info(Category, "=== аварийный сброс твиков ===");
            }
            catch
            {
            }

            PrepareWorkspace();

            var rolled = new List<string>();
            var failed = new List<string>();

            foreach (ITweak tweak in AppServices.TweakCatalog.All)
            {
                try
                {
                    if (!AppServices.Tweaks.IsApplied(tweak.Id))
                    {
                        continue;
                    }

                    using (TweakScope.Rollback(tweak.Id))
                    {
                        tweak.Rollback(AppServices.TweakContext);
                    }

                    rolled.Add(tweak.Id);
                    Log.Info(Category, "откат " + tweak.Id);
                }
                catch (Exception exception)
                {
                    failed.Add(tweak.Id);
                    Log.Error(Category, "не удалось откатить " + tweak.Id, exception);
                }
            }

            RestoreImageres();

            try
            {
                AppServices.Processes.StartCaptured("taskkill /f /im explorer.exe & timeout /t 2 & explorer.exe");
            }
            catch (Exception exception)
            {
                Log.Error(Category, "не удалось перезапустить explorer", exception);
            }

            var text = new StringBuilder();
            text.AppendLine("Откатано твиков: " + rolled.Count + ".");
            text.AppendLine();

            if (rolled.Count > 0)
            {
                text.AppendLine(string.Join(", ", rolled.ToArray()));
                text.AppendLine();
            }

            if (failed.Count > 0)
            {
                text.AppendLine("Не удалось откатить: " + string.Join(", ", failed.ToArray()));
                text.AppendLine();
            }

            text.AppendLine("Перезагрузите компьютер. Если проводник после этого не ожил —");
            text.AppendLine("запустите в командной строке от администратора: sfc /scannow");

            WotboMessageBox.Show(
                text.ToString(),
                "WOTBO — аварийный сброс",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        /// <summary>
        /// Если «Синие папки» подменили imageres, вернуть оригинал. На 11 и
        /// Windows 10 1903+ это .mun, на старых сборках десятки — System32.
        /// </summary>
        private static void RestoreImageres()
        {
            if (!SuperUserProvider.EnsureAvailable(Log.Instance))
            {
                Log.Error(Category, "su.exe недоступен — imageres не восстановлен", null);
                return;
            }

            foreach (string path in ImageresPaths)
            {
                string name = Path.GetFileName(path);
                try
                {
                    string backup = path + "_bak";
                    if (!File.Exists(backup))
                    {
                        continue;
                    }

                    AppServices.Processes.RunSuper(
                        "cmd.exe /c if exist \"" + path + "\" del /f /q \"" + path + "\"" +
                        " & ren \"" + backup + "\" \"" + name + "\"",
                        SuperUserProvider.ExecutablePath);

                    Log.Info(Category, name + " восстановлен из _bak");
                }
                catch (Exception exception)
                {
                    Log.Error(Category, name + " не восстановлен", exception);
                }
            }
        }

        private static void PrepareWorkspace()
        {
            try
            {
                var workspace = AppServices.Workspace;
                workspace.Prepare();
                AppServices.ResourceExtractor.Extract(workspace);
            }
            catch (Exception exception)
            {
                Log.Debug(Category, "рабочая папка не подготовлена: " + exception.Message);
            }
        }
    }
}
