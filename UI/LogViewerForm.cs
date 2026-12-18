using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Logging;

namespace WOTBO.UI
{
    /// <summary>
    /// Окно журнала WOTBO (F12): живой хвост wotbo.log, фильтр по уровню,
    /// поиск, цвета уровней и копирование. Немодальное, одно на приложение.
    /// </summary>
    public sealed class LogViewerForm : ShadowForm
    {
        private static Color WindowBackColor { get { return LogTheme.WindowBackColor; } }
        private static Color HeaderTopColor { get { return LogTheme.HeaderTopColor; } }
        private static Color HeaderBottomColor { get { return LogTheme.HeaderBottomColor; } }
        private static Color HeaderBorderColor { get { return LogTheme.HeaderBorderColor; } }
        private static Color HeaderTextColor { get { return LogTheme.HeaderTextColor; } }
        private static Color TextColor { get { return LogTheme.TextColor; } }
        private static Color MutedColor { get { return LogTheme.MutedColor; } }
        private static Color SuccessColor { get { return LogTheme.SuccessColor; } }
        private static Color WarnColor { get { return LogTheme.WarnColor; } }
        private static Color ErrorColor { get { return LogTheme.ErrorColor; } }
        private static Color ChipBackColor { get { return LogTheme.Palette.LogChipBackColor; } }
        private static Color ChipActiveBackColor { get { return LogTheme.Palette.LogChipActiveBackColor; } }
        private static Color ChipBorderColor { get { return LogTheme.Palette.LogChipBorderColor; } }
        private static Color ChipHoverColor { get { return LogTheme.Palette.LogChipHoverColor; } }
        private static Color SearchBackColor { get { return LogTheme.Palette.LogSearchBackColor; } }
        private static Color ActionBackColor { get { return LogTheme.ActionBackColor; } }
        private static Color ActionHoverColor { get { return LogTheme.ActionHoverColor; } }
        private static Color ActionBorderColor { get { return LogTheme.ActionBorderColor; } }
        private static Color LatestBackColor { get { return LogTheme.Palette.LogLatestBackColor; } }
        private static Color LatestBorderColor { get { return LogTheme.Palette.LogLatestBorderColor; } }

        private const int WindowWidth = 920;
        private const int MinWindowWidth = 700;
        private const int WindowHeight = 620;
        private const int HeaderHeight = 36;
        private const int SearchCueBanner = 0x1501;
        private const int OpenFadeMs = 170;
        private const int CloseFadeMs = 140;

        private string _logFilePath;
        private readonly LogListView _list;
        private readonly Panel _header;
        private readonly Label _title;
        private readonly HeaderButton _pinButton;
        private readonly HeaderButton _closeButton;
        private readonly List<Chip> _chips = new List<Chip>();
        private readonly TextBox _searchBox;
        private readonly Button _openLogButton;
        private readonly Button _copyButton;
        private readonly Button _latestButton;
        private readonly Label _shownLabel;
        private readonly Label _followLabel;
        private readonly Timer _pollTimer;
        private readonly Timer _searchTimer;
        private readonly Timer _noticeTimer;
        private readonly Timer _fadeTimer;
        private readonly Timer _themeTimer;
        private readonly WindowThemeFade _themeFade;
        private readonly Stopwatch _fadeClock = new Stopwatch();
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _copyEntryMenuItem;
        private readonly ToolStripMenuItem _copyAllMenuItem;
        private readonly WheelMessageFilter _wheelFilter;
        private readonly Font _titleFont;
        private readonly Font _chipFont;
        private readonly Font _uiFont;
        private readonly Font _actionFont;
        private readonly Font _smallFont;

        private readonly List<LogRow> _displayedRows = new List<LogRow>();
        private LogLevelCounts _counts = new LogLevelCounts();
        private LogTailReader _reader;
        private LogLevelFilter _selectedLevels = LogFilter.DefaultLevels;
        private string _searchText = string.Empty;
        private int _displayedEntryCount;
        private int _newEntries;
        private DateTime? _lastDisplayedDate;
        private bool _fileMissing;
        private bool _started;
        private bool _copyNoticeActive;
        private double _fadeFrom;
        private double _fadeTo;
        private int _fadeDurationMs = 1;
        private bool _closingAnimation;
        private bool _closeReady;

        public LogViewerForm(string logFilePath)
        {
            _logFilePath = string.IsNullOrEmpty(logFilePath) ? AppPaths.LogFilePath : logFilePath;

            Text = LogViewerArguments.WindowTitle;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            TopMost = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            Resizable = true;
            ResizableHorizontally = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = WindowBackColor;
            ForeColor = TextColor;
            // Окно проявляется плавно после полной отрисовки содержимого,
            // поэтому при открытии не мелькают белые квадраты контролов.
            Opacity = 0;

            _titleFont = Dpi.CreateFont("Tahoma", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            _chipFont = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
            _uiFont = Dpi.CreateFont("Tahoma", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
            _actionFont = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
            _smallFont = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            Font = _uiFont;

            AppIcon.Apply(this);

            int width = Dpi.Px(WindowWidth);
            int height = Dpi.Px(WindowHeight);
            MinimumSize = new Size(Dpi.Px(MinWindowWidth), Dpi.Px(390));
            Size = new Size(width, height);

            _header = new Panel { Location = new Point(0, 0), Size = new Size(width, Dpi.Px(HeaderHeight)) };
            _header.Paint += PaintHeader;
            _title = new Label
            {
                AutoSize = true,
                Text = "Журнал WOTBO",
                Font = _titleFont,
                ForeColor = HeaderTextColor,
                BackColor = Color.Transparent,
                Location = new Point(Dpi.Px(13), Dpi.Px(8)),
            };
            _closeButton = new HeaderButton(HeaderIcon.Close)
            {
                Name = "log_close",
                AccessibleName = "Закрыть журнал",
            };
            _closeButton.Activated += delegate { Close(); };

            _pinButton = new HeaderButton(HeaderIcon.Pin)
            {
                Name = "log_pin",
                AccessibleName = "Закрепить поверх окон",
            };
            _pinButton.Activated += delegate
            {
                TopMost = !TopMost;
                _pinButton.Pinned = TopMost;
            };

            _header.Controls.Add(_title);
            _header.Controls.Add(_pinButton);
            _header.Controls.Add(_closeButton);
            WindowDragBehavior.Attach(new List<Control> { _header, _title });
            Controls.Add(_header);

            AddChip("Все", LogLevelFilter.None, true, ChipColor(LogLevelFilter.None, true));
            AddChip("ERROR", LogLevelFilter.Error, false, ChipColor(LogLevelFilter.Error, false));
            AddChip("WARN", LogLevelFilter.Warn, false, ChipColor(LogLevelFilter.Warn, false));
            AddChip("INFO", LogLevelFilter.Info, false, ChipColor(LogLevelFilter.Info, false));
            AddChip("DEBUG", LogLevelFilter.Debug, false, ChipColor(LogLevelFilter.Debug, false));
            AddChip("TRACE", LogLevelFilter.Trace, false, ChipColor(LogLevelFilter.Trace, false));

            _searchBox = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = SearchBackColor,
                ForeColor = TextColor,
                Font = _uiFont,
            };
            _searchBox.HandleCreated += delegate
            {
                try
                {
                    NativeMethods.SendMessageText(
                        _searchBox.Handle, SearchCueBanner, new IntPtr(1), "Поиск по тексту и категории");
                }
                catch
                {
                }
            };
            _searchBox.TextChanged += delegate
            {
                _searchTimer.Stop();
                _searchTimer.Start();
            };
            _searchBox.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.Enter)
                {
                    args.Handled = true;
                    args.SuppressKeyPress = true;
                    ApplyFilter();
                }
            };
            Controls.Add(_searchBox);

            _openLogButton = CreateActionButton("Открыть файл журнала", true);
            _openLogButton.Click += delegate { OpenLogFolder(); };
            Controls.Add(_openLogButton);

            _copyButton = CreateActionButton("Копировать", true);
            _copyButton.Click += delegate { CopyAllVisible(); };
            Controls.Add(_copyButton);

            _list = new LogListView();
            _list.FollowChanged += delegate
            {
                if (_list.AutoFollow) _newEntries = 0;
                UpdateStatus();
            };
            _list.CopyFailed += delegate
            {
                ShowNotice("Не удалось скопировать запись: буфер обмена занят", ErrorColor, true);
            };
            _menu = new ContextMenuStrip();
            _copyEntryMenuItem = new ToolStripMenuItem("Копировать запись");
            _copyEntryMenuItem.Click += delegate
            {
                if (!_list.CopySelected() && _list.SelectedEntry != null)
                {
                    ShowNotice("Не удалось скопировать запись: буфер обмена занят", ErrorColor, true);
                }
            };
            _copyAllMenuItem = new ToolStripMenuItem("Копировать всё отфильтрованное");
            _copyAllMenuItem.Click += delegate { CopyAllVisible(); };
            _menu.Items.Add(_copyEntryMenuItem);
            _menu.Items.Add(_copyAllMenuItem);
            _menu.Opening += delegate
            {
                _copyEntryMenuItem.Enabled = _list.SelectedEntry != null;
                _copyAllMenuItem.Enabled = _displayedEntryCount > 0;
            };
            _list.ContextMenuStrip = _menu;
            Controls.Add(_list);

            _shownLabel = new Label
            {
                AutoSize = false,
                Font = _smallFont,
                ForeColor = MutedColor,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "Журнал пока пуст",
            };
            Controls.Add(_shownLabel);

            _followLabel = new Label
            {
                AutoSize = false,
                Font = _smallFont,
                ForeColor = SuccessColor,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleRight,
                Text = "Обновляется автоматически",
            };
            Controls.Add(_followLabel);

            _latestButton = CreateActionButton("К последним ↓", false);
            _latestButton.Font = _actionFont;
            ApplyViewerButtonStyle(_latestButton, true);
            _latestButton.Visible = false;
            _latestButton.Click += delegate
            {
                _list.GoToLatest();
                _newEntries = 0;
                UpdateStatus();
            };
            Controls.Add(_latestButton);

            _pollTimer = new Timer { Interval = 350 };
            _pollTimer.Tick += delegate { PollLog(); };
            _searchTimer = new Timer { Interval = 160 };
            _searchTimer.Tick += delegate
            {
                _searchTimer.Stop();
                ApplyFilter();
            };
            _noticeTimer = new Timer { Interval = 1800 };
            _noticeTimer.Tick += delegate
            {
                _noticeTimer.Stop();
                _copyNoticeActive = false;
                UpdateStatus();
            };
            _fadeTimer = new Timer { Interval = 15 };
            _fadeTimer.Tick += OnFadeTick;
            _themeFade = new WindowThemeFade(this);
            _themeTimer = new Timer { Interval = 1500 };
            _themeTimer.Tick += delegate { CheckSystemTheme(); };
            _themeTimer.Start();

            _wheelFilter = new WheelMessageFilter(this, _list);
            Application.AddMessageFilter(_wheelFilter);

            Resize += delegate { LayoutControls(); };
            KeyDown += OnFormKeyDown;
            Shown += delegate
            {
                StartLog();
                BeginOpenFade();
            };
            FormClosing += OnLogViewerFormClosing;
            FormClosed += delegate
            {
                Application.RemoveMessageFilter(_wheelFilter);
                _pollTimer.Stop();
                _searchTimer.Stop();
                _noticeTimer.Stop();
                _fadeTimer.Stop();
                _themeTimer.Stop();
            };

            LayoutControls();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            Screen screen = Screen.FromPoint(Cursor.Position);
            int maxHeight = Math.Max(Dpi.Px(420), screen.WorkingArea.Height - Dpi.Px(40));
            int maxWidth = Math.Max(Dpi.Px(MinWindowWidth), screen.WorkingArea.Width - Dpi.Px(40));
            MaximumSize = new Size(maxWidth, maxHeight);
            int desiredWidth = Math.Min(Dpi.Px(WindowWidth), maxWidth);
            int desiredHeight = Math.Min(Dpi.Px(WindowHeight), maxHeight);
            Size = new Size(desiredWidth, desiredHeight);
            LayoutControls();
        }

        private void StartLog()
        {
            if (_started)
            {
                return;
            }

            _started = true;
            LoadLogFile(_logFilePath);
            _pollTimer.Start();
            _list.Focus();
        }

        private void LoadLogFile(string path)
        {
            _reader = new LogTailReader(path);
            LogPollResult first = _reader.Poll();
            _fileMissing = first.FileMissing;

            UpdateCounts();
            RebuildView(true);
            _newEntries = 0;
            UpdateStatus();
        }

        /// <summary>
        /// Сигнал из другого процесса: поднять окно журнала и, если передан
        /// другой файл (перетащили на WOTBO.exe), переключиться на него.
        /// </summary>
        public void OpenFromSignal(string logFilePath)
        {
            if (IsDisposed)
            {
                return;
            }

            ActivateFromSignal();

            string next = NormalizeLogPath(logFilePath);
            if (next.Length == 0)
            {
                return;
            }

            string current = NormalizeLogPath(_logFilePath);
            if (string.Equals(next, current, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!_started)
            {
                _logFilePath = next;
                return;
            }

            try
            {
                _logFilePath = next;
                _searchBox.Text = string.Empty;
                _searchTimer.Stop();
                _searchText = string.Empty;
                _selectedLevels = LogFilter.DefaultLevels;
                UpdateChipStyles();
                ClearNotice();
                LoadLogFile(_logFilePath);
                _list.Focus();
            }
            catch (Exception exception)
            {
                ShowNotice("Не удалось открыть журнал: " + exception.Message, ErrorColor, true);
            }
        }

        private static string NormalizeLogPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            try
            {
                return Path.GetFullPath(path.Trim());
            }
            catch
            {
                return path.Trim();
            }
        }

        private void AddChip(string prefix, LogLevelFilter mask, bool isAll, Color color)
        {
            var button = new Button
            {
                FlatStyle = FlatStyle.Flat,
                Font = _chipFont,
                Text = prefix,
                Cursor = SystemCursors.Hand,
                TabStop = true,
                UseVisualStyleBackColor = false,
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = ChipHoverColor;
            button.FlatAppearance.MouseDownBackColor = ChipActiveBackColor;

            var chip = new Chip
            {
                Button = button,
                Mask = mask,
                IsAll = isAll,
                Prefix = prefix,
                Color = color,
            };
            button.Click += delegate { ToggleChip(chip); };
            _chips.Add(chip);
            Controls.Add(button);
        }

        private Button CreateActionButton(string text, bool compact)
        {
            var button = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = compact ? _actionFont : _smallFont,
                Cursor = SystemCursors.Hand,
                TabStop = true,
                UseVisualStyleBackColor = false,
            };
            ApplyViewerButtonStyle(button, false);
            return button;
        }

        private static void ApplyViewerButtonStyle(Button button, bool latest)
        {
            if (button == null || button.IsDisposed)
            {
                return;
            }

            ThemePalette palette = LogTheme.Palette;
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.FlatAppearance.BorderSize = 1;
            if (latest)
            {
                button.BackColor = palette.LogLatestBackColor;
                button.ForeColor = palette.ToggleTextColor;
                button.FlatAppearance.BorderColor = palette.LogLatestBorderColor;
                button.FlatAppearance.MouseOverBackColor = palette.ToggleHoverColor;
                button.FlatAppearance.MouseDownBackColor = palette.TogglePressedColor;
            }
            else
            {
                button.BackColor = palette.ActionBackColor;
                button.ForeColor = palette.ActionTextColor;
                button.FlatAppearance.BorderColor = palette.ActionBorderColor;
                button.FlatAppearance.MouseOverBackColor = palette.ActionHoverColor;
                button.FlatAppearance.MouseDownBackColor = palette.ActionPressedColor;
            }

            button.Invalidate();
        }

        private static Color ChipColor(LogLevelFilter mask, bool isAll)
        {
            ThemePalette palette = LogTheme.Palette;
            if (isAll) return palette.LogChipAllColor;
            if ((mask & LogLevelFilter.Error) != 0) return palette.LogLevelErrorColor;
            if ((mask & LogLevelFilter.Warn) != 0) return palette.LogLevelWarnColor;
            if ((mask & LogLevelFilter.Info) != 0) return palette.LogLevelInfoColor;
            if ((mask & LogLevelFilter.Debug) != 0) return palette.LogLevelDebugColor;
            return palette.LogLevelTraceColor;
        }

        private void OpenLogFolder()
        {
            try
            {
                string path = Path.GetFullPath(_logFilePath);
                string arguments;
                if (File.Exists(path))
                {
                    arguments = "/select,\"" + path + "\"";
                }
                else
                {
                    string directory = Path.GetDirectoryName(path);
                    if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                    {
                        ShowNotice("Папка журнала не найдена", WarnColor, true);
                        return;
                    }

                    arguments = "\"" + directory + "\"";
                }

                Log.Info("UI", "открытие файла журнала в проводнике: " + path);
                Process.Start(new ProcessStartInfo("explorer.exe", arguments)
                {
                    UseShellExecute = true,
                });
            }
            catch (Exception exception)
            {
                Log.Error("UI", "не удалось открыть файл журнала", exception);
                ShowNotice("Не удалось открыть файл журнала: " + exception.Message, ErrorColor, true);
            }
        }

        private async void BeginOpenFade()
        {
            if (!SystemInformation.UserInteractive)
            {
                Opacity = 1;
                return;
            }

            // Даём дочерним контролам полностью перерисоваться на почти
            // прозрачном окне: иначе при плавном появлении первый кадр
            // показывает белые недорисованные прямоугольники.
            Opacity = 0.01;
            Refresh();
            Update();
            await Task.Delay(40);
            if (IsDisposed || _closingAnimation)
            {
                return;
            }

            StartFade(Opacity, 1, OpenFadeMs, false);
        }

        private void StartFade(double from, double to, int durationMs, bool closing)
        {
            _fadeFrom = Math.Max(0.0, Math.Min(1.0, from));
            _fadeTo = Math.Max(0.0, Math.Min(1.0, to));
            _fadeDurationMs = Math.Max(1, durationMs);
            _closingAnimation = closing;
            _fadeClock.Restart();
            _fadeTimer.Start();
        }

        private void OnFadeTick(object sender, EventArgs e)
        {
            double progress = Math.Min(1.0, _fadeClock.ElapsedMilliseconds / (double)_fadeDurationMs);
            double eased = progress * progress * (3.0 - 2.0 * progress);
            Opacity = Math.Max(0.0, Math.Min(1.0, _fadeFrom + (_fadeTo - _fadeFrom) * eased));

            if (progress < 1.0)
            {
                return;
            }

            _fadeTimer.Stop();
            if (_closingAnimation && _fadeTo <= 0.0)
            {
                _closeReady = true;
                Close();
            }
        }

        /// <summary>Поднять уже открытое окно журнала по сигналу из другого процесса.</summary>
        public void ActivateFromSignal()
        {
            if (IsDisposed)
            {
                return;
            }

            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }

            if (!Visible)
            {
                Show();
            }

            Activate();
            BringToFront();
            try
            {
                NativeMethods.SetForegroundWindow(Handle);
            }
            catch
            {
            }
        }

        private void OnLogViewerFormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !_closeReady)
            {
                e.Cancel = true;
                if (_closingAnimation)
                {
                    return;
                }

                if (!SystemInformation.UserInteractive)
                {
                    _closeReady = true;
                    Close();
                    return;
                }

                if (_themeFade != null) _themeFade.Cancel();
                StartFade(Opacity, 0, CloseFadeMs, true);
            }
        }

        private void ToggleChip(Chip chip)
        {
            if (chip.IsAll)
            {
                _selectedLevels = LogLevelFilter.None;
            }
            else
            {
                _selectedLevels ^= chip.Mask;
            }

            UpdateChipStyles();
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (_reader == null)
            {
                return;
            }

            _searchTimer.Stop();
            string text = (_searchBox.Text ?? string.Empty).Trim();
            _searchText = text;

            ClearNotice();
            UpdateCounts();
            RebuildView(true);
            _newEntries = 0;
            UpdateStatus();
        }

        private void UpdateCounts()
        {
            if (_reader == null)
            {
                return;
            }

            _counts = LogFilter.Count(_reader.Entries, _searchText);
            ApplyCounts();
        }

        private void AddCountsFor(IReadOnlyList<LogEntry> added)
        {
            if (added == null || added.Count == 0)
            {
                return;
            }

            for (int i = 0; i < added.Count; i++)
            {
                LogEntry entry = added[i];
                if (LogFilter.Matches(entry, LogLevelFilter.None, _searchText))
                {
                    _counts.Add(entry);
                }
            }

            ApplyCounts();
        }

        private void ApplyCounts()
        {
            LogLevelCounts counts = _counts;
            for (int i = 0; i < _chips.Count; i++)
            {
                Chip chip = _chips[i];
                int count;
                if (chip.IsAll) count = counts.Total;
                else if (chip.Mask == LogLevelFilter.Error) count = counts.Error;
                else if (chip.Mask == LogLevelFilter.Warn) count = counts.Warn;
                else if (chip.Mask == LogLevelFilter.Info) count = counts.Info;
                else if (chip.Mask == LogLevelFilter.Debug) count = counts.Debug;
                else count = counts.Trace;

                chip.Button.Text = chip.Prefix + " " + count;
            }

            UpdateChipStyles();
            LayoutChips();
        }

        private void UpdateChipStyles()
        {
            for (int i = 0; i < _chips.Count; i++)
            {
                Chip chip = _chips[i];
                chip.Color = ChipColor(chip.Mask, chip.IsAll);
                bool active = chip.IsAll
                    ? _selectedLevels == LogLevelFilter.None
                    : (_selectedLevels & chip.Mask) != 0;

                Color color = active
                    ? chip.Color
                    : Blend(chip.Color, ChipBackColor, 0.55f);
                chip.Button.ForeColor = color;
                chip.Button.BackColor = active ? ChipActiveBackColor : ChipBackColor;
                chip.Button.FlatAppearance.BorderColor = active ? chip.Color : ChipBorderColor;
            }
        }

        private void LayoutChips()
        {
            int x = Dpi.Px(12);
            int y = Dpi.Px(44);
            int gap = Dpi.Px(6);
            int height = Dpi.Px(27);

            for (int i = 0; i < _chips.Count; i++)
            {
                Button button = _chips[i].Button;
                Size measured = TextRenderer.MeasureText(
                    button.Text,
                    button.Font,
                    new Size(1000, 1000),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                int width = Math.Max(Dpi.Px(54), measured.Width + Dpi.Px(20));
                button.Bounds = new Rectangle(x, y, width, height);
                x += width + gap;
            }
        }

        private void LayoutControls()
        {
            if (_header == null || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                return;
            }

            int width = ClientSize.Width;
            int height = ClientSize.Height;

            _header.Bounds = new Rectangle(0, 0, width, Dpi.Px(HeaderHeight));
            _title.Location = new Point(Dpi.Px(13), Math.Max(0, (Dpi.Px(HeaderHeight) - _title.Height) / 2));
            int buttonWidth = Dpi.Px(40);
            _closeButton.Bounds = new Rectangle(
                width - buttonWidth, 0, buttonWidth, Dpi.Px(HeaderHeight));
            _pinButton.Bounds = new Rectangle(
                width - buttonWidth * 2, 0, buttonWidth, Dpi.Px(HeaderHeight));

            LayoutChips();

            int searchTop = Dpi.Px(80);
            int searchHeight = Dpi.Px(28);
            int copyWidth = Dpi.Px(142);
            int copyLeft = width - Dpi.Px(14) - copyWidth;
            int openWidth = Dpi.Px(196);
            int openLeft = copyLeft - Dpi.Px(8) - openWidth;
            int searchY = searchTop + Math.Max(0, (searchHeight - _searchBox.PreferredHeight) / 2);
            _searchBox.Bounds = new Rectangle(
                Dpi.Px(12), searchY, Math.Max(Dpi.Px(120), openLeft - Dpi.Px(10) - Dpi.Px(12)), _searchBox.PreferredHeight);
            _openLogButton.Bounds = new Rectangle(openLeft, searchTop, openWidth, searchHeight);
            _copyButton.Bounds = new Rectangle(copyLeft, searchTop, copyWidth, searchHeight);

            int statusTop = height - Dpi.Px(34);
            int listTop = Dpi.Px(116);
            _list.Bounds = new Rectangle(
                Dpi.Px(8),
                listTop,
                Math.Max(Dpi.Px(160), width - Dpi.Px(16)),
                Math.Max(Dpi.Px(40), statusTop - listTop - Dpi.Px(6)));

            _shownLabel.Bounds = new Rectangle(Dpi.Px(14), statusTop, Dpi.Px(310), Dpi.Px(23));
            int latestWidth = Dpi.Px(166);
            _latestButton.Bounds = new Rectangle(
                width - Dpi.Px(14) - latestWidth, statusTop - Dpi.Px(2), latestWidth, Dpi.Px(26));
            _followLabel.Bounds = new Rectangle(
                _latestButton.Left - Dpi.Px(12) - Dpi.Px(270),
                statusTop,
                Dpi.Px(270),
                Dpi.Px(23));
        }

        private void PaintHeader(object sender, PaintEventArgs e)
        {
            Rectangle bounds = _header.ClientRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            using (var brush = new LinearGradientBrush(
                bounds, HeaderTopColor, HeaderBottomColor, LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, bounds);
            }

            using (var pen = new Pen(HeaderBorderColor))
            {
                e.Graphics.DrawLine(pen, 0, bounds.Height - 1, bounds.Width, bounds.Height - 1);
            }
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Close();
            }
            else if (e.KeyCode == Keys.F12)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Activate();
            }
        }

        private void PollLog()
        {
            if (_reader == null)
            {
                return;
            }

            LogPollResult result;
            try
            {
                result = _reader.Poll();
            }
            catch (Exception exception)
            {
                ShowNotice("Ошибка чтения журнала: " + exception.Message, ErrorColor, false);
                return;
            }

            if (!string.IsNullOrEmpty(result.ErrorMessage))
            {
                ShowNotice("Ошибка чтения журнала: " + result.ErrorMessage, ErrorColor, false);
                return;
            }

            _fileMissing = result.FileMissing;

            if (result.Reset)
            {
                UpdateCounts();
                RebuildView(true);
                _newEntries = 0;
                UpdateStatus();
                return;
            }

            if (result.LastEntryChanged)
            {
                int before = _displayedEntryCount;
                AddCountsFor(result.Added);
                RebuildView(false, true);
                if (!_list.AutoFollow)
                {
                    _newEntries += Math.Max(0, _displayedEntryCount - before);
                }

                UpdateStatus();
                return;
            }

            if (result.Added.Count > 0)
            {
                AddCountsFor(result.Added);
                AppendEntries(result.Added);
            }

            UpdateStatus();
        }

        private void RebuildView(bool resetFollow, bool preserveSelection = false)
        {
            if (_reader == null)
            {
                return;
            }

            List<LogRow> rows = LogFilter.BuildRows(_reader.Entries, _selectedLevels, _searchText);
            _displayedRows.Clear();
            _displayedRows.AddRange(rows);
            _displayedEntryCount = 0;
            _lastDisplayedDate = null;

            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].IsHeader) continue;
                _displayedEntryCount++;
                if (rows[i].Entry.Timestamp.HasValue)
                {
                    _lastDisplayedDate = rows[i].Entry.Timestamp.Value.Date;
                }
            }

            UpdateEmptyText();
            _list.SetRows(_displayedRows, resetFollow, preserveSelection);
        }

        private void AppendEntries(IReadOnlyList<LogEntry> added)
        {
            var newRows = new List<LogRow>();
            int visible = 0;
            DateTime? lastDate = _lastDisplayedDate;

            for (int i = 0; i < added.Count; i++)
            {
                LogEntry entry = added[i];
                if (!LogFilter.Matches(entry, _selectedLevels, _searchText))
                {
                    continue;
                }

                if (entry.Timestamp.HasValue)
                {
                    DateTime date = entry.Timestamp.Value.Date;
                    if (!lastDate.HasValue || lastDate.Value != date)
                    {
                        newRows.Add(LogRow.Header(date));
                        lastDate = date;
                    }
                }

                newRows.Add(LogRow.ForEntry(entry));
                visible++;
            }

            _lastDisplayedDate = lastDate;
            if (newRows.Count == 0)
            {
                return;
            }

            _displayedRows.AddRange(newRows);
            _displayedEntryCount += visible;
            UpdateEmptyText();
            _list.AppendRows(newRows);

            if (!_list.AutoFollow)
            {
                _newEntries += visible;
            }
        }

        private void UpdateEmptyText()
        {
            bool filtered = _selectedLevels != LogLevelFilter.None || _searchText.Length > 0;
            if (_fileMissing && _reader != null && _reader.Entries.Count == 0)
            {
                _list.SetEmptyText("Файл журнала пока не создан");
            }
            else if (filtered && _reader != null && _reader.Entries.Count > 0)
            {
                _list.SetEmptyText("Нет записей по выбранному фильтру");
            }
            else
            {
                _list.SetEmptyText("Журнал пока пуст");
            }
        }

        private void UpdateStatus()
        {
            if (_reader == null)
            {
                return;
            }

            if (!_copyNoticeActive)
            {
                if (_fileMissing)
                {
                    if (_reader.Entries.Count == 0)
                    {
                        _shownLabel.Text = "Журнал пока пуст — файл ещё не создан";
                        _shownLabel.ForeColor = MutedColor;
                    }
                    else
                    {
                        _shownLabel.Text = "Файл недоступен — показаны последние загруженные записи";
                        _shownLabel.ForeColor = WarnColor;
                    }
                }
                else
                {
                    _shownLabel.Text = "Показано " + _displayedEntryCount + " из " + _reader.Entries.Count;
                    _shownLabel.ForeColor = MutedColor;
                }
            }

            bool follow = _list.AutoFollow;
            _followLabel.Text = follow
                ? "Обновляется автоматически"
                : (_newEntries > 0
                    ? "Новых записей: " + _newEntries
                    : "Автопрокрутка остановлена");
            _followLabel.ForeColor = follow ? SuccessColor : WarnColor;

            _latestButton.Visible = !follow || _newEntries > 0;
            _latestButton.Text = _newEntries > 0
                ? "К последним ↓  " + _newEntries
                : "К последним ↓";
        }

        private void CopyAllVisible()
        {
            if (_displayedEntryCount == 0)
            {
                return;
            }

            var builder = new StringBuilder();
            for (int i = 0; i < _displayedRows.Count; i++)
            {
                LogRow row = _displayedRows[i];
                if (row.IsHeader) continue;
                if (builder.Length > 0) builder.AppendLine();
                builder.Append(row.Entry.RawText);
            }

            try
            {
                Clipboard.SetText(builder.ToString());
                ShowNotice("Скопировано записей: " + _displayedEntryCount, SuccessColor, true);
            }
            catch (Exception exception)
            {
                ShowNotice("Не удалось скопировать: " + exception.Message, ErrorColor, true);
            }
        }

        private void ShowNotice(string text, Color color, bool temporary)
        {
            _shownLabel.Text = text;
            _shownLabel.ForeColor = color;
            _noticeTimer.Stop();
            _copyNoticeActive = temporary;
            if (temporary) _noticeTimer.Start();
        }

        private void ClearNotice()
        {
            _noticeTimer.Stop();
            _copyNoticeActive = false;
        }

        private static Color Blend(Color color, Color background, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)Math.Round(color.R * amount + background.R * (1f - amount)),
                (int)Math.Round(color.G * amount + background.G * (1f - amount)),
                (int)Math.Round(color.B * amount + background.B * (1f - amount)));
        }

        /// <summary>Перекрасить окно журнала с плавным fade старой темы.</summary>
        public void ApplyThemeAnimated()
        {
            if (IsDisposed)
            {
                return;
            }

            if (_themeFade == null || _closingAnimation)
            {
                ApplyTheme();
                return;
            }

            _themeFade.Start(ApplyTheme);
        }

        private void CheckSystemTheme()
        {
            if (IsDisposed)
            {
                return;
            }

            if (_themeFade != null && _themeFade.IsRunning)
            {
                return;
            }

            if (AppTheme.HasSystemChanges())
            {
                ApplyThemeAnimated();
            }
        }

        /// <summary>Перекрасить окно журнала под текущую тему.</summary>
        public void ApplyTheme()
        {
            if (IsDisposed)
            {
                return;
            }

            AppTheme.Reload();
            BackColor = WindowBackColor;
            ForeColor = TextColor;
            if (_title != null) _title.ForeColor = HeaderTextColor;
            if (_searchBox != null)
            {
                _searchBox.BackColor = SearchBackColor;
                _searchBox.ForeColor = TextColor;
            }

            ApplyViewerButtonStyle(_openLogButton, false);
            ApplyViewerButtonStyle(_copyButton, false);
            ApplyViewerButtonStyle(_latestButton, true);
            UpdateChipStyles();
            if (_list != null) _list.ApplyTheme();
            UpdateStatus();
            if (_header != null) _header.Invalidate(true);
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Application.RemoveMessageFilter(_wheelFilter);
                _pollTimer.Stop();
                _searchTimer.Stop();
                _noticeTimer.Stop();
                _fadeTimer.Stop();
                _pollTimer.Dispose();
                _searchTimer.Dispose();
                _noticeTimer.Dispose();
                _fadeTimer.Dispose();
                _themeTimer.Dispose();
                _themeFade.Dispose();
                _menu.Dispose();
            }

            base.Dispose(disposing);

            if (disposing)
            {
                _titleFont.Dispose();
                _chipFont.Dispose();
                _uiFont.Dispose();
                _actionFont.Dispose();
                _smallFont.Dispose();
            }
        }

        private enum HeaderIcon
        {
            Pin,
            Close,
        }

        /// <summary>
        /// Кнопка шапки журнала без собственной заливки: фоном служит
        /// градиент шапки, а иконка (булавка или крестик) рисуется кодом.
        /// </summary>
        private sealed class HeaderButton : Control
        {
            private readonly HeaderIcon _icon;
            private bool _pinned;
            private bool _hover;
            private bool _pressed;

            public HeaderButton(HeaderIcon icon)
            {
                _icon = icon;
                SetStyle(
                    ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.SupportsTransparentBackColor
                    | ControlStyles.Selectable,
                    true);
                BackColor = Color.Transparent;
                Cursor = SystemCursors.Hand;
                TabStop = true;
            }

            public event EventHandler Activated;

            public bool Pinned
            {
                get { return _pinned; }
                set
                {
                    if (_pinned == value) return;
                    _pinned = value;
                    Invalidate();
                }
            }

            private void Activate()
            {
                EventHandler handler = Activated;
                if (handler != null) handler(this, EventArgs.Empty);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                // Рисуем тот же вертикальный градиент, что у шапки: без
                // прямоугольника другого цвета вокруг кнопки.
                using (var brush = new LinearGradientBrush(
                    ClientRectangle, HeaderTopColor, HeaderBottomColor, LinearGradientMode.Vertical))
                {
                    e.Graphics.FillRectangle(brush, ClientRectangle);
                }

                // Нижняя разделительная линия шапки должна проходить и под кнопками.
                using (var pen = new Pen(HeaderBorderColor))
                {
                    e.Graphics.DrawLine(
                        pen,
                        0,
                        ClientRectangle.Height - 1,
                        ClientRectangle.Width,
                        ClientRectangle.Height - 1);
                }
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hover = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hover = false;
                _pressed = false;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                Focus();
                _pressed = true;
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left || !_pressed) return;
                _pressed = false;
                if (ClientRectangle.Contains(e.Location))
                {
                    Activate();
                }

                Invalidate();
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!Capture) _pressed = false;
                Invalidate();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    Activate();
                }
            }

            protected override void OnGotFocus(EventArgs e)
            {
                base.OnGotFocus(e);
                Invalidate();
            }

            protected override void OnLostFocus(EventArgs e)
            {
                base.OnLostFocus(e);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);

                Graphics g = e.Graphics;
                ThemePalette palette = LogTheme.Palette;
                if (_hover || _pressed)
                {
                    if (_icon == HeaderIcon.Close)
                    {
                        Color hoverBack = _pressed
                            ? palette.ClosePressedColor
                            : palette.CloseHoverColor;
                        using (var brush = new SolidBrush(hoverBack))
                        {
                            g.FillRectangle(brush, ClientRectangle);
                        }
                    }
                    else
                    {
                        Color back = palette.HeaderButtonHoverBack;
                        int alpha = back.A;
                        if (_pressed && alpha < 128) alpha = Math.Min(255, alpha * 2);
                        using (var brush = new SolidBrush(Color.FromArgb(alpha, back.R, back.G, back.B)))
                        {
                            g.FillRectangle(brush, ClientRectangle);
                        }
                    }
                }

                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color iconColor;
                if (_icon == HeaderIcon.Close)
                {
                    iconColor = _hover || _pressed
                        ? Color.White
                        : palette.CloseIconColor;
                }
                else
                {
                    iconColor = _pinned
                        ? palette.InfoColor
                        : (_hover || _pressed ? palette.HeaderButtonHoverIcon : palette.CloseIconColor);
                }

                float s = Math.Min(Width, Height) / 36f;
                if (s <= 0f) return;

                using (var pen = new Pen(iconColor, Math.Max(1.4f, 1.8f * s)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;

                    GraphicsState state = g.Save();
                    g.TranslateTransform(Width / 2f, Height / 2f);

                    if (_icon == HeaderIcon.Close)
                    {
                        g.DrawLine(pen, -5.5f * s, -5.5f * s, 5.5f * s, 5.5f * s);
                        g.DrawLine(pen, 5.5f * s, -5.5f * s, -5.5f * s, 5.5f * s);
                        g.Restore(state);
                    }
                    else
                    {
                        // Булавка: игла влево-вниз, шляпка вправо-вверх.
                        g.RotateTransform(-45f);

                        // Игла.
                        g.DrawLine(pen, -10.5f * s, 0f, -4f * s, 0f);

                        // Корпус: плоская левая грань и округлый выступ вправо.
                        using (var body = new GraphicsPath())
                        {
                            body.StartFigure();
                            body.AddLine(-4f * s, -5.2f * s, -1.5f * s, -5.2f * s);
                            body.AddBezier(
                                -1.5f * s, -5.2f * s,
                                1.6f * s, -5.2f * s,
                                3.2f * s, -2.4f * s,
                                3.2f * s, 0f);
                            body.AddBezier(
                                3.2f * s, 0f,
                                3.2f * s, 2.4f * s,
                                1.6f * s, 5.2f * s,
                                -1.5f * s, 5.2f * s);
                            body.AddLine(-1.5f * s, 5.2f * s, -4f * s, 5.2f * s);
                            body.CloseFigure();
                            g.DrawPath(pen, body);
                        }

                        // Шейка.
                        g.DrawLine(pen, 3.2f * s, -2f * s, 7f * s, -2f * s);
                        g.DrawLine(pen, 3.2f * s, 2f * s, 7f * s, 2f * s);

                        // Шляпка: вытянутый скруглённый контур.
                        using (var cap = new GraphicsPath())
                        {
                            float left = 7f * s;
                            float top = -5.2f * s;
                            float capWidth = 3.4f * s;
                            float capHeight = 10.4f * s;
                            float radius = 1.7f * s;
                            float d = radius * 2f;
                            cap.AddArc(left, top, d, d, 180, 90);
                            cap.AddArc(left + capWidth - d, top, d, d, 270, 90);
                            cap.AddArc(left + capWidth - d, top + capHeight - d, d, d, 0, 90);
                            cap.AddArc(left, top + capHeight - d, d, d, 90, 90);
                            cap.CloseFigure();
                            g.DrawPath(pen, cap);
                        }

                        g.Restore(state);
                    }
                }

                if (Focused)
                {
                    var focus = Rectangle.Inflate(ClientRectangle, -Dpi.Px(3), -Dpi.Px(3));
                    using (var focusPen = new Pen(LogTheme.Palette.InfoColor, 1f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        e.Graphics.DrawRectangle(focusPen, focus);
                    }
                }
            }
        }

        private sealed class Chip
        {
            public Button Button;
            public LogLevelFilter Mask;
            public bool IsAll;
            public string Prefix;
            public Color Color;
        }

        /// <summary>
        /// Колесо над списком должно прокручивать журнал, даже если фокус
        /// остался в поиске или на кнопке фильтра.
        /// </summary>
        private sealed class WheelMessageFilter : IMessageFilter
        {
            private const int WmMouseWheel = 0x020A;
            private readonly LogViewerForm _form;
            private readonly LogListView _list;

            public WheelMessageFilter(LogViewerForm form, LogListView list)
            {
                _form = form;
                _list = list;
            }

            public bool PreFilterMessage(ref Message message)
            {
                if (message.Msg != WmMouseWheel || _form == null || _form.IsDisposed
                    || !_form.Visible || Form.ActiveForm != _form)
                {
                    return false;
                }

                Point point = _list.PointToClient(Cursor.Position);
                if (!_list.ClientRectangle.Contains(point))
                {
                    return false;
                }

                int delta = unchecked((short)((long)message.WParam >> 16));
                _list.HandleWheel(delta);
                return true;
            }
        }
    }
}
