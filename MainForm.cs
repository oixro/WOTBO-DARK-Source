using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Properties;
using WOTBO.Services.Hardware;
using WOTBO.Services.Network;
using WOTBO.Services.Registry;
using WOTBO.Services.Tweaks;
using WOTBO.Services.Windows;
using WOTBO.UI;
namespace WOTBO
{
    public partial class MainForm : ShadowForm
    {
        #region переменные
        string version = FormatVersion(Assembly.GetExecutingAssembly().GetName().Version);
        bool win10;
        static string tempfolder = AppPaths.WorkDirectory;
        static string path_regpack7z = tempfolder + @"\regpack.zip";
        static string path_regpack = tempfolder + @"\regpack";
        static string path_services = tempfolder + @"\services";
        static string path_uizip = tempfolder + @"\ui.zip";
        static string path_ui = tempfolder + @"\ui";
        static string path_scheme = tempfolder + @"\scheme.pow";
        private CheckBox checkBox_tweak_tooltips;
        string curver = FormatVersion(Assembly.GetExecutingAssembly().GetName().Version);
        string exename = AppDomain.CurrentDomain.FriendlyName;
        string exepath = Assembly.GetEntryAssembly().Location;
        string contexpath = Path.Combine(AppPaths.Windows, "wotbo.exe");
        public string uilanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        string logfile = AppPaths.LogFilePath;
        public static string gpu;
        public bool nvidia;
        public static long capacity;
        static string path_NVidiaProfileInspectorDmW = tempfolder + @"\NVidiaProfileInspectorDmW";
        private readonly BalloonNotifier notifier;
        private readonly PanelReveal panelReveal;
        private Panel welcomePanel;
        private readonly Dictionary<string, TweakUiBinder> tweakBinders =
            new Dictionary<string, TweakUiBinder>(StringComparer.OrdinalIgnoreCase);
        private PcInfoView pcInfo;
        private const int CloseButtonWidth = 40;
        private ThemeToggleButton themeToggleButton;
        private WindowThemeFade themeFade;
        private System.Windows.Forms.Timer themeAutoTimer;
        private bool _layoutReady;
        private const int CloseFadeMs = 160;
        private volatile bool _closingAnimation;
        private volatile bool _closeReady;
        private volatile bool _shutdownStarted;
        private System.Windows.Forms.Timer _closeFadeTimer;
        private readonly Stopwatch _closeFadeClock = new Stopwatch();
        private double _closeFadeFrom;
        private bool _closeConfirmed;
        private bool _detectionInProgress;
        private bool _detectionPhaseCompleted;
        private bool _directPlayCheckRunning;
        private int _pendingDetects;
        private readonly List<string> _failedDetectTweaks = new List<string>();
        private readonly object _failedDetectLock = new object();
        private int _activeMutations;
        private bool IsShuttingDown
        {
            get { return _shutdownStarted || IsDisposed || Disposing; }
        }

        /// <summary>Выполнить обновление UI из фонового потока, если окно ещё живо.</summary>
        /// <summary>Идёт изменение системы (применение/откат твика).</summary>
        public bool IsMutationInProgress
        {
            get { return Volatile.Read(ref _activeMutations) > 0; }
        }

        private void BeginMutation()
        {
            Interlocked.Increment(ref _activeMutations);
        }

        private void EndMutation()
        {
            while (true)
            {
                int current = Volatile.Read(ref _activeMutations);
                if (current <= 0)
                {
                    return;
                }

                if (Interlocked.CompareExchange(ref _activeMutations, current - 1, current) == current)
                {
                    return;
                }
            }
        }

        /// <summary>Начать стартовый Detect-гейт: «Применить» и стрелки пока недоступны.</summary>
        private void BeginDetectPhase()
        {
            if (IsShuttingDown)
            {
                return;
            }

            _detectionInProgress = true;
            _detectionPhaseCompleted = false;
            _pendingDetects = 0;
            if (button_new != null && !button_new.IsDisposed)
            {
                button_new.Enabled = false;
                button_new.Text = "Ожидайте…";
            }

            foreach (PictureBox back in DescendantControls<PictureBox>(this))
            {
                if (back.Name != null && back.Name.StartsWith("back_", StringComparison.Ordinal))
                {
                    back.Visible = false;
                }
            }
        }

        /// <summary>Учесть фоновую Detect-задачу: счётчик уменьшится в UI-потоке в любом случае.</summary>
        private void TrackDetect(string id, Task task)
        {
            _pendingDetects++;
            if (task == null)
            {
                _pendingDetects--;
                if (_pendingDetects == 0)
                {
                    EndDetectPhase();
                }

                return;
            }

            task.ContinueWith(
                delegate(Task completed)
                {
                    string failure = null;
                    if (completed.IsFaulted)
                    {
                        Exception baseError = completed.Exception == null
                            ? null
                            : completed.Exception.GetBaseException();
                        failure = baseError == null || string.IsNullOrEmpty(baseError.Message)
                            ? "ошибка проверки"
                            : baseError.Message;
                        Log.Error("Tweak:" + id, "detect: " + failure, baseError);
                    }
                    else if (completed.IsCanceled)
                    {
                        failure = "проверка отменена";
                        Log.Warn("Tweak:" + id, "detect отменён");
                    }

                    PostUi(delegate
                    {
                        if (failure != null)
                        {
                            RecordDetectFailure(id, failure);
                        }

                        if (_pendingDetects > 0)
                        {
                            _pendingDetects--;
                        }

                        if (_pendingDetects == 0)
                        {
                            EndDetectPhase();
                        }
                    });
                },
                TaskScheduler.Default);
        }

        /// <summary>Запомнить ошибку Detect (потокобезопасно; показывается одним тостом).</summary>
        private void RecordDetectFailure(string id, string message)
        {
            string prefix = (id ?? "твик") + ": ";
            string text = prefix + (string.IsNullOrWhiteSpace(message) ? "ошибка проверки" : message);
            lock (_failedDetectLock)
            {
                for (int i = 0; i < _failedDetectTweaks.Count; i++)
                {
                    if (_failedDetectTweaks[i].StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return;
                    }
                }

                _failedDetectTweaks.Add(text);
            }
        }

        /// <summary>Завершить Detect-гейт: вернуть «Применить» и показать один тост об ошибках.</summary>
        private void EndDetectPhase()
        {
            if (IsShuttingDown)
            {
                return;
            }

            _detectionInProgress = false;
            _detectionPhaseCompleted = true;
            if (button_new != null && !button_new.IsDisposed)
            {
                button_new.Enabled = true;
                button_new.Text = "Применить";
            }

            if (panel2 != null && panel2.Visible)
            {
                _ = RefreshDirectPlayStateAsync();
            }

            string summary = null;
            int count = 0;
            lock (_failedDetectLock)
            {
                if (_failedDetectTweaks.Count > 0)
                {
                    count = _failedDetectTweaks.Count;
                    summary = string.Join(", ", _failedDetectTweaks.ToArray());
                    _failedDetectTweaks.Clear();
                }
            }

            if (count > 0)
            {
                ShowNotification(
                    "Проверка твиков",
                    "Не удалось проверить " + count + " твиков: " + summary,
                    ToolTipIcon.Warning);
            }
        }

        /// <summary>Выполнить обновление UI из фонового потока, если окно ещё живо.</summary>
        private void PostUi(Action action)
        {
            if (action == null || IsShuttingDown)
            {
                return;
            }

            try
            {
                if (IsHandleCreated && InvokeRequired)
                {
                    BeginInvoke(action);
                }
                else
                {
                    action();
                }
            }
            catch (InvalidOperationException)
            {
            }
        }
        private CheckBox checkBox_tooltips;
        private CheckBox checkBox_flipmodel;
        private PictureBox back_gpu_10;

        private const int MinWindowWidth = 390;
        // Стандартная высота окна в единицах 96 DPI.
        private const int DefaultWindowHeight = 395;

        public static class SysFolder
        {
            public static string C => AppPaths.SystemDrive;
            public static string Temp => AppPaths.Temp;
            public static string UserProfile => AppPaths.UserProfile;
            public static string Local => AppPaths.LocalAppData;
            public static string Roaming => AppPaths.RoamingAppData;
            public static string Desktop => AppPaths.Desktop;
            public static string Windows => AppPaths.Windows;
            public static string System32 => AppPaths.System32;
            public static string SysWOW64 => AppPaths.SysWOW64;
            public static string ProgramFiles => AppPaths.ProgramFiles;
            public static string ProgramFilesX86 => AppPaths.ProgramFilesX86;
            public static string ProgramData => AppPaths.ProgramData;
        }
        public bool animation = true;

        /// <summary>Режим съёмки скриншотов: без тостов и проверки обновлений.</summary>
        public static bool ScreenshotMode { get; set; }
        #endregion
        /// <summary>
        /// Версия для окна и лога: без «build - », всегда с мажором, минором
        /// и патчем; четвёртая часть — только если она реально задана.
        /// </summary>
        private static string FormatVersion(Version value)
        {
            if (value == null)
            {
                return "0.0";
            }

            return value.Revision > 0 ? value.ToString(4) : value.ToString(3);
        }

        /// <summary>Открыть журнал WOTBO или поднять уже открытое окно (F12).</summary>
        private void ShowLogViewer()
        {
            // Журнал — отдельный процесс: закрытие WOTBO его не закрывает,
            // повторный F12 активирует уже открытое окно.
            LogViewerProcess.Launch(logfile);
        }

        #region default crap
        public MainForm()
        {
            var startupWatch = Stopwatch.StartNew();

            InitializeComponent();

            // Описания твиков: с задержкой и плавным появлением, чтобы
            // подсказка не мелькала при быстром проходе мышью.
            toolTip1.AutoPopDelay = 20000;
            toolTip1.InitialDelay = 650;
            toolTip1.ReshowDelay = 250;
            toolTip1.SetToolTip(
                label_msimode,
                "Открыть MSI_util_v3 и подсказку по настройке режима MSI");

            // Пользовательский масштаб интерфейса из настроек. Дизайнерские
            // контролы и шрифты масштабируются один раз здесь, до расчёта
            // Dpi-коэффициента и создания динамических элементов.
            float uiScale = Dpi.UserScale;
            if (uiScale != 1f)
            {
                Scale(new SizeF(uiScale, uiScale));
                Dpi.ScaleFonts(this, uiScale);
            }

            BackColor = LogTheme.WindowBackColor;
            ForeColor = LogTheme.TextColor;
            LabelHead.Font = LogTheme.SmallBoldFont();
            LabelHead.ForeColor = LogTheme.HeaderTextColor;
            label_ver.Text = version;
            // AutoSize растягивает подпись вправо, поэтому после смены текста
            // («2.34 beta», «2.34.1») её нужно снова прижать к правому краю.
            label_ver.SizeChanged += delegate { AlignVersionLabel(); };
            Log.Debug("Startup", $"InitializeComponent: {startupWatch.ElapsedMilliseconds} мс");

            AppIcon.Apply(this);
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            Dpi.Configure(PanelMain, 395f);
            Log.Debug("Startup", $"Dpi.Configure: {startupWatch.ElapsedMilliseconds} мс");

            notifier = new BalloonNotifier();
            panelReveal = new PanelReveal { Enabled = () => animation };
            FormClosed += delegate { panelReveal.Dispose(); };
            SetupTweakBinders();
            Log.Debug("Startup", $"SetupTweakBinders: {startupWatch.ElapsedMilliseconds} мс");

            ProgramLinks.Attach(this, OpenUrl);
            SetupNavigation();
            Log.Debug("Startup", $"ProgramLinks+Navigation: {startupWatch.ElapsedMilliseconds} мс");

            #region двигаем окно
            WindowDragBehavior.Attach(new List<Control> { PanelHead, LabelHead, logo });
            #endregion
            #region плавное закрытие + окраска формы
            ButtonClose.Activated += delegate { Close(); };
            ButtonClose.BringToFront();

            themeToggleButton = new ThemeToggleButton
            {
                Name = "ButtonTheme",
                AccessibleName = "Переключить тему",
            };
            themeToggleButton.Activated += delegate { ToggleTheme(); };
            Controls.Add(themeToggleButton);
            themeToggleButton.BringToFront();
            ButtonClose.BringToFront();
            UpdateThemeTooltip();

            FormClosed += delegate
            {
                AppTheme.Changed -= OnAppThemeChanged;
                if (themeAutoTimer != null)
                {
                    themeAutoTimer.Stop();
                    themeAutoTimer.Dispose();
                }

                if (themeFade != null)
                {
                    themeFade.Dispose();
                }
            };
            AppTheme.Changed += OnAppThemeChanged;

            FormPainter.HeaderHeight = Dpi.Scale(this, 36);
            FormPainter.ApplyThemed(this);
            Size = new Size(
                Dpi.Scale(this, MinWindowWidth),
                Dpi.Scale(this, DefaultWindowHeight));

            // Ресайз: рамки у окна нет, края ловит ShadowForm, а раскладку
            // пересчитываем здесь.
            Resizable = true;
            Resize += delegate { if (_layoutReady) LayoutForSize(); };
            ResizeEnd += delegate
            {
                SaveWindowHeight();
                if (pcInfo != null) pcInfo.Relayout();
            };

            CenterToScreen();
            Controls.OfType<Panel>().ToList().ForEach(x => x.GetType().GetProperty("DoubleBuffered")?.SetValue(x, true));
            Log.Debug("Startup", $"painting+size: {startupWatch.ElapsedMilliseconds} мс");

            #endregion
            #endregion
            #region key binds
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyValue == (char)Keys.F12)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    ShowLogViewer();
                }

            };
            #endregion
            #region label animations
            HoverAnimator.Attach(
                new List<Control> { label_main, label_interface, label_gpu, label_dop, label_apps, label_cleanup, label_startup, label_progs, label_pc, label_settings, label_site },
                () => LogTheme.NavInactiveColor,
                () => LogTheme.NavHoverColor,
                NavRestingColor);
            HoverAnimator.Attach(
                new List<Control> { label_winver, label_ver },
                () => LogTheme.MutedColor,
                () => LogTheme.TextColor);
            #endregion

            themeFade = new WindowThemeFade(this);
            ApplyTheme();

            themeAutoTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            themeAutoTimer.Tick += delegate { CheckSystemTheme(); };
            themeAutoTimer.Start();
        }

        /// <summary>Переключить режим темы: тёмная → светлая → автоматически.</summary>
        private void ToggleTheme()
        {
            if (themeFade != null && themeFade.IsRunning)
            {
                return;
            }

            AppThemeMode next = AppTheme.NextMode(AppTheme.Mode);
            bool visualChange = AppTheme.ResolveIsLight(next) != AppTheme.IsLight;
            ApplyThemeChange(delegate
            {
                AppTheme.SetMode(next);
                try
                {
                    Log.Info("UI", "тема интерфейса: " + ThemeModeLogText());
                }
                catch
                {
                }

                LogViewerProcess.NotifyThemeChanged();
            }, visualChange);
        }

        private void CheckSystemTheme()
        {
            if (IsDisposed)
            {
                return;
            }

            if (themeFade != null && themeFade.IsRunning)
            {
                return;
            }

            if (!AppTheme.HasSystemChanges())
            {
                return;
            }

            ApplyThemeChange(delegate
            {
                AppTheme.RefreshSystem();
                try
                {
                    Log.Info("UI", "тема или акцент Windows изменились: " + ThemeModeLogText());
                }
                catch
                {
                }

                LogViewerProcess.NotifyThemeChanged();
            }, true);
        }

        private void ApplyThemeChange(Action change, bool visualChange)
        {
            if (visualChange && themeFade != null)
            {
                themeFade.Start(delegate
                {
                    change();
                    UpdateThemeTooltip();
                    if (themeToggleButton != null) themeToggleButton.Invalidate();
                });
                return;
            }

            change();
            UpdateThemeTooltip();
            if (themeToggleButton != null) themeToggleButton.Invalidate();
        }

        private static string ThemeModeLogText()
        {
            switch (AppTheme.Mode)
            {
                case AppThemeMode.Light:
                    return "светлая";
                case AppThemeMode.Auto:
                    return "автоматически (" + (AppTheme.IsLight ? "светлая" : "тёмная") + ")";
                default:
                    return "тёмная";
            }
        }

        private void UpdateThemeTooltip()
        {
            if (themeToggleButton == null || toolTip1 == null)
            {
                return;
            }

            string text;
            switch (AppTheme.Mode)
            {
                case AppThemeMode.Light:
                    text = "Светлая тема · нажмите для переключения";
                    break;
                case AppThemeMode.Auto:
                    text = "Автоматически (как в Windows) · сейчас "
                        + (AppTheme.IsLight ? "светлая" : "тёмная");
                    break;
                default:
                    text = "Тёмная тема · нажмите для переключения";
                    break;
            }

            toolTip1.SetToolTip(themeToggleButton, text);
        }

        private void OnAppThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(ApplyTheme));
                }
                catch
                {
                }

                return;
            }

            ApplyTheme();
        }

        private void ApplyTheme()
        {
            if (IsDisposed)
            {
                return;
            }

            BackColor = LogTheme.WindowBackColor;
            ForeColor = LogTheme.TextColor;
            if (LabelHead != null) LabelHead.ForeColor = LogTheme.HeaderTextColor;
            if (label_winver != null) label_winver.ForeColor = LogTheme.MutedColor;
            if (label_ver != null) label_ver.ForeColor = LogTheme.MutedColor;

            ThemeApplier.Apply(this);

            if (_navLabels != null)
            {
                foreach (Label label in _navLabels)
                {
                    label.ForeColor = label == _activeNavLabel
                        ? LogTheme.NavActiveColor
                        : LogTheme.NavInactiveColor;
                }
            }

            if (label_site != null) label_site.ForeColor = LogTheme.NavInactiveColor;
            if (panel_settings != null)
            {
                foreach (Control control in panel_settings.Controls)
                {
                    var check = control as CheckBox;
                    if (check != null) check.ForeColor = LogTheme.TextColor;
                }
            }

            if (themeToggleButton != null)
            {
                themeToggleButton.Invalidate();
                UpdateThemeTooltip();
            }

            if (ButtonClose != null) ButtonClose.Invalidate();
            if (pcInfo != null) pcInfo.Relayout();

            Invalidate(true);
            AppTheme.ClearPreviousPalettes();
        }

        #region my void's
        #region анимка
        /// <summary>
        /// Открыть вкладку: сразу поставить её на место (без сдвига) и
        /// показать строки «лесенкой» — каждая следующая чуть позже.
        /// </summary>
        public void ChangePanel(Panel NewPanel)
        {
            if (NewPanel == null || NewPanel.IsDisposed) return;

            HighlightNav(NewPanel);
            HideWelcome();

            foreach (Control control in Controls)
            {
                Panel panel = control as Panel;
                if (panel == null) continue;
                if (panel == PanelMain || panel == PanelHead || panel == welcomePanel) continue;

                if (panel != NewPanel)
                {
                    panel.Visible = false;
                }
            }

            NewPanel.Bounds = ContentBounds();
            NewPanel.Visible = true;
            NewPanel.BringToFront();

            // Запоминаем открытый раздел, чтобы вернуться в него при
            // следующем запуске. В режиме скриншотов не трогаем настройку.
            if (!ScreenshotMode && AppSettings.RememberLastTab
                && !string.IsNullOrEmpty(NewPanel.Name))
            {
                AppSettings.LastTab = NewPanel.Name;
            }

            PanelScroller.Refresh(NewPanel);

            // «Инфо о ПК» пересобираем под текущую ширину панели: подписи
            // переносятся по словам и иначе остаются от прежнего размера окна.
            if (NewPanel == panel_5 && pcInfo != null)
            {
                pcInfo.Relayout();
            }

            // В режиме съёмки скриншотов анимация только мешает.
            // «Автозагрузка» запускает показ сама, когда список загружен;
            // «Приложения» и «Очистка» — тоже, если список ещё не готов.
            if (!ScreenshotMode
                && NewPanel != panel_startup
                && !(NewPanel == panel_apps && appsBusy)
                && !(NewPanel == panel_cleanup && cleanupBusy))
            {
                panelReveal.Play(NewPanel);
            }
        }
        #endregion
        public void OpenUrl(string url)
        {
            if (!AppServices.Processes.OpenUrl(url))
            {
                WotboMessageBox.Show($"Не удалось открыть ссылку. \nВозможно у вас не установлен браузер по умолчанию.", "WOTBO");
            }
        }

        void CheckBox_CheckedChanged(object sender, EventArgs e)
        {
            System.Windows.Forms.CheckBox checkBox = sender as System.Windows.Forms.CheckBox;
            if (checkBox != null)
            {
                Log.Info("UI", $"{checkBox.Text} ({checkBox.Name}) изменен на {checkBox.CheckState}");
            }
        }
        void PictureBox_MouseUp(object sender, MouseEventArgs e)
        {
            // Обработчик события Click для PictureBox
            PictureBox clickedPictureBox = sender as PictureBox;
            if (clickedPictureBox != null)
            {
                // Здесь можно написать код для выполнения действия при клике на картинку
                Log.Debug("UI", $"{clickedPictureBox.Name} нажат");
            }
        }
        void Label_MouseUp(object sender, MouseEventArgs e)
        {
            // Обработчик события Click для PictureBox
            System.Windows.Forms.Label Lbl = sender as System.Windows.Forms.Label;
            if (Lbl != null)
            {
                // Здесь можно написать код для выполнения действия при клике на картинку
                Log.Debug("UI", $"Label {Lbl.Text} был нажат");
            }
        }
        void Button_MouseUp(object sender, MouseEventArgs e)
        {
            // Обработчик события Click для PictureBox
            Button btn = sender as Button;
            if (btn != null)
            {
                // Здесь можно написать код для выполнения действия при клике на картинку
                Log.Debug("UI", $"Button {btn.Text},{btn.Name} был нажат");
            }
        }

        // Универсальный метод для отображения уведомления
        public void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.None)
        {
            if (ScreenshotMode)
            {
                return;
            }

            notifier.Show(title, message, icon);
        }

        /// <summary>Отчёт о ПК в буфер обмена (кнопка на вкладке «Инфо о ПК»).</summary>
        private void CopyPcReport(string text)
        {
            try
            {
                Clipboard.SetText(text);
                ShowNotification("Информация о ПК", "Отчёт скопирован в буфер обмена", ToolTipIcon.Info);
            }
            catch (Exception exception)
            {
                Log.Error("System", "не удалось скопировать отчёт о ПК", exception);
                ShowNotification("Информация о ПК", "Не удалось скопировать отчёт", ToolTipIcon.Warning);
            }
        }

        /// <summary>
        /// Размер окна по фактическим границам PanelMain после автоскейла.
        /// Не 390×305, потому что PanelMain шире/выше и на 125–200 % край
        /// правой колонки мог обрезаться.
        /// </summary>
        private void ApplyWindowSize()
        {
            if (PanelMain == null) return;

            int minWidth = Dpi.Scale(this, MinWindowWidth);
            int defaultHeight = Dpi.Scale(this, DefaultWindowHeight);

            // Ширина фиксирована: окно тянется только по вертикали.
            int width = Math.Max(minWidth, PanelMain.Right);

            // При минимальной высоте окно квадратное: она равна ширине.
            int minHeight = width;

            MinimumSize = new Size(width, minHeight);
            MaximumSize = new Size(width, Screen.FromControl(this).WorkingArea.Height);

            // Высоту запоминаем между запусками: пользователь мог растянуть
            // окно под длинный список или сжать до минимального размера.
            int height = Math.Max(Math.Max(defaultHeight, minHeight), PanelMain.Bottom);
            int saved = AppSettings.WindowHeight;
            if (saved > 0)
            {
                height = Math.Max(minHeight, Dpi.Scale(this, saved));
            }

            int frame = Math.Max(0, Height - ClientSize.Height);
            int maxClient = Math.Max(minHeight, Screen.FromControl(this).WorkingArea.Height - frame);
            ClientSize = new Size(width, Math.Min(height, maxClient));

            LayoutForSize();
            CenterHeader();

            _layoutReady = true;
        }

        /// <summary>Сохраняем высоту в единицах 96 DPI, чтобы она не зависела от масштаба.</summary>
        private void SaveWindowHeight()
        {
            if (!_layoutReady || IsDisposed || Disposing)
            {
                return;
            }

            // Делим на полный масштаб (системный DPI × масштаб интерфейса):
            // иначе при выбранном масштабе высота росла бы при каждом запуске.
            float scale = Dpi.Factor(this);
            if (scale <= 0f) scale = 1f;
            int logical = (int)Math.Round(ClientSize.Height / scale);
            AppSettings.WindowHeight = logical == DefaultWindowHeight
                ? 0
                : Math.Max(1, logical);
        }

        /// <summary>Границы панели вкладки для текущего размера окна.</summary>
        private Rectangle ContentBounds()
        {
            int headHeight = Dpi.Scale(this, 36);
            int left = Dpi.Scale(this, 105);
            int rightGap = Dpi.Scale(this, 8);
            int footerGap = Dpi.Scale(this, 26);

            int height = Math.Max(Dpi.Scale(this, 100), ClientSize.Height - headHeight - footerGap);
            int width = Math.Max(Dpi.Scale(this, 200), ClientSize.Width - left - rightGap);

            return new Rectangle(left, headHeight, width, height);
        }

        /// <summary>
        /// Пересчёт раскладки под текущий размер окна: шапка на всю ширину,
        /// панели тянутся, футер прибит к низу, версия — к правому краю.
        /// Вызывается при старте, при ресайзе мышью и при смене DPI.
        /// </summary>
        private void LayoutForSize()
        {
            if (PanelMain == null || PanelHead == null) return;

            int headHeight = Dpi.Scale(this, 36);
            int left = Dpi.Scale(this, 105);
            int rightGap = Dpi.Scale(this, 8);
            int footerGap = Dpi.Scale(this, 26);

            // Края окна должны оставаться «голой» формой: шапка и панель
            // перекрывают WM_NCHITTEST, и тогда мышью их не ухватить.
            int edge = Dpi.Scale(this, 6);

            PanelHead.Location = new Point(0, edge);
            PanelHead.Width = ClientSize.Width;
            PanelHead.Height = Math.Max(Dpi.Scale(this, 24), headHeight - edge);

            // По бокам отступ больше не нужен: горизонтального ресайза нет.
            PanelMain.Location = new Point(0, headHeight);
            PanelMain.Width = ClientSize.Width;
            PanelMain.Height = Math.Max(Dpi.Scale(this, 120), ClientSize.Height - headHeight - edge);

            int contentWidth = Math.Max(Dpi.Scale(this, 200), ClientSize.Width - left - rightGap);
            int contentHeight = Math.Max(Dpi.Scale(this, 100), PanelMain.Height - footerGap);

            Panel[] panels = { panel1, panel_ui_1, panel_dop, panel2, panel_sorry, panel_5, panel_settings, panel_apps, panel_cleanup, panel_startup };
            foreach (Panel panel in panels)
            {
                if (panel == null) continue;

                panel.Location = new Point(left, headHeight);
                panel.Size = new Size(contentWidth, contentHeight);
            }

            if (welcomePanel != null)
            {
                welcomePanel.Location = new Point(left, headHeight);
                welcomePanel.Size = new Size(contentWidth, contentHeight);
            }

            // Футер: кнопка и подписи привязаны к низу панели.
            button_new.Top = PanelMain.Height - Dpi.Scale(this, 52);
            label_winver.Top = PanelMain.Height - Dpi.Scale(this, 19);
            label_ver.Top = PanelMain.Height - Dpi.Scale(this, 17);
            AlignVersionLabel();

            // Кнопка закрытия лежит поверх шапки на всю её высоту (как в
            // журнале): при наведении красная заливка не обрезается сверху.
            int headerHeight = Dpi.Scale(this, 36);
            int closeWidth = Dpi.Scale(this, CloseButtonWidth);
            ButtonClose.Size = new Size(closeWidth, headerHeight);
            ButtonClose.Location = new Point(Math.Max(0, ClientSize.Width - closeWidth), 0);
            if (themeToggleButton != null)
            {
                themeToggleButton.Size = new Size(closeWidth, headerHeight);
                themeToggleButton.Location = new Point(
                    Math.Max(0, ClientSize.Width - closeWidth * 2), 0);
            }

            CenterHeader();

            // После изменения размеров перерисовываем всё: иначе остаются
            // куски старого градиента на месте прежней панели.
            Invalidate(true);
        }

        /// <summary>Подпись версии всегда прижата к правому краю панели.</summary>
        private void AlignVersionLabel()
        {
            if (label_ver == null || PanelMain == null)
            {
                return;
            }

            label_ver.Left = Math.Max(0, PanelMain.Width - label_ver.Width - Dpi.Scale(this, 8));
        }

        /// <summary>
        /// Ставит иконку и название по центру шапки. Позиции в дизайнере
        /// фиксированные, поэтому после DPI-масштабирования их нужно
        /// пересчитать.
        /// </summary>
        private void CenterHeader()
        {
            if (PanelHead == null || logo == null || LabelHead == null) return;

            // Центруем пару «иконка + заголовок» в видимой полосе шапки
            // 0…36 px: PanelHead сдвинут вниз на edge для ресайза сверху,
            // поэтому его локальный центр выше на PanelHead.Top.
            int gap = Dpi.Scale(this, 4);
            int labelWidth = LabelHead.AutoSize ? LabelHead.PreferredSize.Width : LabelHead.Width;
            int total = logo.Width + gap + labelWidth;
            int left = (PanelHead.ClientSize.Width - total) / 2;
            if (left < 0) left = 0;

            logo.Left = left;
            LabelHead.Left = left + logo.Width + gap;

            int headerHeight = Dpi.Scale(this, 36);
            int centerY = headerHeight / 2 - PanelHead.Top;
            logo.Top = centerY - logo.Height / 2;
            LabelHead.Top = centerY - LabelHead.Height / 2;
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);

            if (!IsHandleCreated || PanelMain == null) return;

            Dpi.RefreshReference(PanelMain, 395f);
            FormPainter.HeaderHeight = Dpi.Scale(this, 36);
            ApplyWindowSize();
            CenterHeader();
            CenterToScreen();
            Log.Debug("UI", $"DPI changed {e.DeviceDpiOld}->{e.DeviceDpiNew}, client={ClientSize.Width}x{ClientSize.Height}");
        }

        #endregion
        #region закрытие
        /// <summary>
        /// Плавно скрывает окно и закрывает его. Detect-ы и другие стартовые
        /// задачи при этом не ждём: они работают в фоне и просто обрываются
        /// при выходе из процесса.
        /// </summary>
        private void BeginCloseFade()
        {
            if (_closingAnimation || _closeReady)
            {
                return;
            }

            _shutdownStarted = true;
            _closingAnimation = true;
            if (themeFade != null) themeFade.Cancel();
            Log.Debug("UI", "закрытие окна: плавный fade");

            if (ScreenshotMode || !SystemInformation.UserInteractive)
            {
                _closeReady = true;
                Close();
                return;
            }

            _closeFadeFrom = Math.Max(0.0, Math.Min(1.0, Opacity));

            // Таймер WinForms тикает в UI-потоке через WM_TIMER и не зависит
            // от ThreadPool, который может быть занят фоновыми Detect-ами.
            if (_closeFadeTimer == null)
            {
                _closeFadeTimer = new System.Windows.Forms.Timer { Interval = 15 };
                _closeFadeTimer.Tick += OnCloseFadeTick;
            }

            _closeFadeClock.Restart();
            _closeFadeTimer.Start();
        }

        private void OnCloseFadeTick(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing)
            {
                if (_closeFadeTimer != null)
                {
                    _closeFadeTimer.Stop();
                }

                return;
            }

            double progress = Math.Min(1.0, _closeFadeClock.ElapsedMilliseconds / (double)CloseFadeMs);
            double eased = progress * progress * (3.0 - 2.0 * progress);
            Opacity = Math.Max(0.0, _closeFadeFrom * (1.0 - eased));

            if (progress < 1.0)
            {
                return;
            }

            _closeFadeTimer.Stop();
            Log.Debug("UI", $"fade закрытия: {_closeFadeClock.ElapsedMilliseconds} мс");
            _closeReady = true;
            Close();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_closeReady && e.CloseReason != CloseReason.WindowsShutDown)
            {
                if (e.CloseReason == CloseReason.UserClosing
                    && IsMutationInProgress
                    && !_closeConfirmed)
                {
                    DialogResult answer = WotboMessageBox.Show(
                        this,
                        "Идёт процесс применения. Точно закрыть?",
                        "WOTBO",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2);
                    if (answer != DialogResult.Yes)
                    {
                        e.Cancel = true;
                        return;
                    }

                    // Подтверждение уже получено: следующий FormClosing после
                    // fade не должен спрашивать повторно.
                    _closeConfirmed = true;
                }

                e.Cancel = true;
                BeginCloseFade();
                return;
            }

            _shutdownStarted = true;
            _closeReady = true;
            Log.Debug("UI", "закрытие: disposable");
            try
            {
                notifier.Dispose();
            }
            catch
            {
            }

            Log.Info("App", "closing");

            // Очистка рабочей папки не должна задерживать закрытие больше
            // пары секунд. Отдельный процесс журнала при этом продолжает работать.
            try
            {
                System.Threading.Tasks.Task cleanup = System.Threading.Tasks.Task.Run(delegate
                {
                    AppServices.Workspace.Cleanup();
                });
                if (!cleanup.Wait(2000))
                {
                    Log.Warn("Temp", "очистка рабочей папки при закрытии не завершилась за 2000 мс");
                }
            }
            catch (Exception exception)
            {
                Log.Warn("Temp", "cleanup при закрытии: " + exception.Message);
            }

            try
            {
                InstanceGuard.Release();
            }
            finally
            {
                Environment.Exit(0);
            }
        }
        #endregion
    }
}