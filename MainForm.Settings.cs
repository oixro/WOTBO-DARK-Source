using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Network;
using WOTBO.UI;

namespace WOTBO
{
    /// <summary>
    /// Настройки самой WOTBO (не Windows): анимации, подсказки, журнал и
    /// переход на beta-канал. Открываются пунктом «Настройки» в левом меню.
    /// </summary>
    public partial class MainForm
    {
        private ScrollPanel panel_settings;
        private Label label_settings_title;
        private Button settingsLogsButton;
        private Button settingsBetaButton;
        private Button settingsChannelStableButton;
        private Button settingsChannelBetaButton;
        private Label settingsLogSizeLabel;
        private DarkTrackBar settingsLogSizeSlider;
        private Label settingsScaleInfoLabel;
        private Button[] settingsScaleButtons;
        private CheckBox settingsRememberTabCheck;
        private bool betaUpdateBusy;
        private bool betaOperationActive;

        /// <summary>Единый гвард параллельных beta-проверок и обновлений.</summary>
        private bool TryBeginBetaOperation()
        {
            if (betaOperationActive)
            {
                return false;
            }

            betaOperationActive = true;
            return true;
        }

        private void EndBetaOperation()
        {
            betaOperationActive = false;
        }

        private void SetupSettingsPanel()
        {
            panel_settings = new ScrollPanel
            {
                Name = "panel_settings",
                Location = panel1.Location,
                Size = panel1.Size,
                Visible = false,
            };
            Controls.Add(panel_settings);
            new PanelScroller(panel_settings);

            label_settings_title = new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.HeadingColor,
                Font = new Font(Font, FontStyle.Bold),
                Location = new Point(Dpi.Px(20), Dpi.Px(5)),
                Name = "label_settings_title",
                Text = "Настройки WOTBO",
            };
            panel_settings.Controls.Add(label_settings_title);

            MoveToSettings(checkBox_animation, 30, 20);
            checkBox_animation.Enabled = true;
            checkBox_animation.Text = "Анимации интерфейса";
            toolTip1.SetToolTip(
                checkBox_animation,
                "Плавные переходы разделов, галочек и стрелок отката");
            bool animations = AppSettings.AnimationsEnabled;
            animation = animations;
            UiMotion.SetEnabled(animations);
            checkBox_animation.Checked = animations;
            checkBox_animation.CheckedChanged += delegate
            {
                animation = checkBox_animation.Checked;
                AppSettings.AnimationsEnabled = animation;
                UiMotion.SetEnabled(animation);
                Log.Info(
                    "UI",
                    animation
                        ? "анимации интерфейса включены"
                        : "анимации интерфейса выключены");
            };

            settingsRememberTabCheck = new WotboCheckBox
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                Checked = AppSettings.RememberLastTab,
                ForeColor = LogTheme.TextColor,
                Font = panel_ui_1.Font,
                Location = new Point(Dpi.Px(20), Dpi.Px(90)),
                Name = "settings_remember_tab",
                Text = "Запоминать последнюю вкладку",
                UseVisualStyleBackColor = true,
            };
            settingsRememberTabCheck.CheckedChanged += delegate
            {
                AppSettings.RememberLastTab = settingsRememberTabCheck.Checked;
                Log.Info(
                    "UI",
                    settingsRememberTabCheck.Checked
                        ? "запоминание последней вкладки включено"
                        : "запоминание последней вкладки выключено");
            };
            panel_settings.Controls.Add(settingsRememberTabCheck);

            panel_settings.Controls.Add(CreateSettingsHeader("Журнал", 120));

            settingsLogsButton = CreateSettingsButton("Открыть журнал", 140, 170);
            LogTheme.StyleActionButton(settingsLogsButton, true);
            settingsLogsButton.Name = "settings_logs";
            toolTip1.SetToolTip(settingsLogsButton, "Открыть журнал WOTBO (F12)");
            settingsLogsButton.Click += delegate
            {
                Log.Info("UI", "открытие журнала из настроек");
                ShowLogViewer();
            };
            panel_settings.Controls.Add(settingsLogsButton);

            int logMb = AppSettings.LogMaxMb;
            settingsLogSizeLabel = new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.TextColor,
                Font = panel_ui_1.Font,
                Location = new Point(Dpi.Px(20), Dpi.Px(170)),
                Name = "settings_log_size_label",
                Text = "Максимальный размер журнала: " + logMb + " МБ",
            };
            panel_settings.Controls.Add(settingsLogSizeLabel);

            settingsLogSizeSlider = new DarkTrackBar
            {
                Name = "settings_log_size",
                Location = new Point(Dpi.Px(20), Dpi.Px(186)),
                Size = new Size(Dpi.Px(235), Dpi.Px(22)),
                Minimum = AppSettings.MinLogMaxMb,
                Maximum = AppSettings.MaxLogMaxMb,
                Value = logMb,
            };
            settingsLogSizeSlider.ValueChanged += delegate
            {
                int value = settingsLogSizeSlider.Value;
                settingsLogSizeLabel.Text = "Максимальный размер журнала: " + value + " МБ";
                AppSettings.LogMaxMb = value;
                var logger = Log.Instance as AppLogger;
                if (logger != null)
                {
                    logger.MaxFileBytes = value * 1024L * 1024L;
                }

                Log.Info("UI", "лимит журнала: " + value + " МБ");
            };
            toolTip1.SetToolTip(
                settingsLogSizeSlider,
                "При достижении лимита старые записи удаляются с начала файла");
            panel_settings.Controls.Add(settingsLogSizeSlider);

            panel_settings.Controls.Add(CreateSettingsHeader("Обновления", 216));

            settingsChannelStableButton = CreateSettingsButton("Стабильный", 236, 115);
            settingsChannelStableButton.Name = "settings_channel_stable";
            toolTip1.SetToolTip(
                settingsChannelStableButton,
                "Публичные версии; beta-сборки не проверяются и не предлагаются");
            settingsChannelStableButton.Click += delegate { SetBetaChannel(false); };
            panel_settings.Controls.Add(settingsChannelStableButton);

            settingsChannelBetaButton = CreateSettingsButton("Beta", 236, 84);
            settingsChannelBetaButton.Name = "settings_channel_beta";
            settingsChannelBetaButton.Left = Dpi.Px(141);
            toolTip1.SetToolTip(
                settingsChannelBetaButton,
                "Проверять последние сборки master при запуске");
            settingsChannelBetaButton.Click += delegate { SetBetaChannel(true); };
            panel_settings.Controls.Add(settingsChannelBetaButton);

            settingsBetaButton = CreateSettingsButton("Обновиться до beta версии", 266, 190);
            LogTheme.StyleActionButton(settingsBetaButton, true);
            settingsBetaButton.Name = "settings_beta";
            toolTip1.SetToolTip(
                settingsBetaButton,
                "Скачать последнюю beta-сборку из GitHub Actions (master) и перезапустить WOTBO");
            settingsBetaButton.Click += SettingsBetaButton_Click;
            panel_settings.Controls.Add(settingsBetaButton);

            panel_settings.Controls.Add(CreateSettingsHeader("Интерфейс", 302));

            var scaleLabel = new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.TextColor,
                Font = panel_ui_1.Font,
                Location = new Point(Dpi.Px(20), Dpi.Px(320)),
                Name = "settings_scale_label",
                Text = "Масштаб интерфейса:",
            };
            panel_settings.Controls.Add(scaleLabel);

            settingsScaleInfoLabel = new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.MutedColor,
                Font = panel_ui_1.Font,
                Location = new Point(Dpi.Px(20), Dpi.Px(336)),
                Name = "settings_scale_info",
            };
            panel_settings.Controls.Add(settingsScaleInfoLabel);

            settingsScaleButtons = new Button[AppSettings.UiScaleChoices.Length];
            for (int i = 0; i < AppSettings.UiScaleChoices.Length; i++)
            {
                int percent = AppSettings.UiScaleChoices[i];
                int effective = Dpi.EffectiveScalePercent(percent);
                Button scaleButton = CreateSettingsButton(effective + "%", 356, 58);
                scaleButton.Name = "settings_scale_" + percent;
                scaleButton.Left = Dpi.Px(20 + i * 62);
                scaleButton.Tag = percent;
                toolTip1.SetToolTip(
                    scaleButton,
                    "Итоговый масштаб " + effective + "% (Windows "
                    + Dpi.SystemScalePercent + "% × " + percent
                    + "% WOTBO); применяется сразу");
                scaleButton.Click += delegate(object sender, EventArgs args)
                {
                    ChangeUiScale((int)((Button)sender).Tag);
                };
                settingsScaleButtons[i] = scaleButton;
                panel_settings.Controls.Add(scaleButton);
            }

            UpdateBetaChannelUi();
            UpdateScaleUi();
        }

        private Label CreateSettingsHeader(string text, int top)
        {
            return new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.MutedColor,
                Font = new Font(panel_ui_1.Font, FontStyle.Bold),
                Location = new Point(Dpi.Px(20), Dpi.Px(top)),
                Text = text,
            };
        }

        /// <summary>Переключить канал обновлений: стабильный или beta.</summary>
        private void SetBetaChannel(bool beta)
        {
            if (AppSettings.BetaChannel == beta)
            {
                return;
            }

            AppSettings.BetaChannel = beta;
            Log.Info(
                "Update",
                beta ? "включён beta-канал обновлений" : "включён стабильный канал обновлений");
            UpdateBetaChannelUi();
        }

        /// <summary>
        /// Сменить пользовательский масштаб на лету: окно плавно затухает,
        /// пока прозрачно пересчитываются контролы, шрифты и размер окна,
        /// затем проявляется обратно. Без анимаций масштаб меняется сразу.
        /// </summary>
        private void ChangeUiScale(int percent)
        {
            if (themeFade != null && themeFade.IsRunning)
            {
                return;
            }

            int selected = AppSettings.NormalizeUiScale(percent);
            float target = selected / 100f;
            if (Math.Abs(target - Dpi.UserScale) < 0.0001f)
            {
                UpdateScaleUi();
                return;
            }

            Action apply = delegate
            {
                AppSettings.UiScalePercent = selected;
                ApplyUiScale(target);
                UpdateScaleUi();
                Log.Info(
                    "UI",
                    "масштаб интерфейса: " + selected + "% от Windows, итог "
                    + Dpi.EffectiveScalePercent(selected) + "% (применён)");
            };

            if (themeFade != null)
            {
                themeFade.Start(apply);
            }
            else
            {
                apply();
            }
        }

        /// <summary>Пересчитать уже созданные контролы под новый масштаб.</summary>
        private void ApplyUiScale(float scale)
        {
            float current = Dpi.UserScale;
            float ratio = current > 0f ? scale / current : 1f;

            _layoutReady = false;
            try
            {
                // Сначала возвращаем прокрученные списки в начало в старом
                // масштабе: их смещение не должно попасть под Control.Scale.
                PanelScroller.ResetAll();

                SuspendLayout();
                try
                {
                    if (Math.Abs(ratio - 1f) > 0.0001f)
                    {
                        Scale(new SizeF(ratio, ratio));
                        Dpi.ScaleFonts(this, ratio);
                    }

                    Dpi.SetUserScale(scale);
                    if (PanelMain != null)
                    {
                        Dpi.Configure(PanelMain, 395f);
                    }
                }
                finally
                {
                    ResumeLayout(false);
                }

                FormPainter.HeaderHeight = Dpi.Scale(this, 36);
                ApplyWindowSize();
            }
            finally
            {
                _layoutReady = true;
            }

            PanelScroller.ResetAll();
            if (pcInfo != null)
            {
                pcInfo.Relayout();
            }

            if (navIndicator != null)
            {
                if (_activeNavLabel != null)
                {
                    navIndicator.PointTo(_activeNavLabel, false);
                }
                else
                {
                    navIndicator.Clear();
                }
            }

            PerformLayout();
            CenterToScreen();
            Invalidate(true);
            if (themeToggleButton != null)
            {
                themeToggleButton.Invalidate();
            }
        }

        private void UpdateScaleUi()
        {
            int current = AppSettings.UiScalePercent;
            int system = Dpi.SystemScalePercent;
            int effective = Dpi.EffectiveScalePercent(current);

            if (settingsScaleInfoLabel != null && !settingsScaleInfoLabel.IsDisposed)
            {
                settingsScaleInfoLabel.Text =
                    "Windows " + system + "% × " + current + "% = " + effective + "%";
            }

            if (settingsScaleButtons == null) return;
            foreach (Button button in settingsScaleButtons)
            {
                if (button == null || button.IsDisposed) continue;
                int percent = (int)button.Tag;
                StyleSettingsToggle(button, percent == current);
            }
        }

        private static void StyleSettingsToggle(Button button, bool selected)
        {
            LogTheme.StyleToggleButton(button, selected);
            button.Invalidate();
        }

        private Button CreateSettingsButton(string text, int top, int width)
        {
            var button = new Button
            {
                Font = panel_ui_1.Font,
                Location = new Point(Dpi.Px(20), Dpi.Px(top)),
                Size = new Size(Dpi.Px(width), Dpi.Px(25)),
                TabStop = false,
                Text = text,
            };
            LogTheme.StyleActionButton(button, false);
            return button;
        }

        /// <summary>Текст кнопки beta зависит от того, на каком канале WOTBO.</summary>
        private void UpdateBetaChannelUi()
        {
            if (settingsBetaButton == null || settingsBetaButton.IsDisposed)
            {
                return;
            }

            bool beta = AppSettings.BetaChannel;
            string text = beta ? "Обновить beta версию" : "Обновиться до beta версии";
            settingsBetaButton.Text = text;

            int measured = TextRenderer.MeasureText(text, settingsBetaButton.Font).Width;
            int width = Math.Max(Dpi.Px(170), measured + Dpi.Px(24));
            settingsBetaButton.Size = new Size(width, Dpi.Px(25));

            if (settingsChannelStableButton != null && !settingsChannelStableButton.IsDisposed)
            {
                StyleSettingsToggle(settingsChannelStableButton, !beta);
            }

            if (settingsChannelBetaButton != null && !settingsChannelBetaButton.IsDisposed)
            {
                StyleSettingsToggle(settingsChannelBetaButton, beta);
            }
        }

        private async void SettingsBetaButton_Click(object sender, EventArgs e)
        {
            if (!TryBeginBetaOperation())
            {
                return;
            }

            try
            {
                bool wasBeta = AppSettings.BetaChannel;
                string title = wasBeta ? "Обновить beta версию" : "Обновиться до beta версии";
                string question = wasBeta
                    ? "Проверить и установить свежую beta-сборку WOTBO?"
                    : "Скачать и установить beta-версию WOTBO?";
                DialogResult answer = WotboMessageBox.Show(
                    question + "\n\n"
                    + "Будет загружена последняя сборка master из GitHub Actions.\n"
                    + "После установки WOTBO перезапустится. Beta может содержать ошибки.",
                    title,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    return;
                }

                await RunBetaUpdateAsync(title);
            }
            finally
            {
                EndBetaOperation();
            }
        }

        /// <summary>
        /// Проверка актуальности beta при запуске. Если последняя успешная
        /// сборка master новее установленной, показывает список изменений
        /// и предлагает обновиться.
        /// </summary>
        private async Task CheckBetaUpdatesAsync()
        {
            if (ScreenshotMode || !TryBeginBetaOperation())
            {
                return;
            }

            try
            {
                string localCommit = BetaUpdateService.ReadBuildCommit(Assembly.GetExecutingAssembly());
                BetaCheckResult check = await Task.Run(
                    () => BetaUpdateService.CheckForUpdate(AppServices.Network, localCommit));

                Log.Info(
                    "Update",
                    "beta: локальная " + (localCommit.Length > 0 ? localCommit : "без метки")
                    + ", последняя " + (check.LatestCommit ?? "?")
                    + ", обновление=" + check.UpdateAvailable
                    + (string.IsNullOrEmpty(check.Error) ? string.Empty : ", ошибка=" + check.Error));

                if (!string.IsNullOrEmpty(check.Error))
                {
                    Log.Warn("Update", "проверка beta не удалась: " + check.Error);
                    return;
                }

                if (!check.UpdateAvailable)
                {
                    Log.Info("Update", "beta актуальна");
                    return;
                }

                if (!AppSettings.BetaChannel)
                {
                    Log.Info("Update", "beta-проверка отменена: выбран стабильный канал");
                    return;
                }

                if (IsMutationInProgress)
                {
                    Log.Info("Update", "beta-проверка отложена: идёт применение или откат твика");
                    return;
                }

                string currentLabel = ShortCommit(localCommit, "без метки");
                string latestLabel = ShortCommit(check.LatestCommit, "?");
                string subtitle =
                    "Установлена: " + curver + " (" + currentLabel + ")\r\n"
                    + "Новая beta: сборка #" + check.RunNumber + " (" + latestLabel + ")";

                bool accepted;
                using (var dialog = new UpdateChangesForm(
                    "Обновление beta",
                    "Доступна новая beta-версия",
                    subtitle,
                    check.ReleaseName,
                    check.ReleaseNotes,
                    check.ChangesAreDelta))
                {
                    accepted = dialog.ShowDialog(this) == DialogResult.OK;
                }

                if (!accepted)
                {
                    Log.Info("Update", "обновление beta отложено пользователем");
                    return;
                }

                if (!AppSettings.BetaChannel)
                {
                    Log.Info("Update", "обновление beta отменено: выбран стабильный канал");
                    return;
                }

                await RunBetaUpdateAsync("Обновить beta версию");
            }
            catch (Exception exception)
            {
                Log.Error("Update", "проверка beta не удалась", exception);
            }
            finally
            {
                EndBetaOperation();
            }
        }

        private static string ShortCommit(string commit, string fallback)
        {
            if (string.IsNullOrEmpty(commit)) return fallback;
            return commit.Length > 7 ? commit.Substring(0, 7) : commit;
        }

        private async Task RunBetaUpdateAsync(string title)
        {
            if (betaUpdateBusy || !betaOperationActive)
            {
                return;
            }

            if (IsMutationInProgress)
            {
                Log.Warn("Update", "beta-обновление отложено: идёт применение или откат твика");
                WotboMessageBox.Show(
                    "Дождитесь завершения применения или отката твика и повторите обновление.",
                    title,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            betaUpdateBusy = true;
            if (settingsBetaButton != null && !settingsBetaButton.IsDisposed)
            {
                settingsBetaButton.Enabled = false;
                settingsBetaButton.Text = "Загрузка beta…";
            }

            if (settingsChannelStableButton != null && !settingsChannelStableButton.IsDisposed)
            {
                settingsChannelStableButton.Enabled = false;
            }

            if (settingsChannelBetaButton != null && !settingsChannelBetaButton.IsDisposed)
            {
                settingsChannelBetaButton.Enabled = false;
            }

            string id = Guid.NewGuid().ToString("N");
            string directory = Path.Combine(Path.GetTempPath(), "wotbo-beta-" + id);
            string zipPath = Path.Combine(directory, "WOTBO-x64.zip");
            string exePath = Path.Combine(directory, "WOTBO.exe");
            bool installLaunched = false;
            bool closeAfterInstall = false;

            try
            {
                Directory.CreateDirectory(directory);

                using (var download = new DownloadForm(title, BetaUpdateService.DownloadUrl, zipPath))
                {
                    download.Run();
                    if (download.Canceled)
                    {
                        Log.Info("Update", "загрузка beta отменена пользователем");
                        return;
                    }

                    if (download.Error != null)
                    {
                        throw new InvalidOperationException(
                            "Не удалось скачать beta-сборку: " + download.Error.Message,
                            download.Error);
                    }
                }

                string extractedHash = null;
                using (var busy = new BusyForm(title, "Распаковываем beta-сборку…"))
                {
                    busy.Run(delegate
                    {
                        extractedHash = BetaUpdateService.ExtractExecutable(zipPath, exePath);
                    });

                    if (busy.Error != null)
                    {
                        throw busy.Error;
                    }
                }

                TryDeleteFile(zipPath);

                string currentHash = BetaUpdateService.ComputeSha256(exepath);
                if (string.Equals(extractedHash, currentHash, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Info("Update", "последняя beta-сборка уже установлена (SHA-256 совпадает)");
                    if (!AppSettings.BetaChannel)
                    {
                        AppSettings.BetaChannel = true;
                        UpdateBetaChannelUi();
                    }

                    WotboMessageBox.Show(
                        "Установлена последняя beta-версия.\n\nНовая сборка пока не готова.",
                        title,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                Log.Info(
                    "Update",
                    "устанавливаем beta: " + BetaUpdateService.DownloadUrl
                    + ", SHA-256 " + extractedHash);

                AppSettings.BetaChannel = true;
                if (settingsBetaButton != null && !settingsBetaButton.IsDisposed)
                {
                    settingsBetaButton.Text = "Перезапуск…";
                }

                await AppServices.UpdateCoordinator.InstallPreparedAsync(
                    exePath,
                    null,
                    exename,
                    exepath,
                    contexpath);
                installLaunched = true;
                closeAfterInstall = true;
            }
            catch (Exception exception)
            {
                Log.Error("Update", "не удалось обновить beta-версию", exception);
                WotboMessageBox.Show(
                    "Не удалось обновить beta-версию.\n\n"
                    + exception.Message
                    + "\n\nПроверьте подключение к интернету и попробуйте позже.",
                    title,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            finally
            {
                betaUpdateBusy = false;
                if (!IsDisposed && !installLaunched
                    && settingsBetaButton != null && !settingsBetaButton.IsDisposed)
                {
                    settingsBetaButton.Enabled = true;
                    if (settingsChannelStableButton != null && !settingsChannelStableButton.IsDisposed)
                    {
                        settingsChannelStableButton.Enabled = true;
                    }

                    if (settingsChannelBetaButton != null && !settingsChannelBetaButton.IsDisposed)
                    {
                        settingsChannelBetaButton.Enabled = true;
                    }

                    UpdateBetaChannelUi();
                }

                TryDeleteFile(zipPath);
                TryDeleteFile(exePath);
                TryDeleteDirectory(directory);

                if (closeAfterInstall && !IsDisposed)
                {
                    Log.Info("Update", "установка beta запущена, закрываем WOTBO для замены exe");
                    Close();
                }
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
            }
        }

        /// <summary>Перенести существующий контрол на панель настроек.</summary>
        private void MoveToSettings(Control control, int top, int left)
        {
            if (control == null)
            {
                return;
            }

            Control parent = control.Parent;
            if (parent != null)
            {
                parent.Controls.Remove(control);
            }

            control.Location = new Point(Dpi.Px(left), Dpi.Px(top));

            var checkBox = control as CheckBox;
            if (checkBox != null)
            {
                checkBox.BackColor = Color.Transparent;
                checkBox.ForeColor = LogTheme.TextColor;
            }

            panel_settings.Controls.Add(control);
        }

        private Control FindRollback(string name)
        {
            Control[] matches = Controls.Find(name, true);
            return matches.Length > 0 ? matches[0] : null;
        }
    }
}
