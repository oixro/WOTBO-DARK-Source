using System;
using System.Collections.Specialized;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO.App.Logging;

namespace WOTBO.App
{
    /// <summary>Запуск приложения и глобальные обработчики исключений.</summary>
    public static class AppBootstrap
    {
        private const int VkControl = 0x11;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        /// <summary>
        /// Ctrl был зажат в момент старта процесса. Флаг снимается
        /// сразу при входе, чтобы не зависеть от того, когда пользователь
        /// отпустит клавишу.
        /// </summary>
        public static bool CtrlHeldAtLaunch { get; private set; }

        public static void Run()
        {
            CtrlHeldAtLaunch = (GetAsyncKeyState(VkControl) & 0x8000) != 0;

            Log.Initialize(new AppLogger(AppPaths.LogFilePath));
            AppDiagnostics.WriteSessionHeader("gui");
            Log.Debug("Startup", "процесс стартовал, лог инициализирован");
            if (CtrlHeldAtLaunch)
            {
                Log.Info("App", "запуск с зажатым Ctrl: EULA и Defender будут применены автоматически");
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            Application.Run(new MainForm());
        }

        private static void OnThreadException(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            Log.Error("App", "Необработанное исключение UI-потока", e.Exception);

            if (e.Exception is WebException webException &&
                webException.Message.Contains("Соединение было неожиданно закрыто"))
            {
                MessageBox.Show(
                    "Ошибка: Соединение было неожиданно закрыто. Попробуйте позже.",
                    "Ошибка загрузки",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            try
            {
                StringCollection files = new StringCollection();
                files.Add(Log.Instance.FilePath);
                Clipboard.SetFileDropList(files);
            }
            catch
            {
            }
            MessageBox.Show(
                "Произошла непредвиденная ошибка в работе программы.\n" +
                "Файл с подробностями ошибки был скопирован в буфер обмена.\n" +
                "Пожалуйста, отправьте его в Telegram (@oixro) для устранения проблемы.",
                "WOTBO ERROR",
                MessageBoxButtons.OK,
                MessageBoxIcon.Exclamation);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Log.Error("App", "Необработанное исключение (AppDomain)", e.ExceptionObject as Exception);
        }

        private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            Log.Error("App", "Исключение в задаче без обработчика", e.Exception);
            e.SetObserved();
        }
    }
}
