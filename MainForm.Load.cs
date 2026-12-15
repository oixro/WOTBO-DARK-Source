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
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Properties;
using WOTBO.Services.Defender;
using WOTBO.Services.Hardware;
using WOTBO.Services.Network;
using WOTBO.Services.Registry;
using WOTBO.Services.Tweaks;
using WOTBO.Services.Windows;
using WOTBO.UI;
namespace WOTBO
{
    public partial class MainForm
    {
        #region открытие
        private void SetupTweakTooltipsToggle()
        {
            back_ui_tooltips = new PictureBox
            {
                Name = "back_ui_tooltips",
                Location = new Point(Dpi.Px(0), Dpi.Px(50)),
                Size = new Size(Dpi.Px(15), Dpi.Px(15)),
                SizeMode = PictureBoxSizeMode.StretchImage,
                BackgroundImage = back_animations.BackgroundImage,
                BackgroundImageLayout = ImageLayout.Stretch,
                TabStop = false,
                Cursor = SystemCursors.Hand,
                Visible = false,
            };
            back_ui_tooltips.Click += back_ui_tooltips_Click;

            checkBox_tweak_tooltips = new CheckBox
            {
                Name = "checkBox_tweak_tooltips",
                Text = "Показывать подсказки о применённых твиках",
                AutoSize = true,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(Dpi.Px(20), Dpi.Px(50)),
                Font = panel_ui_1.Font,
                TabIndex = 100,
                UseVisualStyleBackColor = true,
            };
            checkBox_tweak_tooltips.CheckedChanged += CheckBox_CheckedChanged;

            panel_settings.Controls.Add(back_ui_tooltips);
            panel_settings.Controls.Add(checkBox_tweak_tooltips);

            SetupTooltipsToggle();

            bool enabled = AppSettings.TweakTooltipsEnabled;
            bool applied = AppServices.Tweaks.IsApplied("ui.tweakTooltips");

            // Приводим состояние в порядок, если настройка осталась от
            // прежней версии или state потерян.
            if (enabled && !applied)
            {
                AppServices.Tweaks.MarkApplied("ui.tweakTooltips", null);
                applied = true;
            }
            else if (applied && !enabled)
            {
                AppSettings.TweakTooltipsEnabled = true;
                enabled = true;
            }

            TweakHoverInfo.SetEnabled(enabled);
            back_ui_tooltips.Visible = applied;
            checkBox_tweak_tooltips.Enabled = !applied;
            checkBox_tweak_tooltips.Checked = false;
        }

        /// <summary>
        /// Твик «Отключить описание твика при наведении»: гасит toolTip1.
        /// Работает как остальные твики — через «Применить», со стрелкой отката.
        /// </summary>
        private void SetupTooltipsToggle()
        {
            back_ui_tooltips_desc = new PictureBox
            {
                Name = "back_ui_tooltips_desc",
                Location = new Point(Dpi.Px(0), Dpi.Px(70)),
                Size = new Size(Dpi.Px(15), Dpi.Px(15)),
                SizeMode = PictureBoxSizeMode.StretchImage,
                BackgroundImage = back_animations.BackgroundImage,
                BackgroundImageLayout = ImageLayout.Stretch,
                TabStop = false,
                Cursor = SystemCursors.Hand,
                Visible = false,
            };
            back_ui_tooltips_desc.Click += delegate { RollbackTooltipsDescription(); };

            checkBox_tooltips = new CheckBox
            {
                Name = "checkBox_tooltips",
                Text = "Отключить описание твика при наведении",
                AutoSize = true,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(Dpi.Px(20), Dpi.Px(70)),
                Font = panel_ui_1.Font,
                TabIndex = 101,
                UseVisualStyleBackColor = true,
            };
            checkBox_tooltips.CheckedChanged += CheckBox_CheckedChanged;

            panel_settings.Controls.Add(back_ui_tooltips_desc);
            panel_settings.Controls.Add(checkBox_tooltips);

            bool hidden = !AppSettings.TooltipsEnabled;
            bool applied = AppServices.Tweaks.IsApplied("ui.tooltips");

            // Настройка и состояние могут разойтись (старая версия, ручная
            // правка реестра) — приводим к состоянию твика.
            if (hidden && !applied)
            {
                AppServices.Tweaks.MarkApplied("ui.tooltips", null);
                applied = true;
            }
            else if (applied && !hidden)
            {
                AppSettings.TooltipsEnabled = false;
            }

            toolTip1.Active = !applied;
            back_ui_tooltips_desc.Visible = applied;
            checkBox_tooltips.Enabled = !applied;
            checkBox_tooltips.Checked = false;
        }

        private void ApplyTooltipsDescription()
        {
            using (TweakScope.Apply("ui.tooltips"))
            {
                AppSettings.TooltipsEnabled = false;
                toolTip1.Active = false;
            }

            checkBox_tooltips.Checked = false;
            checkBox_tooltips.Enabled = false;
            back_ui_tooltips_desc.Visible = true;
        }

        private void RollbackTooltipsDescription()
        {
            using (TweakScope.Rollback("ui.tooltips"))
            {
                AppSettings.TooltipsEnabled = true;
                toolTip1.Active = true;
                checkBox_tooltips.Checked = false;
                checkBox_tooltips.Enabled = true;
                back_ui_tooltips_desc.Visible = false;
            }
        }

        private void ApplyTweakTooltips()
        {
            using (TweakScope.Apply("ui.tweakTooltips"))
            {
                AppSettings.TweakTooltipsEnabled = true;
                TweakHoverInfo.SetEnabled(true);
            }

            checkBox_tweak_tooltips.Checked = false;
            checkBox_tweak_tooltips.Enabled = false;
            back_ui_tooltips.Visible = true;
        }

        private void RollbackTweakTooltips()
        {
            using (TweakScope.Rollback("ui.tweakTooltips"))
            {
                AppSettings.TweakTooltipsEnabled = false;
                TweakHoverInfo.SetEnabled(false);
                checkBox_tweak_tooltips.Checked = false;
                checkBox_tweak_tooltips.Enabled = true;
                back_ui_tooltips.Visible = false;
            }
        }

        void MainForm_Load(object sender, EventArgs e)
        {
            Log.Info("App", $"==============WOTBO {version} ==============");
            ApplyWindowSize();
            CenterToScreen();
            // Окно остаётся прозрачным до первого полного кадра: иначе видно
            // белые прямоугольники контролов, ещё не успевших отрисоваться.
            Opacity = ScreenshotMode ? 1 : 0;

            // Убираем следы удалённого твика AlwaysOnTop у старых установок.
            WOTBO.Services.Windows.LegacyCleanup.RemoveAlwaysOnTop(AppServices.TweakContext);
            WOTBO.Services.Windows.LegacyCleanup.RemoveNdisWatchdogs(AppServices.TweakContext);
            WOTBO.Services.Windows.LegacyCleanup.RemoveNvidiaPower(AppServices.TweakContext);

            Log.Debug("UI", $"dpi aware={NativeMethods.DpiAwareness()}, dpi={DeviceDpi}, screen={Screen.FromControl(this).Bounds}, client={ClientSize.Width}x{ClientSize.Height}, autoscale={AutoScaleDimensions}");

            #region проверка запущенна ли + eula
            AppServices.Startup.EnsureSingleInstance(exename, exepath);
            if (AppBootstrap.CtrlHeldAtLaunch && !AppServices.Startup.IsEulaAccepted())
            {
                AppServices.Startup.AcceptEula();
                Log.Info("App", "EULA принято автоматически (запуск с зажатым Ctrl)");
            }
            if (!AppServices.Startup.IsEulaAccepted())
            {
                Log.Info("App", "eula null");
                EulaForm eula = new EulaForm();
                eula.ShowDialog();

                // Закрыли окно, не приняв условия (Alt+F4) — выходим,
                // иначе главное окно откроется без согласия.
                if (!AppServices.Startup.IsEulaAccepted())
                {
                    Log.Info("App", "EULA не принята — выход");
                    Close();
                    return;
                }
            }
            AppServices.Startup.MigrateState();
            #endregion
            #region проверка версии Windows
            WindowsVersionInfo winVersion = AppServices.WindowsVersion.Detect();

            if (winVersion.IsKnown && winVersion.IsBuildValid)
            {
                win10 = winVersion.IsWindows10;

                if (winVersion.IsWindows11)
                {
                    Log.Info("Windows", $"Windows is win 10? {win10}");
                    label_winver.Text = $"Windows 11 {winVersion.DisplayVersion} Build:{winVersion.Build}";
                }
                else if (winVersion.IsOldWindows10)
                {
                    Log.Info("Windows", $"Windows 10 <20H2 ");
                    MessageBox.Show("Рекомендуется использовать Windows 10 20H2 и выше! \nЭффективность настройки не гарантирована",
                        "Windows optimization tool by oixro (WOTBO)", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    label_winver.Text = $"(Old) Windows 10 {winVersion.DisplayVersion} Build:{winVersion.Build}";
                }
                else
                {
                    Log.Info("Windows", $"Windows 10 {winVersion.Build} ");
                    label_winver.Text = $"Windows 10 {winVersion.DisplayVersion} Build:{winVersion.Build}";
                }
            }
            else
            {
                MessageBox.Show("Не удалось получить информацию о версии Windows.", "Windows optimization tool by oixro (WOTBO)",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
            if (win10)
            {
                // Твики, которые на Windows 10 ничего не делают: классическое
                // контекстное меню и «шапка» проводника есть только в Win11.
                // Mica (ExplorerBlurMica) работает и на десятке, её не трогаем.
                checkBox_contex.Enabled = false;
                checkBox_pro_1.Enabled = false;
                checkBox_shapka.Enabled = false;
                Log.Info("Windows", $"чеки под win 11 для win10 отключены");
            }
            #endregion
            Log.Debug("Startup", "load ready, showing window");
            // Всё тяжёлое — после первого кадра: настройки, вкладки,
            // распаковка, PcInfo и Detect-ы больше не задерживают показ окна.
            Shown += delegate
            {
                Log.Debug("Startup", "shown");
                BeginInvoke(new Action(FinishStartup));
            };
        }

        /// <summary>
        /// Вторая половина запуска. Вызывается после первого кадра, чтобы окно
        /// появлялось сразу, а не после распаковки и всех Detect-ов.
        /// </summary>
        private async void FinishStartup()
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            var watch = Stopwatch.StartNew();
            Log.Debug("Startup", "FinishStartup begin");
            try
            {
                // Показываем окно сразу: на экране только статичный welcome-экран,
                // все вкладки ещё скрыты, поэтому тяжёлая инициализация ниже
                // уже не может ничего «мигнуть» на видимой части.
                LayoutForSize();
                await FadeInAsync();
                if (IsDisposed || Disposing) return;
                long fadeMs = watch.ElapsedMilliseconds;

                if (AppBootstrap.CtrlHeldAtLaunch)
                {
                    TweakState altDefenderState = AppServices.TweakCatalog
                        .Get("main.defender")
                        .Detect(AppServices.TweakContext);
                    if (altDefenderState != TweakState.Applied)
                    {
                        // Скрытый Ctrl-запуск: не тратим время на панели, detect
                        // и фоновые проверки — сразу запускаем отключение Defender.
                        // Если применение не удалось, продолжаем обычный запуск ниже.
                        if (RunCtrlLaunchAutomation())
                        {
                            Log.Debug("Startup", "Ctrl-запуск: ПК перезагружается, обычная инициализация не нужна");
                            return;
                        }
                    }
                    else
                    {
                        Log.Info("App", "Ctrl при запуске: Windows Defender уже отключён — продолжаю обычный запуск");
                    }
                }

                SetupSettingsPanel();
                SetupExtraTabs();
                LayoutForSize();
                SetupTweakTooltipsToggle();
                long panelsMs = watch.ElapsedMilliseconds;

                SetupSimpleTweaks();
                // Attach после создания динамических строк, иначе простые
                // твики остаются без MouseMove/MouseLeave и подсказок.
                TweakHoverInfo.Attach(this);
                foreach (Panel panel in new[] { panel1, panel_ui_1, panel2, panel_dop })
                {
                    PanelScroller.ResetContent(panel);
                }
                long simpleMs = watch.ElapsedMilliseconds;

                AppServices.Startup.MigrateState();

                #region temp
                var workspace = AppServices.Workspace;
                workspace.Prepare();
                tempfolder = workspace.Root;
                path_regpack7z = workspace.RegpackZip;
                path_regpack = workspace.Regpack;
                path_services = workspace.Services;
                path_uizip = workspace.UiZip;
                path_ui = workspace.Ui;
                path_scheme = workspace.Scheme;

                AppServices.ResourceExtractor.Extract(workspace);
                #endregion
                long workspaceMs = watch.ElapsedMilliseconds;

                pcInfo = new PcInfoView(panel_5, CopyPcReport);
                pcInfo.ShowLoading("Получаем информацию о ПК…");
                LoadSystemInfoAsync();
                long pcInfoMs = watch.ElapsedMilliseconds;

                await DetectAllTweaks();
                if (IsDisposed || Disposing) return;
                BeginInvoke(new Action(DetectHeavyTweaks));
                DetectGpuTweaks();
                _ = CheckForUpdatesAsync();
                long detectMs = watch.ElapsedMilliseconds;

                Log.Debug(
                    "Startup",
                    $"FinishStartup: {watch.ElapsedMilliseconds} мс "
                    + $"(fade={fadeMs}, panels={panelsMs - fadeMs}, simple={simpleMs - panelsMs}, "
                    + $"workspace={workspaceMs - simpleMs}, pcInfo={pcInfoMs - workspaceMs}, "
                    + $"detect+gpu={detectMs - pcInfoMs})");
            }
            catch (Exception exception)
            {
                Log.Error("Startup", "FinishStartup", exception);
                MessageBox.Show(
                    "Не удалось завершить запуск WOTBO:\n" + exception.Message,
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task FadeInAsync()
        {
            if (ScreenshotMode || !SystemInformation.UserInteractive)
            {
                Opacity = 1;
                return;
            }

            try
            {
                // Синхронно рисуем первый кадр, пока окно ещё прозрачно.
                // Длительность fade считаем по Stopwatch, а не по числу
                // шагов: Task.Delay на Windows округляется/сливается, и
                // цикл из 20 шагов растягивался почти на полсекунды.
                // 180 мс с шагом ~15 мс — плавно и предсказуемо.
                Refresh();
                Update();

                const int fadeMs = 180;
                var fade = Stopwatch.StartNew();
                while (true)
                {
                    if (IsDisposed) return;
                    double progress = Math.Min(1.0, fade.ElapsedMilliseconds / (double)fadeMs);
                    Opacity = Math.Max(0.04, progress);
                    if (progress >= 1.0)
                    {
                        break;
                    }

                    await Task.Delay(15);
                }

                Opacity = 1;
                Log.Info("UI", "плавно открылись");
            }
            catch (Exception exception)
            {
                Log.Warn("UI", "fade: " + exception.Message);
                Opacity = 1;
            }
        }

        private async void LoadSystemInfoAsync()
        {
            try
            {
                PcReport report = await AppServices.PcReport.BuildAsync();

                if (IsDisposed || Disposing)
                {
                    return;
                }

                try
                {
                    this.Invoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || Disposing) return;
                        pcInfo.Render(report);
                        Log.Info("System", report.ToText());
                    });
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
            }
            catch (Exception exception)
            {
                Log.Error("System", "не удалось получить информацию о ПК", exception);

                if (IsDisposed || Disposing)
                {
                    return;
                }

                try
                {
                    this.Invoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || Disposing) return;
                        pcInfo.ShowError("Не удалось получить информацию о ПК");
                    });
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }
            }
        }


        /// <summary>
        /// Все Detect-ы твиков. Выполняются после первого кадра, чтобы окно
        /// появлялось сразу; в логе видно, сколько занял каждый тяжёлый твик.
        /// Между крупными группами отдаём очередь сообщений, чтобы окно
        /// оставалось отзывчивым, пока проверяются медленные твики.
        /// </summary>
        private async Task DetectAllTweaks()
        {
            #region отключаем чеки
            var detectWatch = Stopwatch.StartNew();

            Binder("main.regpack").Detect();//regpack
            UpdateReservedStorageState();
            Binder("main.hibernate").Detect();
            Binder("ui.animations").Detect();//анимации
            #region mousefix
            void UpdateMouseFixCheckBox()
            {
                if (IsMouseFixKeyPresent())
                {
                    // Твик уже применён: повторно не предлагаем.
                    checkBox_mousefix.Enabled = false;
                    back_main_5.Visible = true;
                    Log.Info("Tweak:main.mousefix", "Чекбокс отключен: твик уже применён.");
                }
                else
                {
                    // Ускорение мыши не зависит от масштаба экрана.
                    checkBox_mousefix.Enabled = true;
                    Log.Info("Tweak:main.mousefix", "Чекбокс включен: твик не применён.");
                }
            }
            bool IsMouseFixKeyPresent()
            {
                bool applied = AppServices.TweakCatalog.Get("main.mousefix").Detect(AppServices.TweakContext) == TweakState.Applied;
                AppServices.Tweaks.Reconcile("main.mousefix", applied);
                return applied;
            }
            UpdateMouseFixCheckBox();
            #endregion
            Binder("main.mpo").Detect();
            Binder("main.usb").Detect();
            AppServices.LegacyCleanup.Cleanup();
            Binder("main.mitigations").Detect();
            // WMI PS_MMAgent и netsh bufferbloat — отдельным проходом после fade.
            #region pagefile
            TweakState pagefileState = AppServices.TweakCatalog.Get("main.pagefile").Detect(AppServices.TweakContext);
            AppServices.Tweaks.Reconcile("main.pagefile", pagefileState == TweakState.Applied);
            if (pagefileState == TweakState.Applied)
            {
                Log.Info("Tweak:main.pagefile", "[pagefile check] Параметры файла подкачки уже установлены.");
                checkBox_page.Enabled = false;
                back_main_11.Visible = true;
            }
            else
            {
                Log.Info("Tweak:main.pagefile", "[pagefile check] Параметры файла подкачки отличаются от заданных или не установлены.");
            }
            #endregion
            Binder("ui.buttons").Detect();
            Binder("ui.explorerdetails").Detect();
            Binder("ui.jpegquality").Detect(); //wallpapers
            Binder("ui.contextmenu").Detect(); //contex11
            try
            {
                Binder("ui.win11header").Detect();//shapka11
            }
            catch
            {

            } //shapka11
            Binder("pro.homegallery").Detect();
            Binder("pro.win32priority").Detect();
            bool defenderApplied = Binder("main.defender").Detect();
            Binder("ui.bluefolders").Detect();
            Binder("ui.wotbocontext").Detect();
            await Task.Yield();
            if (IsDisposed || Disposing) return;
            if (defenderApplied && DefenderSafeMode.IsArmed)
            {
                Log.Warn("Tweak:main.defender", "ожидает перезагрузки в безопасный режим");
                ShowNotification(
                    "Защитник",
                    "Отключение Windows Defender продолжится после перезагрузки.",
                    ToolTipIcon.Warning);
            }
            Binder("extra.onedrive").Detect();
            if (exepath == contexpath)
            {
                Log.Info("App", "запущены из конткестного");
                back_ui_8.Visible = false;
            }
            await Task.Yield();
            if (IsDisposed || Disposing) return;

            Binder("pro.unlocker").Detect();
            Binder("ui.ffmpeg").Detect();
            Binder("extra.iconcache").Detect();
            Binder("extra.mobiletraffic").Detect();
            Binder("extra.scoobe").Detect();
            Binder("extra.stickykeys").Detect();
            Binder("ui.mica").Detect();
            Binder("ui.cursors").Detect();
            Binder("ui.explorerrestart").Detect();
            Binder("extra.dwmpriority").Detect();
            Binder("pro.csrss").Detect();
            Binder("main.audio").Detect();
            Binder("main.dwminput").Detect();
            Binder("main.powerlatency").Detect();
            Binder("extra.edge").Detect();
            Binder("pro.windowsupdate").Detect();
            Binder("extra.movetemp").Detect();
            Binder("main.startupdelay").Detect();
            Binder("main.mmcss").Detect();
            Binder("main.kbqueue").Detect();
            Binder("ui.cleancontext").Detect();
            Binder("ui.shortcutsuffix").Detect();
            Binder("gpu.gamebar").Detect();
            Binder("gpu.flipmodel").Detect();
            Binder("gpu.nvecc").Detect();
            Binder("gpu.nvpowerhard").Detect();
            Binder("gpu.nvtelemetry").Detect();
            Binder("extra.driversearch").Detect();
            Binder("extra.backgroundapps").Detect();
            Binder("extra.searchweb").Detect();
            Binder("extra.maintenance").Detect();
            Binder("extra.sysrestore").Detect();
            Binder("extra.nagle").Detect();
            Binder("extra.appcompat").Detect();
            Binder("extra.kernellatency").Detect();
            Binder("main.ipilatency").Detect();
            Binder("extra.sleepstudy").Detect();
            Binder("main.searchindex").Detect();
            Binder("extra.telemetry").Detect();
            Binder("extra.widgets").Detect();
            await Task.Yield();
            if (IsDisposed || Disposing) return;

            foreach (string id in _simpleTweakIds)
            {
                Binder(id).Detect();
            }
            #endregion
            detectWatch.Stop();
            Log.Debug("UI", $"detect loop: {detectWatch.ElapsedMilliseconds} мс");
        }

        /// <summary>
        /// Тяжёлые детекты (WMI и netsh), которые не должны задерживать показ
        /// окна. Запускаются после fade, обновляют только свои чекбоксы.
        /// </summary>
        private void DetectHeavyTweaks()
        {
            Binder("main.powerscheme").DetectInBackground();
            Binder("main.vbs").DetectInBackground();
            Binder("main.mmagent").DetectInBackground();
            Binder("pro.bufferbloat").DetectInBackground();
            Binder("extra.compactos").DetectInBackground();
        }

        /// <summary>GPU-детекты и WMI-запрос имени GPU — тоже после первого кадра.</summary>
        private void DetectGpuTweaks()
        {
            #region получаем инфу о видеодырке
            gpu = AppServices.Gpu.GetName();
            if (AppServices.Gpu.IsNvidiaPresent())
            {
                nvidia = true;
                Log.Info("GPU", $"GPU IS NVIDIA? - {nvidia}, gpu is - {gpu}");

                TweakState hdcpState = AppServices.TweakCatalog.Get("gpu.hdcp").Detect(AppServices.TweakContext);
                AppServices.Tweaks.Reconcile("gpu.hdcp", hdcpState == TweakState.Applied);
                if (hdcpState == TweakState.Applied)
                {
                    Log.Info("Tweak:gpu.hdcp", $"hdcp disabled");
                    checkBox_hdcp.Checked = false;
                    checkBox_hdcp.Enabled = false;
                    back_gpu_2.Visible = true;
                } //hdcp check

                TweakState nvidiaState = AppServices.TweakCatalog.Get("gpu.nvidia").Detect(AppServices.TweakContext);
                AppServices.Tweaks.Reconcile("gpu.nvidia", nvidiaState == TweakState.Applied);
                if (nvidiaState == TweakState.Applied)
                {
                    Log.Info("Tweak:gpu.nvidia", $"DisplayPowerSaving disabled");
                    checkBox_dopNVIDIA_tweaks.Enabled = false;
                    back_gpu_3.Visible = true;
                }//tweaksnvidia

                // Поиск NvCameraEnable.exe по DriverStore и его запуск — тяжёлые:
                // раньше это выполнялось в UI-потоке через GetResult() и на
                // машинах с NVIDIA окно могло зависнуть навсегда.
                Task.Run(delegate
                {
                    TweakState anselState;
                    var anselWatch = Stopwatch.StartNew();

                    try
                    {
                        anselState = AppServices.TweakCatalog.Get("gpu.ansel").Detect(AppServices.TweakContext);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Tweak:gpu.ansel", "detect: " + ex.Message, ex);
                        return;
                    }

                    if (anselState == TweakState.Unavailable)
                    {
                        Log.Debug("Tweak:gpu.ansel", "NvCameraEnable.exe не найден за " + anselWatch.ElapsedMilliseconds + " мс");
                        return;
                    }

                    Log.Debug("Tweak:gpu.ansel", "detect " + anselWatch.ElapsedMilliseconds + " мс");
                    AppServices.Tweaks.Reconcile("gpu.ansel", anselState == TweakState.Applied);

                    if (!IsHandleCreated || IsDisposed) return;

                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (anselState == TweakState.Applied)
                            {
                                Log.Info("Tweak:gpu.ansel", "anselstate == \"0\"");
                                checkBox_ansel.Enabled = false;
                                back_gpu_4.Visible = true;
                            }
                            else
                            {
                                checkBox_ansel.Enabled = true;
                            }
                        }));
                    }
                    catch (Exception ex)
                    {
                        Log.Debug("Tweak:gpu.ansel", "не удалось обновить чекбокс: " + ex.Message);
                    }
                });
            }
            else
            {
                Log.Info("GPU", "не nvidia");
                nvidia = false;

                // Ничего не скрываем и не двигаем: на чужой карте строки
                // остаются на местах, просто выключены.
                label_inspector.Enabled = false;
                label_inspector.ForeColor = Color.FromArgb(120, 130, 140);
                label_inspector.Cursor = Cursors.Default;
                checkBox_ansel.Enabled = false;
                checkBox_dopNVIDIA_tweaks.Enabled = false;
                checkBox_hdcp.Enabled = false;
                checkBox_nvecc.Enabled = false;
                checkBox_nvhard.Enabled = false;
                checkBox_nvtelemetry.Enabled = false;
            }//не nvidia
            #endregion
        }

        /// <summary>
        /// DISM /Get-ReservedStorageState — самый долгий одиночный вызов на
        /// старте (~190 мс). Запускается в фоне, чекбокс обновится по ответу.
        /// </summary>
        private async void UpdateReservedStorageState()
        {
            checkBox_dism.Checked = false;
            checkBox_dism.Enabled = false;
            back_main_2.Visible = false;

            try
            {
                // Не запускаем PowerShell одновременно со стартом detect-цикла:
                // на слабых машинах он конкурирует с UI-потоком за процессор.
                await Task.Delay(200);
                string state = await AppServices.ReservedStorage.GetStateAsync();
                bool disabled = AppServices.ReservedStorage.IsDisabled(state);

                if (disabled)
                {
                    Log.Info("Tweak:main.reservedstorage", "ReservedStorage выключен в Windows — твик считается применённым");
                    AppServices.Tweaks.Reconcile("main.reservedstorage", true);

                    checkBox_dism.Checked = false;
                    checkBox_dism.Enabled = false;
                    back_main_2.Visible = true;
                }
                else
                {
                    Log.Info("Tweak:main.reservedstorage", "ReservedStorage включён — твик доступен");
                    AppServices.Tweaks.Reconcile("main.reservedstorage", false);

                    checkBox_dism.Checked = false;
                    checkBox_dism.Enabled = true;
                    back_main_2.Visible = false;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Tweak:main.reservedstorage", "не удалось получить состояние: " + ex.Message);
                checkBox_dism.Enabled = true;
            }
        }

        /// <summary>
        /// Проверка обновления и доступности сети. Раньше ждалась до показа
        /// окна (~700 мс), теперь выполняется после первого кадра.
        /// </summary>
        private async Task CheckForUpdatesAsync()
        {
            if (ScreenshotMode)
            {
                return;
            }

            // Уступаем кадру: DNS-проверка внутри Internet.OK() синхронная
            // и иначе задержит первый показ окна.
            await Task.Yield();

            bool online = await Task.Run(() => Internet.OK());

            if (!online)
            {
                // Проверка DNS/TCP может ошибиться: интернет работает, а
                // отдельный хост не ответил. Не отключаем функции и всё равно
                // пробуем проверить обновление по его источникам.
                Log.Warn("Network", "проверка интернета не прошла, функции не отключаем");
                ShowNotification(
                    "Интернет",
                    "Не удалось проверить доступ в интернет. Функции с загрузкой могут не работать.",
                    ToolTipIcon.Warning);
            }

            try
            {
                UpdateInfo update = await AppServices.UpdateCoordinator.CheckAsync(curver);
                Log.Info("Update", $"локальная {curver}, у GitHub {update.RemoteVersion}: {update.Status}");

                switch (update.Status)
                {
                    case UpdateStatus.Actual:
                        Log.Info("Update", "версия актуальная");
                        label_ver.Text = $"{version}";
                        break;

                    case UpdateStatus.Newer:
                        string changes = Shorten(update.ChangeLog, 1200);

                        // Версия пришла с зеркала — значит raw.githubusercontent.com
                        // недоступен, и скачать exe автоматически не выйдет.
                        if (update.FromMirror)
                        {
                            MessageBox.Show(
                                $"Текущая версия - {curver}\nДоступна новая - {update.RemoteVersion}\n\n"
                                + "Автоматическое обновление недоступно: основной источник заблокирован.\n"
                                + "Скачайте новую версию вручную: " + UpdateCoordinator.ManualDownloadUrl
                                + (changes.Length > 0 ? "\n\nСписок изменений:\n" + changes : string.Empty),
                                "Обновление WOTBO",
                                MessageBoxButtons.OK);
                            break;
                        }

                        DialogResult install = MessageBox.Show(
                            $"Текущая версия - {curver}\nДоступна новая - {update.RemoteVersion}\nУстановить обновление?"
                            + (changes.Length > 0 ? "\n\nСписок изменений:\n" + changes : string.Empty),
                            "Обновление WOTBO",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question);
                        if (install != DialogResult.Yes)
                        {
                            break;
                        }

                        try
                        {
                            await AppServices.UpdateCoordinator.InstallAsync(update, exename, exepath, contexpath);
                        }
                        catch (Exception ex)
                        {
                            Log.Error("Update", "не удалось установить обновление", ex);
                            MessageBox.Show(
                                "Не удалось скачать обновление.\nПроверьте подключение к интернету и попробуйте позже.\n\n"
                                + "Скачать вручную: " + UpdateCoordinator.ManualDownloadUrl
                                + "\n\n" + ex.Message,
                                "Обновление WOTBO",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        }
                        break;

                    case UpdateStatus.Dev:
                        Log.Info("Update", "версия dev");
                        label_ver.Text = $"{version} dev";
                        break;

                    case UpdateStatus.NoInternet:
                        Log.Warn("Update", "инета нету при проверке обновления");
                        break;

                    case UpdateStatus.Error:
                        Log.Warn("Update", "ошибка проверки обновления: " + update.Error);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Update", "проверка обновления не удалась", ex);
            }
        }
        /// <summary>Список изменений показывается целиком, без обрезки.</summary>
        private static string Shorten(string text, int limit)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.Trim();
        }
        #endregion
    }
}
