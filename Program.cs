using System;
using System.IO;
using System.Windows.Forms;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Logging;
using WOTBO.Services.Tweaks;

namespace WOTBO
{
    internal static class Program
    {
        /// <summary>Главная точка входа для приложения.</summary>
        [STAThread]
        private static void Main()
        {
            string[] commandLine = Environment.GetCommandLineArgs();
            if (CommandLineHelp.IsHelpRequested(commandLine))
            {
                ConsoleOutput.Write(CommandLineHelp.GetText());
                return;
            }

            WOTBO.UI.AppTheme.Initialize();

            if (LogViewerArguments.IsViewer(commandLine))
            {
                LogViewerProcess.Run(LogViewerArguments.GetLogFilePath(commandLine, AppPaths.LogFilePath));
                return;
            }

            if (IsServiceMode())
            {
                Services.Defender.DefenderServiceHost.RunAsService();
                return;
            }

            string safeProgressPhase;
            if (TryGetSafeProgressPhase(out safeProgressPhase))
            {
                if (!Services.Defender.DefenderStatus.IsSafeModeBoot())
                {
                    return;
                }

                bool createdNew;
                using (var mutex = new System.Threading.Mutex(
                    true,
                    @"Local\WOTBO_DefenderSafeProgress",
                    out createdNew))
                {
                    if (!createdNew)
                    {
                        return;
                    }

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new WOTBO.UI.DefenderSafeModeProgressForm(safeProgressPhase));
                }

                return;
            }

            string tweakTestId;
            if (TryGetTweakTestId(out tweakTestId))
            {
                RunTweakTest(tweakTestId);
                return;
            }

            string programTestKey;
            if (TryGetProgramTestKey(out programTestKey))
            {
                RunProgramTest(programTestKey);
                return;
            }

            string screenshotDirectory;
            float screenshotScale;
            if (TryGetScreenshotMode(out screenshotDirectory, out screenshotScale))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                MainForm.ScreenshotMode = true;

                using (var form = new MainForm())
                {
                    // Полноценный цикл сообщений вместо ручного DoEvents:
                    // иначе у async-загрузки вкладок нет WinForms-контекста
                    // синхронизации и продолжения падают в пул потоков.
                    var start = new Timer { Interval = 5000 };
                    start.Tick += delegate
                    {
                        start.Stop();
                        form.ExportScreenshots(screenshotDirectory, screenshotScale);
                        form.Close();
                    };
                    form.Tag = start;
                    start.Start();
                    Application.Run(form);
                }

                return;
            }

            if (HasArgument("--fix-explorer"))
            {
                WOTBO.Services.Windows.ExplorerRecovery.Run();
                return;
            }

            if (HasArgument("--reset-all"))
            {
                WOTBO.Services.Windows.TweakReset.Run();
                return;
            }

            string resultMode;
            if (TryGetResultMode(out resultMode))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new WOTBO.UI.DefenderResultForm(resultMode));
                return;
            }

            if (!SingleInstanceCoordinator.AcquireOrTakeOver())
            {
                WOTBO.UI.WotboMessageBox.Show(
                    "WOTBO уже запущен.",
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            AppBootstrap.Run();
        }

        /// <summary>
        /// <c>WOTBO.exe --defender-safe-progress</c> — окно прогресса
        /// отключения/восстановления Defender в безопасном режиме.
        /// </summary>
        private static bool TryGetSafeProgressPhase(out string phase)
        {
            phase = null;
            string requested;
            if (!Services.Defender.DefenderProgressArguments.TryGetPhase(
                Environment.GetCommandLineArgs(),
                out requested))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(requested))
            {
                phase = requested;
                return true;
            }

            string fromState = null;
            try
            {
                Services.Defender.DefenderRunResult state = Services.Defender.DefenderEngine.ReadState();
                if (state != null)
                {
                    fromState = Services.Defender.DefenderProgressArguments.NormalizePhase(state.Phase);
                }
            }
            catch
            {
            }

            if (!string.IsNullOrEmpty(fromState))
            {
                phase = fromState;
                return true;
            }

            phase = Services.Defender.DefenderProgressArguments.NormalizePhase(
                Services.Defender.DefenderServiceControl.ReadPhase());
            if (string.IsNullOrEmpty(phase))
            {
                phase = Services.Defender.DefenderEngine.PhaseApply;
            }

            return true;
        }

        /// <summary>
        /// <c>WOTBO.exe --tweak-test &lt;id&gt;</c> — служебная проверка одного
        /// твика: detect → apply → detect → rollback → detect. Пишет результат
        /// в <c>%TEMP%\wotbo-tweak-test.txt</c>. Нужна для проверки новых
        /// твиков без кликов по форме.
        /// </summary>
        private static bool TryGetTweakTestId(out string id)
        {
            id = null;
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--tweak-test", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                id = i + 1 < args.Length ? args[i + 1] : null;
                return !string.IsNullOrEmpty(id);
            }

            return false;
        }

        private static void RunTweakTest(string id)
        {
            string file = Path.Combine(Path.GetTempPath(), "wotbo-tweak-test.txt");
            var lines = new System.Collections.Generic.List<string>();

            try
            {
                Log.InitializeFile(AppPaths.LogFilePath);
                AppDiagnostics.WriteSessionHeader("tweak-test");

                AppServices.Workspace.Prepare();
                AppServices.ResourceExtractor.Extract(AppServices.Workspace);

                TweakContext context = AppServices.TweakContext;
                ITweak tweak = AppServices.TweakCatalog.Get(id);

                lines.Add("id=" + id);
                lines.Add("before=" + tweak.Detect(context));

                using (TweakScope.Apply(id))
                {
                    tweak.Apply(context);
                }

                lines.Add("after=" + tweak.Detect(context));
                lines.Add("applied=" + AppServices.Tweaks.IsApplied(id));

                using (TweakScope.Rollback(id))
                {
                    tweak.Rollback(context);
                }

                lines.Add("rollback=" + tweak.Detect(context));
                lines.Add("stateAfterRollback=" + AppServices.Tweaks.IsApplied(id));
            }
            catch (Exception exception)
            {
                lines.Add("error=" + exception);
            }
            finally
            {
                File.WriteAllLines(file, lines);
            }
        }

        /// <summary>
        /// <c>WOTBO.exe --program-test &lt;key&gt;</c> — проверить получение
        /// свежей ссылки на программу. Пишет URL в
        /// <c>%TEMP%\wotbo-program-test.txt</c>.
        /// </summary>
        private static bool TryGetProgramTestKey(out string key)
        {
            key = null;
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--program-test", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                key = i + 1 < args.Length ? args[i + 1] : null;
                return !string.IsNullOrEmpty(key);
            }

            return false;
        }

        private static void RunProgramTest(string key)
        {
            string file = Path.Combine(Path.GetTempPath(), "wotbo-program-test.txt");

            try
            {
                Log.InitializeFile(AppPaths.LogFilePath);
                AppDiagnostics.WriteSessionHeader("program-test");
                string url = AppServices.LatestVersions
                    .GetProgramUrlAsync(key)
                    .GetAwaiter()
                    .GetResult();

                File.WriteAllText(file, "key=" + key + "\r\nurl=" + (url ?? "<null>"));
            }
            catch (Exception exception)
            {
                File.WriteAllText(file, "key=" + key + "\r\nerror=" + exception);
            }
        }

        /// <summary>
        /// <c>WOTBO.exe --export-screenshots &lt;dir&gt; [scale]</c> — сохранить
        /// по одному PNG на каждый раздел (для сайта).
        /// </summary>
        private static bool TryGetScreenshotMode(out string directory, out float scale)
        {
            directory = null;
            scale = 1f;
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--export-screenshots", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                directory = i + 1 < args.Length ? args[i + 1] : "screenshots";
                if (i + 2 < args.Length)
                {
                    float.TryParse(
                        args[i + 2],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out scale);
                }

                return true;
            }

            return false;
        }

        private static void PumpMessages(int milliseconds)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
        }

        /// <summary>
        /// <c>WOTBO.exe --defender-result apply|restore</c> — окно результата
        /// после автоматической перезагрузки, без запуска основного окна.
        /// </summary>
        private static bool TryGetResultMode(out string mode)
        {
            mode = null;
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--defender-result", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                mode = i + 1 < args.Length ? args[i + 1] : "apply";
                return true;
            }

            return false;
        }

        private static bool HasArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsServiceMode()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(
                    args[i],
                    Services.Defender.DefenderServiceHost.ServiceArgument,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
