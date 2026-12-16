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
        #region TweakUiBinder
        private TweakUiBinder Bind(
            string id,
            CheckBox checkBox,
            PictureBox rollback,
            string detectMessage = null,
            Action onDetected = null,
            Action beforeApply = null,
            Action inApply = null,
            Action afterApply = null,
            Action inRollback = null,
            Action afterRollback = null,
            Func<bool> confirmApply = null,
            Func<bool> confirmRollback = null,
            Func<Action, bool> wrap = null,
            bool disableOnApply = true,
            bool showRollbackOnApply = true,
            bool showRollbackOnDetect = true,
            bool uncheckOnDetect = false)
        {
            var binder = new TweakUiBinder(
                id,
                checkBox,
                rollback,
                detectMessage,
                onDetected,
                beforeApply,
                inApply,
                afterApply,
                inRollback,
                afterRollback,
                confirmApply,
                confirmRollback,
                wrap,
                disableOnApply,
                showRollbackOnApply,
                showRollbackOnDetect,
                uncheckOnDetect,
                onDetectError: message =>
                {
                    RecordDetectFailure(id, message);
                    if (checkBox != null && !checkBox.IsDisposed)
                    {
                        string description = toolTip1.GetToolTip(checkBox) ?? string.Empty;
                        string suffix = "Ошибка проверки: " + message;
                        if (description.IndexOf(suffix, StringComparison.Ordinal) < 0)
                        {
                            toolTip1.SetToolTip(
                                checkBox,
                                string.IsNullOrEmpty(description) ? suffix : description + "\n\n" + suffix);
                        }
                    }
                },
                onOperationStarted: BeginMutation,
                onOperationEnded: EndMutation);

            tweakBinders[id] = binder;
            TweakHoverInfo.Register(checkBox.Name, id);
            if (rollback != null)
            {
                rollback.Visible = false;
                rollback.Cursor = SystemCursors.Hand;
                TweakHoverInfo.Register(rollback.Name, id);
                rollback.Click += (sender, args) => binder.Rollback();
            }

            return binder;
        }

        private TweakUiBinder Binder(string id)
        {
            return tweakBinders[id];
        }

        private static bool DefenderProgress(Action action)
        {
            using (var form = new DefenderProgressForm("Отключение Windows Defender"))
            {
                form.Run(action);
                form.ShowDialog();
                if (form.Error != null)
                {
                    Log.Error("Defender", "операция Defender завершилась ошибкой", form.Error);
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(form.Error).Throw();
                }
            }

            return true;
        }

        private static bool BusyWrap(string caption, string message, Action action)
        {
            using (var form = new BusyForm(caption, message))
            {
                form.Run(action);
                if (form.Error != null)
                {
                    Log.Error("UI", "операция «" + caption + "» завершилась ошибкой", form.Error);
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(form.Error).Throw();
                }
            }

            return true;
        }

        /// <summary>
        /// KernelLatency меняет DPC/прерывания. На части драйверов это даёт
        /// обрывы сети, фризы и статтеры — предупреждаем до применения.
        /// </summary>
        private static bool ConfirmKernelLatencyApply()
        {
            DialogResult answer = MessageBox.Show(
                "Твик экспериментальный и меняет обработку DPC и прерываний в ядре.\n\n"
                + "У части пользователей после него пропадал интернет (Ethernet/Wi-Fi) "
                + "до перезагрузки, появлялись статтеры и фризы в играх.\n\n"
                + "Применять только если понимаете риск. Если что-то сломается — "
                + "верните твик стрелкой отката и перезагрузите ПК.\n\n"
                + "Продолжить?",
                "WOTBO — предупреждение",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            return answer == DialogResult.Yes;
        }

        private bool ConfirmDefenderApply()
        {
            DefenderProtectionState protection = DefenderStatus.GetProtection();
            bool isWindows11 = AppServices.WindowsVersion.Detect().IsWindows11;

            // На Windows 11 отключаем через безопасный режим, поэтому
            // Tamper Protection и Real-time protection не нужно выключать
            // вручную. На Windows 10 они всё ещё мешают обычному применению.
            if (!isWindows11 && protection.Available
                && (protection.TamperProtection || protection.RealTimeProtection))
            {
                string what = protection.TamperProtection
                    ? "защита от подделки (Tamper Protection)"
                    : "защита в реальном времени (Real-time protection)";

                MessageBox.Show(
                    "Перед отключением Windows Defender нужно вручную выключить:\n" +
                    "• защиту от подделки (Tamper Protection);\n" +
                    "• защиту в реальном времени (Real-time protection).\n\n" +
                    "Сейчас включена " + what + ".\n\n" +
                    "Откройте «Безопасность Windows» → «Защита от вирусов и угроз» →\n" +
                    "«Управление параметрами», выключите обе защиты и повторите.",
                    "Сначала отключите защиты",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                try
                {
                    Process.Start(new ProcessStartInfo("windowsdefender://threatsettings/")
                    {
                        UseShellExecute = true,
                    });
                }
                catch
                {
                }

                return false;
            }

            DialogResult answer = MessageBox.Show(
                "Windows Defender будет отключён полностью:\n" +
                "• защита в реальном времени, облачная защита и проверка загрузки;\n" +
                "• службы и драйверы защитника, его задачи и политики;\n" +
                "• SmartScreen, Smart App Control и брандмауэр Windows;\n" +
                "• раздел «Безопасность Windows».\n\n" +
                "Что нужно знать:\n" +
                "• античиты (Vanguard, EAC, BattlEye) могут отказаться запускаться;\n" +
                "• Windows Update может пытаться вернуть компоненты защитника;\n" +
                "• файлы защитника переименовываются, а не удаляются, поэтому\n" +
                "  откат возможен стрелкой отката;\n" +
                "• на Windows 11 WOTBO сам перезагрузит ПК в безопасный режим\n" +
                "  (две перезагрузки, всё автоматически); защиту от подделки\n" +
                "  и защиту в реальном времени выключать вручную не нужно.\n\n" +
                "Продолжить?",
                "Отключение Windows Defender",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (answer != DialogResult.Yes)
            {
                return false;
            }

            if (DefenderStatus.IsBitLockerOn())
            {
                DialogResult bitlocker = MessageBox.Show(
                    "На системном диске включён BitLocker.\n" +
                    "Перезагрузка в безопасный режим может запросить ключ восстановления.\n\n" +
                    "Продолжить?",
                    "BitLocker",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);

                if (bitlocker != DialogResult.Yes)
                {
                    return false;
                }
            }

            return true;
        }

        private bool ConfirmDefenderRollback()
        {
            return MessageBox.Show(
                "Восстановить Windows Defender?\n\n" +
                "Файлы защитника вернутся из *.wotbo_bak, а службы, драйверы,\n" +
                "задачи, брандмауэр и SmartScreen — в прежнее состояние.\n\n" +
                "Продолжить?",
                "Восстановление Windows Defender",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void HandleDefenderApplied()
        {
            switch (DefenderTweak.LastOutcome)
            {
                case DefenderTweak.DefenderOutcome.Applied:
                    ShowNotification(
                        "Защитник",
                        "Windows Defender отключён. Перезагрузите ПК, чтобы выгрузить драйверы.",
                        ToolTipIcon.Info);
                    break;

                case DefenderTweak.DefenderOutcome.AppliedNeedsReboot:
                    ShowNotification(
                        "Защитник",
                        "Windows Defender отключён. Нужна перезагрузка для выгрузки драйверов.",
                        ToolTipIcon.Warning);
                    break;

                case DefenderTweak.DefenderOutcome.SafeModeApply:
                    OfferDefenderReboot(
                        "Нужна перезагрузка в безопасный режим.\n\n" +
                        "WOTBO применит изменения автоматически, вернёт обычный режим\n" +
                        "и после загрузки покажет результат. Понадобятся две перезагрузки.",
                        false);
                    break;

                default:
                    ShowDefenderFailure("Defender не отключён");
                    break;
            }
        }

        private void HandleDefenderRollback()
        {
            switch (DefenderTweak.LastOutcome)
            {
                case DefenderTweak.DefenderOutcome.Restored:
                    ShowNotification("Защитник", "Windows Defender восстановлен.", ToolTipIcon.Info);
                    break;

                case DefenderTweak.DefenderOutcome.SafeModeRestore:
                    OfferDefenderReboot(
                        "Откат нужно завершить в безопасном режиме.\n\n" +
                        "WOTBO вернёт файлы и службы автоматически и перезагрузит ПК обратно.\n" +
                        "Понадобятся две перезагрузки.",
                        true);
                    break;

                case DefenderTweak.DefenderOutcome.RestoredNeedsReboot:
                    OfferDefenderReboot(
                        "Windows Defender восстановлен.\n\n" +
                        "Чтобы запустить его службы, нужна перезагрузка.\n" +
                        "Понадобится одна перезагрузка.",
                        true,
                        false);
                    break;

                default:
                    ShowDefenderFailure("Откат Defender не завершён");
                    break;
            }
        }

        private void OfferDefenderReboot(string text, bool forRollback, bool abortOnDecline = true)
        {
            DialogResult answer = MessageBox.Show(
                text + "\n\nПерезагрузить сейчас?",
                "WOTBO",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (answer != DialogResult.Yes)
            {
                if (!abortOnDecline)
                {
                    ShowNotification(
                        "Защитник",
                        "Перезагрузка отложена. Перезагрузите ПК вручную, чтобы запустить защиту.",
                        ToolTipIcon.Info);
                    return;
                }

                DefenderTweak.AbortPrepared(AppServices.TweakContext);

                if (forRollback)
                {
                    checkBox_disabledefender.Enabled = false;
                    back_main_12.Visible = true;
                }
                else
                {
                    checkBox_disabledefender.Enabled = true;
                    back_main_12.Visible = false;
                }

                ShowNotification("Защитник", "Изменения отменены.", ToolTipIcon.Info);
                return;
            }

            DefenderTweak.Reboot(AppServices.TweakContext);
            ShowNotification(
                "Защитник",
                "Перезагрузка…",
                ToolTipIcon.Warning);
        }

        private void ShowDefenderFailure(string headline)
        {
            string details = DefenderTweak.LastDetails;
            if (string.IsNullOrWhiteSpace(details))
            {
                details = DefenderEngine.ReadLastLog(10);
            }

            if (string.IsNullOrWhiteSpace(details))
            {
                details = "(подробностей нет)";
            }

            MessageBox.Show(
                headline + "\n\n" +
                details.Trim() + "\n\n" +
                "Лог: " + DefenderPaths.LogDirectory + "\n" +
                "Журнал: " + DefenderPaths.JournalFile,
                "WOTBO",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        private readonly System.Collections.Generic.Dictionary<Control, bool> _defenderLockEnabled =
            new System.Collections.Generic.Dictionary<Control, bool>();

        private readonly System.Collections.Generic.Dictionary<Control, bool> _defenderLockVisible =
            new System.Collections.Generic.Dictionary<Control, bool>();

        /// <summary>
        /// Отключение Defender меняет службы и брандмауэр, поэтому вместе с ним
        /// нельзя применять другие твики: пока чекбокс отмечен, остальные
        /// блокируются, а стрелки отката скрываются.
        /// </summary>
        private void ApplyDefenderExclusiveMode(bool locked)
        {
            if (locked)
            {
                _defenderLockEnabled.Clear();
                _defenderLockVisible.Clear();

                int uncheckedCount = 0;

                foreach (Control control in TweakDefenderControls())
                {
                    CheckBox box = control as CheckBox;
                    if (box != null)
                    {
                        if (box == checkBox_disabledefender)
                        {
                            continue;
                        }

                        _defenderLockEnabled[box] = box.Enabled;

                        if (box.Checked)
                        {
                            box.Checked = false;
                            uncheckedCount++;
                        }

                        box.Enabled = false;
                        continue;
                    }

                    PictureBox back = control as PictureBox;
                    if (back != null)
                    {
                        _defenderLockVisible[back] = back.Visible;
                        back.Visible = false;
                    }
                }

                if (uncheckedCount > 0)
                {
                    ShowNotification(
                        "Защитник",
                        "Другие твики сняты: отключение Windows Defender меняет службы " +
                        "и брандмауэр, поэтому вместе с ним они не применяются. " +
                        "Выберите их отдельно после перезагрузки.",
                        ToolTipIcon.Info);
                }

                return;
            }

            foreach (var pair in _defenderLockEnabled)
            {
                pair.Key.Enabled = pair.Value;
            }

            foreach (var pair in _defenderLockVisible)
            {
                pair.Key.Visible = pair.Value;
            }

            _defenderLockEnabled.Clear();
            _defenderLockVisible.Clear();
        }

        /// <summary>
        /// Чекбоксы и стрелки отката именно твиков. Настройки WOTBO и списки
        /// приложений, очистки и автозагрузки сюда не входят: режим Defender
        /// блокирует только твики и не должен снимать обычные настройки.
        /// </summary>
        private IEnumerable<Control> TweakDefenderControls()
        {
            foreach (TweakUiBinder binder in tweakBinders.Values)
            {
                if (binder.CheckBox != null)
                {
                    yield return binder.CheckBox;
                }

                if (binder.RollbackArrow != null)
                {
                    yield return binder.RollbackArrow;
                }
            }

            // NVIDIA Ansel привязан к своей кнопке вручную, не через Bind.
            if (checkBox_ansel != null)
            {
                yield return checkBox_ansel;
            }

            if (back_gpu_4 != null)
            {
                yield return back_gpu_4;
            }
        }

        private static System.Collections.Generic.IEnumerable<T> DescendantControls<T>(Control root)
            where T : Control
        {
            foreach (Control child in root.Controls)
            {
                T typed = child as T;
                if (typed != null)
                {
                    yield return typed;
                }

                foreach (T nested in DescendantControls<T>(child))
                {
                    yield return nested;
                }
            }
        }

        /// <summary>
        /// Строка «DirectX flip-model в окнах»: создаётся в коде, потому что
        /// GPU-панель уже заполнена, а прокрутка сама подхватит новую строку.
        /// </summary>
        private void SetupFlipModelToggle()
        {
            back_gpu_10 = new PictureBox
            {
                Name = "back_gpu_10",
                Location = new Point(Dpi.Px(0), Dpi.Px(225)),
                Size = new Size(Dpi.Px(15), Dpi.Px(15)),
                SizeMode = PictureBoxSizeMode.StretchImage,
                BackgroundImage = back_gpu_9.BackgroundImage,
                BackgroundImageLayout = ImageLayout.Stretch,
                TabStop = false,
                Cursor = SystemCursors.Hand,
                Visible = false,
            };

            checkBox_flipmodel = new WotboCheckBox
            {
                Name = "checkBox_flipmodel",
                Text = "Оптимизация оконного режима DirectX\n(Windowed Flip-Model)",
                AutoSize = false,
                Size = new Size(Dpi.Px(252), Dpi.Px(32)),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(Dpi.Px(20), Dpi.Px(225)),
                Font = panel2.Font,
                TabIndex = 101,
                UseVisualStyleBackColor = true,
            };
            checkBox_flipmodel.CheckedChanged += CheckBox_CheckedChanged;

            toolTip1.SetToolTip(
                checkBox_flipmodel,
                "Windows 11 22H2+: переводит DX10/DX11 игры в окне и без рамки\n" +
                "с blt-модели на flip-модель. Ниже задержка кадра, работают\n" +
                "Auto HDR и VRR. DX12 уже использует flip. DX9, OpenGL и Vulkan\n" +
                "не затрагиваются. Эксклюзивный полный экран тоже. В играх без\n" +
                "V-Sync возможны разрывы.");

            panel2.Controls.Add(back_gpu_10);
            panel2.Controls.Add(checkBox_flipmodel);
        }

        private void SetupTweakBinders()
        {
            SetupFlipModelToggle();

            checkBox_disabledefender.CheckedChanged +=
                (sender, args) => ApplyDefenderExclusiveMode(checkBox_disabledefender.Checked);

            Bind("main.defender", checkBox_disabledefender, back_main_12,
                "defenderdisabled был применён",
                onDetected: () =>
                {
                    // Защитник мог быть выключен другой программой — тогда
                    // бэкапа WOTBO нет и откат показывать нельзя.
                    if (!DefenderTweak.HasBackup())
                    {
                        back_main_12.Visible = false;
                        Log.Warn("Tweak:main.defender", "нет бэкапа WOTBO — стрелка отката скрыта");
                    }
                },
                confirmApply: ConfirmDefenderApply,
                confirmRollback: ConfirmDefenderRollback,
                wrap: DefenderProgress,
                afterApply: HandleDefenderApplied,
                afterRollback: HandleDefenderRollback);

            Bind("main.regpack", checkBox_reg, back_main_1, "regpack был применён",
                afterApply: () => ShowNotification("Настройки Реестра", "Рекомендуется перезагрузить ПК после применения данного твика!", ToolTipIcon.Warning));
            Bind("main.reservedstorage", checkBox_dism, back_main_2,
                wrap: action => BusyWrap("Зарезервированное хранилище", "Выполняется DISM…", action));
            Bind("main.hibernate", checkBox_gibernate, back_main_3, "hiberfil'a нету");
            Bind("main.powerscheme", checkBox_scheme, back_main_4, "imported_powerscheme был применён",
                wrap: action => BusyWrap("Схема питания", "Применяется схема питания…", action));
            Bind("main.mpo", checkBox_mpo, back_main_6, "MPO был применён");
            Bind("main.usb", checkBox_usb, back_main_7, "usbpowersaving был применён");
            Bind("main.mitigations", checkBox_mtiititit, back_main_9, "spectre and meltdown был применён");
            Bind("main.mmagent", checkBox_mmagent, back_main_10, "mmagent был применён");
            Bind("main.pagefile", checkBox_page, back_main_11);
            Bind("main.mousefix", checkBox_mousefix, back_main_5);
            Bind("main.audio", checkBox_audio, back_main_13, "AllowHeadlessExecution BackgroundAudioPolicy был применён");
            Bind("main.dwminput", checkBox_dwninput, back_main_14, "DwmInputUsesIoCompletionPort был применён");
            Bind("main.powerlatency", checkBox_tolerate, back_main_16, "Power\\ExitLatency был применён");
            Bind("main.startupdelay", checkBox_startupdelay, back_main_17, "задержка автозапуска убрана");
            Bind("main.mmcss", checkBox_mmcss, back_main_18, "приоритет мультимедиа включён");
            Bind("main.kbqueue", checkBox_kbqueue, back_main_19, "буфер ввода уменьшен");
            Bind("main.ipilatency", checkBox_ipilatency, back_main_20, "задержка IPI отключена");
            Bind("main.vbs", checkBox_vbs, back_main_21, "VBS/HVCI и гипервизор отключены",
                confirmApply: () => MessageBox.Show(
                    "Отключаются VBS/HVCI и запуск гипервизора Windows.\n\n" +
                    "Это может снизить накладные расходы и освободить память, но ослабит защиту ядра от эксплойтов.\n\n" +
                    "Перестанут работать: Hyper-V, WSL2, Docker Desktop, Windows Sandbox, эмуляторы Android и виртуальные машины.\n" +
                    "Совместимость с античитами проверьте отдельно: требования у игр меняются.\n\n" +
                    "Полный эффект — после перезагрузки.\n\n" +
                    "Применить?",
                    "Виртуализация безопасности", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes);
            Bind("main.searchindex", checkBox_searchindex, back_main_22, "индексация поиска отключена");
            Bind("pro.win32priority", checkBox_pro_11, back_pro_11, "Win32PrioritySeparation был применён",
                inApply: () => new Win32PriorityForm().ShowDialog());

            Bind("gpu.hdcp", checkBox_hdcp, back_gpu_2);
            Bind("gpu.nvidia", checkBox_dopNVIDIA_tweaks, back_gpu_3);
            Bind("gpu.directplay", checkBox_directplay, back_gpu_1);
            Bind("gpu.gamebar", checkBox_gamebar, back_gpu_5, "окно Game Bar отключено");
            Bind("gpu.nvecc", checkBox_nvecc, back_gpu_6, "ECC и скрабберы отключены");
            Bind("gpu.nvpowerhard", checkBox_nvhard, back_gpu_8, "непроверенные параметры NVIDIA включены",
                confirmApply: () => MessageBox.Show(
                    "НЕПРОВЕРЕНО.\n\n" +
                    "ASPM, GC6, RTD3, ELPG и PLL отключаются напрямую в драйвере NVIDIA. " +
                    "На части видеокарт и версий драйвера это даёт чёрный экран или BSOD.\n\n" +
                    "Сначала создайте точку восстановления. Если отключали её твиком " +
                    "«Отключить точки восстановления» — включите обратно.\n\n" +
                    "Всё равно применить?",
                    "Непроверенные параметры NVIDIA", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes);
            Bind("gpu.nvtelemetry", checkBox_nvtelemetry, back_gpu_9, "телеметрия NVIDIA отключена");
            Bind("gpu.flipmodel", checkBox_flipmodel, back_gpu_10, "flip-model для оконных игр включён");

            Bind("ui.buttons", checkBoxUI_Buttons_1, back_ui_1, "buttons был применён");
            Bind("ui.explorerdetails", checkBoxUI_Buttons_2, back_ui_2, "litle_explorer_things был применён",
                afterRollback: () => ExplorerDetailsTweak.RestartExplorer(AppServices.TweakContext));
            Bind("ui.jpegquality", checkBoxUI_Buttons_4, back_ui_4, "JPEGImportQuality был применён");
            Bind("ui.bluefolders", checkBox_bluefolders, back_ui_5, "синие папки были применены",
                afterRollback: () => BlueFoldersTweak.StartExplorerForRollback(AppServices.TweakContext));
            Bind("ui.contextmenu", checkBox_contex, back_ui_6, "contex11 был применён",
                afterRollback: () => ContextMenuTweak.RestartExplorer(AppServices.TweakContext));
            Bind("ui.cleancontext", checkBox_cleancontext, back_ui_13, "контекстное меню очищено");
            Bind("ui.shortcutsuffix", checkBox_shortcut, back_ui_14, "приписка у ярлыков убрана");
            Bind("ui.win11header", checkBox_shapka, back_ui_7, "shapka11 был применён",
                afterRollback: () => Win11HeaderTweak.RestartExplorer(AppServices.TweakContext));
            Bind("ui.wotbocontext", checkBox_wotboincontex, back_ui_8, "wotbo in contex был применён");
            Bind("ui.explorerrestart", checkBox_explorer, back_ui_9, "restart explorer был применён");
            Bind("ui.ffmpeg", checkBox_ffmpeg, back_ui_10, "FFmpeg был применён",
                beforeApply: () => ShowNotification("FFMPEG", "Ожидайте скачивания FFMPEG. Программа не зависла!", ToolTipIcon.Info));
            Bind("ui.mica", checkBox_mica, back_ui_11, "ExplorerBlurMica был применён",
                afterRollback: () => MicaTweak.RestoreExplorerAfterRollback(AppServices.TweakContext));
            Bind("ui.cursors", checkBox_cursors, back_ui_12, "курсоры были установлены",
                afterRollback: () => CursorsTweak.RefreshSystemCursors());

            Bind("extra.onedrive", checkBox_onedrive, null, "OneDrive был удалён",
                wrap: action => BusyWrap("OneDrive", "Удаляем OneDrive…", action),
                showRollbackOnApply: false, showRollbackOnDetect: false);
            Bind("extra.compactos", checkBox_compactos, null,
                disableOnApply: false, showRollbackOnApply: false);
            Bind("extra.iconcache", checkBox_picture_cache, back_dop_1, "Max Cached Icons был применён");
            Bind("extra.mobiletraffic", checkBox_mobile_traffic, back_dop_2, "DefaultTTL был применён");
            Bind("extra.scoobe", checkBox_nastroyka, back_dop_3, "ScoobeSystemSettingEnabled был применён");
            Bind("extra.stickykeys", checkBox_zalipanie, back_dop_4, "StickyKeys был применён");
            Bind("extra.dwmpriority", checkBox_dwm, back_dop_6, "dwm.exe priority был применён");
            Bind("extra.edge", checkBox_edge, back_dop_edge, "Edge был применён",
                uncheckOnDetect: true);
            Bind("extra.movetemp", checkBox_move_temp, back_dop_movetemp);
            Bind("extra.driversearch", checkBox_drivers, back_dop_8, "драйверы из Центра обновления отключены");
            Bind("extra.backgroundapps", checkBox_background, back_dop_9, "фоновые приложения отключены");
            Bind("extra.searchweb", checkBox_searchweb, back_dop_10, "поиск без интернета и Copilot");
            Bind("extra.maintenance", checkBox_maintenance, back_dop_11, "обслуживание отключено");
            Bind("extra.sysrestore", checkBox_sysrestore, back_dop_12, "точки восстановления отключены");
            Bind("extra.nagle", checkBox_nagle, back_dop_13, "Nagle отключён");
            Bind("extra.appcompat", checkBox_appcompat, back_dop_14, "помощник совместимости отключён");
            Bind("extra.kernellatency", checkBox_kernellatency, back_dop_15, "низкая задержка ядра включена",
                confirmApply: ConfirmKernelLatencyApply);
            Bind("extra.sleepstudy", checkBox_sleepstudy, back_dop_17, "SleepStudy отключён");
            Bind("extra.telemetry", checkBox_telemetry, back_dop_18, "службы телеметрии отключены");
            Bind("extra.widgets", checkBox_widgets, back_dop_19, "виджеты отключены");

            Bind("pro.homegallery", checkBox_pro_1, back_pro_1, "pro_1 был применён",
                afterRollback: () => AppServices.Processes.StartCaptured(
                    "taskkill /f /im explorer.exe && timeout /t 1 && explorer.exe"));
            Bind("pro.windowsupdate", checkBox_pro_3, back_pro_3, "WindowsUpdate\\AU был применён",
                uncheckOnDetect: true);
            Bind("pro.csrss", checkBox_CSRSS, back_dop_7, "csrss.exe priority был применён");
            Bind("pro.bufferbloat", checkBox_pro_12, back_pro_12, "bufferbloat был применён",
                confirmApply: () => MessageBox.Show(
                    "Bufferbloat - явление, когда чрезмерная буферизация вызывает увеличение времени прохождения пакетов (Ping) и разброса задержки пакетов (Packetloss)\n\n" +
                    "Рекомендуется использовать только если у вас нестабильное соединение!\n(Например мобильный интернет и т.д)\n" +
                    "!Твик может незначительно снизить скорость интернета!\n" +
                    "В случае если у вас стало хуже, или же вам не нужен этот твик, просто откатите его.\n" +
                    "Применить?",
                    "Windows optimization tool by oixro (WOTBO)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
            Bind("pro.unlocker", checkBox_pro_13, back_pro_13, "unclockewr был применён");

            TweakHoverInfo.Register(checkBox_ansel.Name, "gpu.ansel");
            TweakHoverInfo.Register(back_gpu_4.Name, "gpu.ansel");
        }
        #endregion
    }
}
