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
            // Описание твика при наведении — обычная настройка, не твик:
            // без «Применить» и без стрелки отката.
            checkBox_tooltips = new WotboCheckBox
            {
                Name = "checkBox_tooltips",
                Text = "Показывать описание твика при наведении",
                AutoSize = true,
                ForeColor = LogTheme.TextColor,
                BackColor = Color.Transparent,
                Location = new Point(Dpi.Px(20), Dpi.Px(50)),
                Font = panel_ui_1.Font,
                TabIndex = 100,
                UseVisualStyleBackColor = true,
            };
            bool descriptions = AppSettings.TooltipsEnabled;
            checkBox_tooltips.Checked = descriptions;
            toolTip1.Active = descriptions;
            checkBox_tooltips.CheckedChanged += delegate
            {
                bool on = checkBox_tooltips.Checked;
                AppSettings.TooltipsEnabled = on;
                toolTip1.Active = on;
                if (!on)
                {
                    toolTip1.HideAll();
                }

                Log.Info(
                    "UI",
                    on
                        ? "описание твиков при наведении включено"
                        : "описание твиков при наведении выключено");
            };
            panel_settings.Controls.Add(checkBox_tooltips);

            // Подробности о применённых твиках — тоже просто галочка.
            checkBox_tweak_tooltips = new WotboCheckBox
            {
                Name = "checkBox_tweak_tooltips",
                Text = "Показывать подсказки о применённых твиках",
                AutoSize = true,
                ForeColor = LogTheme.TextColor,
                BackColor = Color.Transparent,
                Location = new Point(Dpi.Px(20), Dpi.Px(70)),
                Font = panel_ui_1.Font,
                TabIndex = 101,
                UseVisualStyleBackColor = true,
            };
            bool appliedInfo = AppSettings.TweakTooltipsEnabled;
            checkBox_tweak_tooltips.Checked = appliedInfo;
            TweakHoverInfo.SetEnabled(appliedInfo);
            checkBox_tweak_tooltips.CheckedChanged += delegate
            {
                bool on = checkBox_tweak_tooltips.Checked;
                AppSettings.TweakTooltipsEnabled = on;
                TweakHoverInfo.SetEnabled(on);
                Log.Info(
                    "UI",
                    on
                        ? "подсказки о применённых твиках включены"
                        : "подсказки о применённых твиках выключены");
            };
            panel_settings.Controls.Add(checkBox_tweak_tooltips);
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

            #region проверка eula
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
                    WotboMessageBox.Show("Рекомендуется использовать Windows 10 20H2 и выше! \nЭффективность настройки не гарантирована",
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
                WotboMessageBox.Show("Не удалось получить информацию о версии Windows.", "Windows optimization tool by oixro (WOTBO)",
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
            if (IsShuttingDown)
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
                if (IsShuttingDown) return;
                long fadeMs = watch.ElapsedMilliseconds;
                _ = ShowPendingUpdateErrorsAsync();

                await Task.Yield();
                if (IsShuttingDown) return;
                SetupSettingsPanel();
                await Task.Yield();
                if (IsShuttingDown) return;
                SetupExtraTabs();
                LayoutForSize();
                SetupTweakTooltipsToggle();
                long panelsMs = watch.ElapsedMilliseconds;

                await Task.Yield();
                if (IsShuttingDown) return;
                await SetupSimpleTweaksAsync();
                if (IsShuttingDown) return;
                // Attach после создания динамических строк, иначе простые
                // твики остаются без MouseMove/MouseLeave и подсказок.
                TweakHoverInfo.Attach(this);
                await Task.Yield();
                if (IsShuttingDown) return;
                toolTip1.Attach(this);
                toolTip1.Suppress = TweakHoverInfo.ShouldSuppressDescription;
                foreach (Panel panel in new[] { panel1, panel_ui_1, panel2, panel_dop })
                {
                    PanelScroller.ResetContent(panel);
                    await Task.Yield();
                    if (IsShuttingDown) return;
                }
                long simpleMs = watch.ElapsedMilliseconds;

                #region temp
                var workspace = AppServices.Workspace;
                await Task.Run(delegate
                {
                    workspace.Prepare();
                    AppServices.ResourceExtractor.Extract(workspace);
                });
                if (IsShuttingDown) return;
                tempfolder = workspace.Root;
                path_regpack7z = workspace.RegpackZip;
                path_regpack = workspace.Regpack;
                path_services = workspace.Services;
                path_uizip = workspace.UiZip;
                path_ui = workspace.Ui;
                path_scheme = workspace.Scheme;
                #endregion
                long workspaceMs = watch.ElapsedMilliseconds;

                pcInfo = new PcInfoView(panel_5, CopyPcReport);
                pcInfo.ShowLoading("Получаем информацию о ПК…");
                LoadSystemInfoAsync();
                long pcInfoMs = watch.ElapsedMilliseconds;

                // Единый гейт стартового Detect: «Применить» и стрелки
                // отката недоступны, пока все проверки не завершатся.
                BeginDetectPhase();
                TrackDetect("detect-all", DetectAllTweaks());
                TrackDetect("gpu", DetectGpuTweaksAsync());
                TrackDetect("main.reservedstorage", UpdateReservedStorageStateAsync());
                TrackDetect("main.powerscheme", Binder("main.powerscheme").DetectInBackground());
                TrackDetect("main.vbs", Binder("main.vbs").DetectInBackground());
                TrackDetect("main.mmagent", Binder("main.mmagent").DetectInBackground());
                TrackDetect("pro.bufferbloat", Binder("pro.bufferbloat").DetectInBackground());
                TrackDetect("extra.compactos", Binder("extra.compactos").DetectInBackground());
                RestoreLastTab();
                _ = CheckForUpdatesAsync();
                long detectMs = watch.ElapsedMilliseconds;

                Log.Debug(
                    "Startup",
                    $"FinishStartup: {watch.ElapsedMilliseconds} мс "
                    + $"(fade={fadeMs}, panels={panelsMs - fadeMs}, simple={simpleMs - panelsMs}, "
                    + $"workspace={workspaceMs - simpleMs}, pcInfo={pcInfoMs - workspaceMs}, "
                    + $"detect launch={detectMs - pcInfoMs})");
            }
            catch (Exception exception)
            {
                Log.Error("Startup", "FinishStartup", exception);
                if (IsShuttingDown) return;
                WotboMessageBox.Show(
                    "Не удалось завершить запуск WOTBO:\n" + exception.Message,
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Показать ошибку прошлой установки обновления (error.txt из
        /// %TEMP%\wotbo-update-*), один раз: файл удаляется после прочтения.
        /// </summary>
        private async Task ShowPendingUpdateErrorsAsync()
        {
            List<string> errors = await Task.Run(delegate { return CollectPendingUpdateErrors(); });
            if (errors.Count == 0 || IsShuttingDown)
            {
                return;
            }

            string text = string.Join("\n\n", errors.ToArray());
            if (IsShuttingDown)
            {
                return;
            }

            WotboMessageBox.Show(
                this,
                "Не удалось установить обновление WOTBO.\n\n" + text,
                "Обновление WOTBO",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        private static List<string> CollectPendingUpdateErrors()
        {
            var errors = new List<string>();
            try
            {
                string temp = Path.GetTempPath();
                foreach (string directory in Directory.GetDirectories(temp, "wotbo-update-*"))
                {
                    string errorFile = Path.Combine(directory, "error.txt");
                    if (!File.Exists(errorFile))
                    {
                        continue;
                    }

                    string text = string.Empty;
                    try
                    {
                        text = File.ReadAllText(errorFile, Encoding.UTF8).Trim();
                    }
                    catch
                    {
                    }

                    try
                    {
                        if (Directory.Exists(directory))
                        {
                            Directory.Delete(directory, true);
                        }
                    }
                    catch
                    {
                        try
                        {
                            File.Delete(errorFile);
                        }
                        catch
                        {
                        }

                        try
                        {
                            if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0)
                            {
                                Directory.Delete(directory, false);
                            }
                        }
                        catch
                        {
                        }
                    }

                    errors.Add(string.IsNullOrEmpty(text)
                        ? "Обновление не установлено (подробности не сохранены)."
                        : text);
                }
            }
            catch
            {
            }

            return errors;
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
                    if (IsShuttingDown) return;
                    double progress = Math.Min(1.0, fade.ElapsedMilliseconds / (double)fadeMs);
                    Opacity = Math.Max(0.04, progress);
                    if (progress >= 1.0)
                    {
                        break;
                    }

                    await Task.Delay(15);
                }

                if (IsShuttingDown) return;
                Opacity = 1;
                Log.Info("UI", "плавно открылись");
            }
            catch (Exception exception)
            {
                Log.Warn("UI", "fade: " + exception.Message);
                if (!IsShuttingDown)
                {
                    Opacity = 1;
                }
            }
        }

        private async void LoadSystemInfoAsync()
        {
            try
            {
                PcReport report = await AppServices.PcReport.BuildAsync();

                if (IsShuttingDown)
                {
                    return;
                }

                try
                {
                    this.Invoke((MethodInvoker)delegate
                    {
                        if (IsShuttingDown) return;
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

                if (IsShuttingDown)
                {
                    return;
                }

                try
                {
                    this.Invoke((MethodInvoker)delegate
                    {
                        if (IsShuttingDown) return;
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
        /// Все Detect-ы твиков. Выполняются после первого кадра в фоне, чтобы
        /// окно появлялось сразу и оставалось отзывчивым; в логе видно,
        /// сколько занял detect-цикл.
        /// </summary>
        private Task DetectAllTweaks()
        {
            if (IsShuttingDown)
            {
                return Task.CompletedTask;
            }

            var detectWatch = Stopwatch.StartNew();

            // Все Detect-ы идут в фоновом потоке: UI-поток остаётся свободным,
            // поэтому окно можно плавно закрыть в любой момент запуска.
            return Task.Run(delegate
            {
                DetectAllTweaksCore();
                detectWatch.Stop();
                Log.Debug("UI", $"detect loop: {detectWatch.ElapsedMilliseconds} мс");
            });
        }

        /// <summary>
        /// Безопасный Detect для ручных проверок вне TweakUiBinder: ошибка
        /// пишется в лог и в общий список неудачных проверок, остальные
        /// Detect-ы продолжают работать.
        /// </summary>
        private TweakState? DetectTweakSafe(string id)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                TweakState state = AppServices.TweakCatalog.Get(id).Detect(AppServices.TweakContext);
                watch.Stop();
                Log.Debug("Tweak:" + id, "detect=" + state + " за " + watch.ElapsedMilliseconds + " мс");
                return state;
            }
            catch (Exception exception)
            {
                watch.Stop();
                Log.Error("Tweak:" + id, "detect: " + exception.Message, exception);
                RecordDetectFailure(id, exception.Message);
                return null;
            }
        }

        private void DetectAllTweaksCore()
        {
            #region отключаем чеки
            Binder("main.regpack").Detect();//regpack
            if (IsShuttingDown) return;
            Binder("main.hibernate").Detect();
            if (IsShuttingDown) return;
            #region mousefix
            TweakState? mousefixResult = DetectTweakSafe("main.mousefix");
            if (IsShuttingDown) return;
            if (!mousefixResult.HasValue)
            {
                PostUi(delegate
                {
                    if (IsShuttingDown) return;
                    checkBox_mousefix.Enabled = false;
                    back_main_5.Visible = false;
                });
            }
            else
            {
                bool mousefixApplied = mousefixResult.Value == TweakState.Applied;
                AppServices.Tweaks.Reconcile("main.mousefix", mousefixApplied);
                PostUi(delegate
                {
                    if (IsShuttingDown) return;
                    if (mousefixApplied)
                    {
                        // Твик уже применён: повторно не предлагаем.
                        checkBox_mousefix.Enabled = false;
                        back_main_5.Visible = !AppServices.Tweaks.IsExternalMatch("main.mousefix");
                        Log.Info("Tweak:main.mousefix", "Чекбокс отключен: твик уже применён.");
                    }
                    else
                    {
                        // Ускорение мыши не зависит от масштаба экрана.
                        checkBox_mousefix.Enabled = true;
                        back_main_5.Visible = false;
                        Log.Info("Tweak:main.mousefix", "Чекбокс включен: твик не применён.");
                    }
                });
            }
            #endregion
            Binder("main.mpo").Detect();
            if (IsShuttingDown) return;
            Binder("main.usb").Detect();
            if (IsShuttingDown) return;
            try
            {
                AppServices.LegacyCleanup.Cleanup();
            }
            catch (Exception exception)
            {
                Log.Error("Cleanup", "legacy cleanup: " + exception.Message, exception);
                RecordDetectFailure("legacy-cleanup", exception.Message);
            }
            Binder("main.mitigations").Detect();
            if (IsShuttingDown) return;
            // WMI PS_MMAgent и netsh bufferbloat — отдельным проходом после fade.
            #region pagefile
            TweakState? pagefileResult = DetectTweakSafe("main.pagefile");
            if (IsShuttingDown) return;
            if (!pagefileResult.HasValue)
            {
                PostUi(delegate
                {
                    if (IsShuttingDown) return;
                    checkBox_page.Enabled = false;
                    back_main_11.Visible = false;
                });
            }
            else
            {
                TweakState pagefileState = pagefileResult.Value;
                AppServices.Tweaks.Reconcile("main.pagefile", pagefileState == TweakState.Applied);
                if (pagefileState == TweakState.Applied)
                {
                    Log.Info("Tweak:main.pagefile", "[pagefile check] Параметры файла подкачки уже установлены.");
                    PostUi(delegate
                    {
                        if (IsShuttingDown) return;
                        checkBox_page.Enabled = false;
                        back_main_11.Visible = !AppServices.Tweaks.IsExternalMatch("main.pagefile");
                    });
                }
                else
                {
                    Log.Info("Tweak:main.pagefile", "[pagefile check] Параметры файла подкачки отличаются от заданных или не установлены.");
                }
            }
            #endregion
            Binder("ui.buttons").Detect();
            if (IsShuttingDown) return;
            Binder("ui.explorerdetails").Detect();
            if (IsShuttingDown) return;
            Binder("ui.jpegquality").Detect(); //wallpapers
            if (IsShuttingDown) return;
            Binder("ui.contextmenu").Detect(); //contex11
            if (IsShuttingDown) return;
            try
            {
                Binder("ui.win11header").Detect();//shapka11
                if (IsShuttingDown) return;
            }
            catch
            {

            } //shapka11
            Binder("pro.homegallery").Detect();
            if (IsShuttingDown) return;
            Binder("pro.win32priority").Detect();
            if (IsShuttingDown) return;
            bool defenderApplied = Binder("main.defender").Detect();
            if (IsShuttingDown) return;
            Binder("ui.bluefolders").Detect();
            if (IsShuttingDown) return;
            Binder("ui.wotbocontext").Detect();
            if (IsShuttingDown) return;
            if (defenderApplied && DefenderSafeMode.IsArmed)
            {
                Log.Warn("Tweak:main.defender", "ожидает перезагрузки в безопасный режим");
                PostUi(delegate
                {
                    if (IsShuttingDown) return;
                    ShowNotification(
                        "Защитник",
                        "Отключение Windows Defender продолжится после перезагрузки.",
                        ToolTipIcon.Warning);
                });
            }
            Binder("extra.onedrive").Detect();
            if (IsShuttingDown) return;
            if (exepath == contexpath)
            {
                Log.Info("App", "запущены из конткестного");
                PostUi(delegate
                {
                    if (IsShuttingDown) return;
                    back_ui_8.Visible = false;
                });
            }
            if (IsShuttingDown) return;

            Binder("pro.unlocker").Detect();
            if (IsShuttingDown) return;
            Binder("ui.ffmpeg").Detect();
            if (IsShuttingDown) return;
            Binder("extra.iconcache").Detect();
            if (IsShuttingDown) return;
            Binder("extra.mobiletraffic").Detect();
            if (IsShuttingDown) return;
            Binder("extra.scoobe").Detect();
            if (IsShuttingDown) return;
            Binder("extra.stickykeys").Detect();
            if (IsShuttingDown) return;
            Binder("ui.mica").Detect();
            if (IsShuttingDown) return;
            Binder("ui.cursors").Detect();
            if (IsShuttingDown) return;
            Binder("ui.explorerrestart").Detect();
            if (IsShuttingDown) return;
            Binder("extra.dwmpriority").Detect();
            if (IsShuttingDown) return;
            Binder("pro.csrss").Detect();
            if (IsShuttingDown) return;
            Binder("main.audio").Detect();
            if (IsShuttingDown) return;
            Binder("main.dwminput").Detect();
            if (IsShuttingDown) return;
            Binder("main.powerlatency").Detect();
            if (IsShuttingDown) return;
            Binder("extra.edge").Detect();
            if (IsShuttingDown) return;
            Binder("pro.windowsupdate").Detect();
            if (IsShuttingDown) return;
            Binder("extra.movetemp").Detect();
            if (IsShuttingDown) return;
            Binder("main.startupdelay").Detect();
            if (IsShuttingDown) return;
            Binder("main.mmcss").Detect();
            if (IsShuttingDown) return;
            Binder("main.kbqueue").Detect();
            if (IsShuttingDown) return;
            Binder("ui.cleancontext").Detect();
            if (IsShuttingDown) return;
            Binder("ui.shortcutsuffix").Detect();
            if (IsShuttingDown) return;
            Binder("gpu.gamebar").Detect();
            if (IsShuttingDown) return;
            Binder("gpu.flipmodel").Detect();
            if (IsShuttingDown) return;
            Binder("gpu.nvecc").Detect();
            if (IsShuttingDown) return;
            Binder("gpu.nvpowerhard").Detect();
            if (IsShuttingDown) return;
            Binder("gpu.nvtelemetry").Detect();
            if (IsShuttingDown) return;
            Binder("extra.driversearch").Detect();
            if (IsShuttingDown) return;
            Binder("extra.backgroundapps").Detect();
            if (IsShuttingDown) return;
            Binder("extra.searchweb").Detect();
            if (IsShuttingDown) return;
            Binder("extra.maintenance").Detect();
            if (IsShuttingDown) return;
            Binder("extra.sysrestore").Detect();
            if (IsShuttingDown) return;
            Binder("extra.nagle").Detect();
            if (IsShuttingDown) return;
            Binder("extra.appcompat").Detect();
            if (IsShuttingDown) return;
            Binder("extra.kernellatency").Detect();
            if (IsShuttingDown) return;
            Binder("main.ipilatency").Detect();
            if (IsShuttingDown) return;
            Binder("extra.sleepstudy").Detect();
            if (IsShuttingDown) return;
            Binder("main.searchindex").Detect();
            if (IsShuttingDown) return;
            Binder("extra.telemetry").Detect();
            if (IsShuttingDown) return;
            Binder("extra.widgets").Detect();
            if (IsShuttingDown) return;

            foreach (string id in _simpleTweakIds)
            {
                Binder(id).Detect();
                if (IsShuttingDown) return;
            }
            #endregion
        }

        /// <summary>GPU-детекты и WMI-запрос имени GPU — тоже после первого кадра.</summary>
        private async Task DetectGpuTweaksAsync()
        {
            #region получаем инфу о видеодырке
            string gpuName = null;
            bool nvidiaPresent = false;
            await Task.Run(delegate
            {
                gpuName = AppServices.Gpu.GetName();
                nvidiaPresent = AppServices.Gpu.IsNvidiaPresent();
            });
            if (IsShuttingDown) return;
            gpu = gpuName;
            if (nvidiaPresent)
            {
                nvidia = true;
                Log.Info("GPU", $"GPU IS NVIDIA? - {nvidia}, gpu is - {gpu}");

                TweakState? hdcpResult = await Task.Run(delegate
                {
                    return DetectTweakSafe("gpu.hdcp");
                });
                if (IsShuttingDown) return;
                if (hdcpResult.HasValue)
                {
                    TweakState hdcpState = hdcpResult.Value;
                    AppServices.Tweaks.Reconcile("gpu.hdcp", hdcpState == TweakState.Applied);
                    if (hdcpState == TweakState.Applied)
                    {
                        Log.Info("Tweak:gpu.hdcp", $"hdcp disabled");
                        checkBox_hdcp.Checked = false;
                        checkBox_hdcp.Enabled = false;
                        back_gpu_2.Visible = !AppServices.Tweaks.IsExternalMatch("gpu.hdcp");
                    } //hdcp check
                    else
                    {
                        back_gpu_2.Visible = false;
                    }
                }
                else
                {
                    checkBox_hdcp.Enabled = false;
                    back_gpu_2.Visible = false;
                }

                TweakState? nvidiaResult = await Task.Run(delegate
                {
                    return DetectTweakSafe("gpu.nvidia");
                });
                if (IsShuttingDown) return;
                if (nvidiaResult.HasValue)
                {
                    TweakState nvidiaState = nvidiaResult.Value;
                    AppServices.Tweaks.Reconcile("gpu.nvidia", nvidiaState == TweakState.Applied);
                    if (nvidiaState == TweakState.Applied)
                    {
                        Log.Info("Tweak:gpu.nvidia", $"DisplayPowerSaving disabled");
                        checkBox_dopNVIDIA_tweaks.Enabled = false;
                        back_gpu_3.Visible = !AppServices.Tweaks.IsExternalMatch("gpu.nvidia");
                    }//tweaksnvidia
                    else
                    {
                        back_gpu_3.Visible = false;
                    }
                }
                else
                {
                    checkBox_dopNVIDIA_tweaks.Enabled = false;
                    back_gpu_3.Visible = false;
                }

                // Поиск NvCameraEnable.exe по DriverStore и его запуск — тяжёлые:
                // раньше это выполнялось в UI-потоке через GetResult() и на
                // машинах с NVIDIA окно могло зависнуть навсегда.
                Task anselTask = Task.Run(delegate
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
                        RecordDetectFailure("gpu.ansel", ex.Message);
                        PostUi(delegate
                        {
                            if (IsShuttingDown) return;
                            checkBox_ansel.Enabled = false;
                            back_gpu_4.Visible = false;
                        });
                        return;
                    }

                    if (anselState == TweakState.Unavailable)
                    {
                        Log.Debug("Tweak:gpu.ansel", "NvCameraEnable.exe не найден за " + anselWatch.ElapsedMilliseconds + " мс");
                        PostUi(delegate
                        {
                            if (IsShuttingDown) return;
                            back_gpu_4.Visible = false;
                        });
                        return;
                    }

                    Log.Debug("Tweak:gpu.ansel", "detect " + anselWatch.ElapsedMilliseconds + " мс");
                    try
                    {
                        AppServices.Tweaks.Reconcile("gpu.ansel", anselState == TweakState.Applied);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Tweak:gpu.ansel", "reconcile: " + ex.Message, ex);
                    }

                    PostUi(delegate
                    {
                        if (IsShuttingDown) return;
                        if (anselState == TweakState.Applied)
                        {
                            Log.Info("Tweak:gpu.ansel", "anselstate == \"0\"");
                            checkBox_ansel.Enabled = false;
                            back_gpu_4.Visible = !AppServices.Tweaks.IsExternalMatch("gpu.ansel");
                        }
                        else
                        {
                            checkBox_ansel.Enabled = true;
                            back_gpu_4.Visible = false;
                        }
                    });
                });
                TrackDetect("gpu.ansel", anselTask);
            }
            else
            {
                Log.Info("GPU", "не nvidia");
                nvidia = false;

                // Ничего не скрываем и не двигаем: на чужой карте строки
                // остаются на местах, просто выключены.
                label_inspector.Enabled = false;
                label_inspector.ForeColor = LogTheme.MutedColor;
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
        private async Task UpdateReservedStorageStateAsync()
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
                if (IsShuttingDown) return;
                bool disabled = AppServices.ReservedStorage.IsDisabled(state);

                if (disabled)
                {
                    Log.Info("Tweak:main.reservedstorage", "ReservedStorage выключен в Windows — твик считается применённым");
                    AppServices.Tweaks.Reconcile("main.reservedstorage", true);

                    checkBox_dism.Checked = false;
                    checkBox_dism.Enabled = false;
                    back_main_2.Visible = !AppServices.Tweaks.IsExternalMatch("main.reservedstorage");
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
                Log.Error("Tweak:main.reservedstorage", "не удалось получить состояние: " + ex.Message, ex);
                RecordDetectFailure("main.reservedstorage", ex.Message);
                if (!IsShuttingDown)
                {
                    checkBox_dism.Enabled = true;
                    back_main_2.Visible = false;
                }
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
                        if (AppSettings.BetaChannel)
                        {
                            Log.Info("Update", "доступна публичная версия, но включён beta-канал");
                            label_ver.Text = $"{version}";
                            break;
                        }

                        string changes = Shorten(update.ChangeLog, 1200);

                        // Версия пришла с зеркала — значит raw.githubusercontent.com
                        // недоступен, и скачать exe автоматически не выйдет.
                        if (update.FromMirror)
                        {
                            WotboMessageBox.Show(
                                $"Текущая версия - {curver}\nДоступна новая - {update.RemoteVersion}\n\n"
                                + "Автоматическое обновление недоступно: основной источник заблокирован.\n"
                                + "Скачайте новую версию вручную: " + UpdateCoordinator.ManualDownloadUrl
                                + (changes.Length > 0 ? "\n\nСписок изменений:\n" + changes : string.Empty),
                                "Обновление WOTBO",
                                MessageBoxButtons.OK);
                            break;
                        }

                        DialogResult install = WotboMessageBox.Show(
                            $"Текущая версия - {curver}\nДоступна новая - {update.RemoteVersion}\nУстановить обновление?"
                            + (changes.Length > 0 ? "\n\nСписок изменений:\n" + changes : string.Empty),
                            "Обновление WOTBO",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question);
                        if (install != DialogResult.Yes)
                        {
                            break;
                        }

                        if (IsMutationInProgress)
                        {
                            Log.Warn("Update", "установка отложена: идёт применение или откат твика");
                            WotboMessageBox.Show(
                                "Дождитесь завершения применения или отката твика и повторите обновление.",
                                "Обновление WOTBO",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                            break;
                        }

                        bool installScheduled = false;
                        Enabled = false;
                        try
                        {
                            await AppServices.UpdateCoordinator.InstallAsync(update, exename, exepath, contexpath);
                            installScheduled = true;
                        }
                        catch (Exception ex)
                        {
                            Enabled = true;
                            Log.Error("Update", "не удалось установить обновление", ex);
                            WotboMessageBox.Show(
                                this,
                                "Не удалось скачать обновление.\nПроверьте подключение к интернету и попробуйте позже.\n\n"
                                + "Скачать вручную: " + UpdateCoordinator.ManualDownloadUrl
                                + "\n\n" + ex.Message,
                                "Обновление WOTBO",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        }

                        if (installScheduled)
                        {
                            Log.Info("Update", "установка запущена, закрываем WOTBO для замены exe");
                            Close();
                        }

                        break;

                    case UpdateStatus.Dev:
                        Log.Info("Update", "версия beta");
                        label_ver.Text = $"{version} beta";
                        if (!AppSettings.BetaChannel)
                        {
                            AppSettings.BetaChannel = true;
                            UpdateBetaChannelUi();
                        }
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

            // На beta-канале дополнительно сверяем сборку с последней
            // успешной сборкой master и показываем изменения релиза.
            if (AppSettings.BetaChannel)
            {
                await CheckBetaUpdatesAsync();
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
