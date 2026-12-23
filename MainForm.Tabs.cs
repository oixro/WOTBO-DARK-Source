using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Apps;
using WOTBO.Services.Cleanup;
using WOTBO.UI;

namespace WOTBO
{
    /// <summary>
    /// Две списочные вкладки: установленные приложения и глубокая очистка.
    /// Строки — обычные чекбоксы в ScrollPanel, поэтому полоса прокрутки
    /// своя, как на остальных вкладках, а не системная белая.
    /// </summary>
    public partial class MainForm
    {
        private const int ListRowStep = 20;

        private AppsService appsService;
        private CleanupService cleanupService;
        private AppIconService appsIcons;

        private ScrollPanel appsContent;
        private Label appsStatus;
        private Label appsLoading;
        private Button appsRefresh;
        private Button appsRemove;
        private volatile int appsIconVersion;

        private ScrollPanel cleanupContent;
        private Label cleanupStatus;
        private Button cleanupRefresh;
        private Button cleanupClean;
        private Button cleanupSelectAll;

        private bool appsLoaded;
        private bool appsBusy;
        private bool cleanupLoaded;
        private bool cleanupBusy;

        private void SetupExtraTabs()
        {
            appsService = new AppsService(AppServices.Processes, Log.Instance);
            cleanupService = new CleanupService(AppServices.Processes, Log.Instance);
            appsIcons = new AppIconService(Log.Instance);

            FormClosed += delegate
            {
                if (appsContent != null)
                {
                    foreach (PictureBox picture in appsContent.Controls
                        .OfType<Panel>()
                        .SelectMany(row => row.Controls.OfType<PictureBox>()))
                    {
                        picture.Image = null;
                    }
                }

                appsIcons?.Dispose();
            };

            BuildAppsPanel();
            BuildCleanupPanel();
            SetupStartupTab();

            panel_apps.VisibleChanged += delegate
            {
                if (panel_apps.Visible && !appsLoaded && !appsBusy)
                {
                    LoadAppsAsync();
                }
            };

            panel_cleanup.VisibleChanged += delegate
            {
                if (panel_cleanup.Visible && !cleanupLoaded && !cleanupBusy)
                {
                    ScanCleanupAsync();
                }
            };
        }

        private void BuildAppsPanel()
        {
            CreateListChrome(
                panel_apps,
                "Установленные приложения",
                "Store/UWP-пакеты текущего пользователя. Удаление необратимо.",
                out appsContent,
                out appsStatus,
                out appsRefresh,
                out appsRemove);

            appsRemove.Text = "Удалить";
            appsRemove.Enabled = false;

            appsLoading = new Label
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AutoSize = false,
                BackColor = LogTheme.WindowBackColor,
                Font = new Font(Font.FontFamily, Dpi.FontPoints(9.5f), FontStyle.Bold),
                ForeColor = LogTheme.TextColor,
                Location = appsContent.Location,
                Name = "appsLoading",
                Size = appsContent.Size,
                Text = "Загрузка списка приложений…",
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = false,
            };
            panel_apps.Controls.Add(appsLoading);
            appsLoading.BringToFront();

            appsRefresh.Click += delegate { LoadAppsAsync(); };
            appsRemove.Click += delegate { RemoveAppsAsync(); };
        }

        private void BuildCleanupPanel()
        {
            CreateListChrome(
                panel_cleanup,
                "Глубокая очистка",
                "Занятые файлы пропускаются. Отката нет.",
                out cleanupContent,
                out cleanupStatus,
                out cleanupRefresh,
                out cleanupClean);

            cleanupClean.Text = "Очистить";
            cleanupClean.Enabled = false;

            cleanupSelectAll = CreateFlatButton(
                panel_cleanup,
                "Безопасные",
                Dpi.Px(172),
                panel_cleanup.ClientSize.Height - Dpi.Px(34),
                95);
            cleanupSelectAll.Enabled = false;
            toolTip1.SetToolTip(cleanupSelectAll, "Отметить только безопасные пункты. Остальные выбирайте вручную.");
            panel_cleanup.Controls.Add(cleanupSelectAll);

            cleanupRefresh.Click += delegate { ScanCleanupAsync(); };
            cleanupClean.Click += delegate { CleanSelectedAsync(); };
            cleanupSelectAll.Click += delegate { SelectAllCleanup(); };
        }

        private void CreateListChrome(
            Panel panel,
            string title,
            string hint,
            out ScrollPanel content,
            out Label status,
            out Button refresh,
            out Button action,
            string actionText = "Удалить",
            bool withRefresh = true)
        {
            panel.Controls.Clear();

            var titleLabel = new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                Font = new Font(Font, FontStyle.Bold),
                ForeColor = LogTheme.HeadingColor,
                Location = new Point(Dpi.Px(6), Dpi.Px(5)),
                Text = title,
            };
            panel.Controls.Add(titleLabel);

            content = new ScrollPanel
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Location = new Point(Dpi.Px(6), Dpi.Px(28)),
                Name = panel.Name + "_content",
                Size = new Size(
                    Math.Max(100, panel.ClientSize.Width - Dpi.Px(12)),
                    Math.Max(100, panel.ClientSize.Height - Dpi.Px(withRefresh || actionText != null ? 92 : 54))),
                TabIndex = 0,
            };
            panel.Controls.Add(content);
            new PanelScroller(content);

            status = new Label
            {
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.MutedColor,
                // Без кнопок подпись статуса прижимаем к низу панели,
                // иначе между ней и краем остаётся пустая полоса.
                Location = new Point(
                    Dpi.Px(6),
                    panel.ClientSize.Height - Dpi.Px(withRefresh || actionText != null ? 58 : 28)),
                Size = new Size(
                    Math.Max(100, panel.ClientSize.Width - Dpi.Px(12)),
                    Dpi.Px(18)),
                Text = hint,
            };
            panel.Controls.Add(status);

            refresh = null;
            if (withRefresh)
            {
                refresh = CreateFlatButton(
                    panel,
                    "Обновить",
                    Dpi.Px(6),
                    panel.ClientSize.Height - Dpi.Px(34),
                    77);
                panel.Controls.Add(refresh);
            }

            action = null;
            if (actionText != null)
            {
                action = CreateFlatButton(
                    panel,
                    actionText,
                    Dpi.Px(89),
                    panel.ClientSize.Height - Dpi.Px(34),
                    77,
                    true);
                panel.Controls.Add(action);
            }
        }

        private Button CreateFlatButton(Panel panel, string text, int left, int top, int width, bool primary = false)
        {
            var button = new WotboRoundedButton
            {
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Location = new Point(left, top),
                Primary = primary,
                Size = new Size(Dpi.Px(width), Dpi.Px(23)),
                TabStop = false,
                Text = text,
            };
            return button;
        }

        private static readonly object CleanupHeaderTag = new object();

        private static void ClearRows(ScrollPanel content)
        {
            var rows = content.Controls
                .Cast<Control>()
                .Where(control => control is CheckBox
                    || control.Tag is AppPackage
                    || ReferenceEquals(control.Tag, CleanupHeaderTag))
                .ToList();

            foreach (Control row in rows)
            {
                content.Controls.Remove(row);
                row.Dispose();
            }
        }

        private void AddCleanupHeader(ScrollPanel content, string text)
        {
            int top = NextRowTop(content) + Dpi.Px(4);

            var header = new Label
            {
                AutoEllipsis = true,
                AutoSize = false,
                BackColor = Color.Transparent,
                Font = new Font(content.Font, FontStyle.Bold),
                ForeColor = LogTheme.MutedColor,
                Height = Dpi.Px(16),
                Left = 0,
                Tag = CleanupHeaderTag,
                Text = text,
                Top = top,
                Width = Math.Max(80, content.ClientSize.Width - 14),
            };

            content.Controls.Add(header);
        }

        /// <summary>
        /// Низ последней строки списка. Полосу прокрутки и прочие служебные
        /// контролы не учитываем: после растягивания окна thumb уезжает вниз
        /// и раньше утаскивал за собой весь список.
        /// </summary>
        private int NextRowTop(ScrollPanel content)
        {
            int bottom = 0;
            foreach (Control control in content.Controls)
            {
                if (control is CheckBox
                    || control.Tag is AppPackage
                    || ReferenceEquals(control.Tag, CleanupHeaderTag))
                {
                    bottom = Math.Max(bottom, control.Bottom);
                }
            }

            return bottom == 0 ? Dpi.Px(2) : bottom + Dpi.Px(2);
        }

        private void AddRow(ScrollPanel content, string text, string tooltip, object tag, EventHandler onChecked)
        {
            int top = NextRowTop(content);

            var row = new WotboCheckBox
            {
                AutoEllipsis = true,
                AutoSize = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                Font = content.Font,
                ForeColor = LogTheme.TextColor,
                Height = Dpi.Px(17),
                Left = 0,
                Tag = tag,
                Text = text,
                Top = top,
                UseVisualStyleBackColor = true,
                Width = Math.Max(80, content.ClientSize.Width - 14),
            };

            row.CheckedChanged += onChecked;
            content.Controls.Add(row);

            if (!string.IsNullOrEmpty(tooltip))
            {
                toolTip1.SetToolTip(row, tooltip);
            }
        }

        private void AddAppRow(ScrollPanel content, AppPackage package, EventHandler onChecked)
        {
            int top = NextRowTop(content);
            int iconSize = Math.Max(Dpi.Px(16), 16);
            int rowHeight = Math.Max(Dpi.Px(22), iconSize + Dpi.Px(6));
            int checkSize = Dpi.Px(16);
            int iconLeft = Dpi.Px(18);
            int textLeft = iconLeft + iconSize + Dpi.Px(4);

            var row = new Panel
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Color.Transparent,
                Height = rowHeight,
                Left = 0,
                Tag = package,
                Top = top,
                Width = Math.Max(80, content.ClientSize.Width - 14),
            };

            var check = new WotboCheckBox
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                CheckAlign = ContentAlignment.MiddleLeft,
                Height = checkSize,
                Left = 0,
                Tag = package,
                TabIndex = 0,
                Top = Math.Max(0, (rowHeight - checkSize) / 2),
                UseVisualStyleBackColor = true,
                Width = checkSize,
            };
            check.CheckedChanged += onChecked;

            var picture = new PictureBox
            {
                BackColor = Color.Transparent,
                Height = iconSize,
                Left = iconLeft,
                SizeMode = PictureBoxSizeMode.Zoom,
                TabStop = false,
                Top = Math.Max(0, (rowHeight - iconSize) / 2),
                Width = iconSize,
            };
            picture.Image = appsIcons.GetGeneric(iconSize);

            var label = new Label
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                AutoEllipsis = true,
                AutoSize = false,
                BackColor = Color.Transparent,
                Font = content.Font,
                ForeColor = LogTheme.TextColor,
                Height = rowHeight,
                Left = textLeft,
                Text = package.DisplayName,
                TextAlign = ContentAlignment.MiddleLeft,
                Top = 0,
                UseMnemonic = false,
                Width = Math.Max(20, row.Width - textLeft),
            };

            string tooltip = package.Name + "\r\n" + package.FullName;
            toolTip1.SetToolTip(row, tooltip);
            toolTip1.SetToolTip(check, tooltip);
            toolTip1.SetToolTip(picture, tooltip);
            toolTip1.SetToolTip(label, tooltip);

            EventHandler toggle = delegate { check.Checked = !check.Checked; };
            row.Click += toggle;
            picture.Click += toggle;
            label.Click += toggle;

            row.Controls.Add(check);
            row.Controls.Add(picture);
            row.Controls.Add(label);
            content.Controls.Add(row);
        }

        private static List<CheckBox> CheckedRows(ScrollPanel content)
        {
            return content.Controls
                .OfType<CheckBox>()
                .Where(row => row.Checked)
                .ToList();
        }

        private static List<CheckBox> CheckedAppRows(ScrollPanel content)
        {
            return content.Controls
                .OfType<Panel>()
                .Where(panel => panel.Tag is AppPackage)
                .SelectMany(panel => panel.Controls.OfType<CheckBox>())
                .Where(row => row.Checked)
                .ToList();
        }

        private void UpdateAppsButtons()
        {
            if (appsRemove != null && appsContent != null)
            {
                appsRemove.Enabled = !appsBusy && CheckedAppRows(appsContent).Count > 0;
            }
        }

        private void UpdateCleanupButtons()
        {
            if (cleanupClean != null && cleanupContent != null)
            {
                int rows = cleanupContent.Controls.OfType<CheckBox>().Count();
                cleanupClean.Enabled = !cleanupBusy && CheckedRows(cleanupContent).Count > 0;
                cleanupSelectAll.Enabled = !cleanupBusy && rows > 0;
            }
        }

        private void SelectAllCleanup()
        {
            if (cleanupBusy || cleanupContent == null)
            {
                return;
            }

            // Сначала снимаем все галочки, включая ранее отмеченные вручную
            // Review-пункты: «Безопасные» должно оставлять только safe.
            foreach (CheckBox row in cleanupContent.Controls.OfType<CheckBox>())
            {
                row.Checked = false;
            }

            foreach (CheckBox row in cleanupContent.Controls.OfType<CheckBox>())
            {
                var item = row.Tag as CleanupItem;
                if (item == null || item.Safety != CleanupSafety.Safe)
                {
                    continue;
                }

                row.Checked = true;
            }

            UpdateCleanupButtons();
        }

        private async void LoadAppsAsync()
        {
            if (appsBusy)
            {
                return;
            }

            appsBusy = true;
            appsLoaded = true;
            int iconVersion = ++appsIconVersion;
            appsRefresh.Enabled = false;
            appsRemove.Enabled = false;
            appsStatus.Text = string.Empty;
            appsLoading.Visible = true;
            appsLoading.BringToFront();
            bool readyToReveal = false;

            try
            {
                List<AppPackage> packages = await appsService.GetAsync();
                ClearRows(appsContent);

                foreach (AppPackage package in packages.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase))
                {
                    AddAppRow(
                        appsContent,
                        package,
                        delegate { UpdateAppsButtons(); });
                }

                PanelScroller.ResetContent(appsContent);
                appsStatus.Text = "Приложений: " + packages.Count;

                if (packages.Count > 0)
                {
                    appsStatus.Text = "Приложений: " + packages.Count + ", загружаем иконки…";
                    LoadAppIconsAsync(packages, iconVersion);
                }

                readyToReveal = true;
            }
            catch (Exception exception)
            {
                appsLoaded = false;
                appsStatus.Text = "Не удалось получить список";
                Log.Error("Apps", "LoadApps: " + exception.Message, exception);
            }
            finally
            {
                appsBusy = false;
                appsRefresh.Enabled = true;
                UpdateAppsButtons();
            }

            if (readyToReveal)
            {
                await RevealContentAsync(panel_apps, appsContent, appsLoading);
            }
            else
            {
                appsLoading.Visible = false;
            }
        }

        /// <summary>
        /// Показать готовые строки списка после загрузки или сканирования.
        /// Ждёт окончания анимации шапки, чтобы не оборвать её, и анимирует
        /// только содержимое: шапка, кнопки и статус уже на месте.
        /// </summary>
        private async Task RevealContentAsync(Panel panel, ScrollPanel content, Control loading)
        {
            while (panelReveal.IsPlaying)
            {
                if (IsDisposed || Disposing)
                {
                    return;
                }

                await Task.Delay(20);
            }

            if (IsDisposed || Disposing)
            {
                return;
            }

            if (loading != null && !loading.IsDisposed)
            {
                loading.Visible = false;
            }

            if (content == null || content.IsDisposed)
            {
                return;
            }

            content.Visible = true;
            if (panel != null && panel.Visible && !ScreenshotMode)
            {
                panelReveal.Play(content);
            }
        }

        private void LoadAppIconsAsync(List<AppPackage> packages, int version)
        {
            int size = Math.Max(Dpi.Px(16), 16);

            var thread = new Thread((ThreadStart)delegate
            {
                Dictionary<string, Bitmap> icons = null;
                var watch = Stopwatch.StartNew();

                try
                {
                    icons = appsIcons.Load(packages, size);
                    Log.Debug(
                        "Apps",
                        "иконки: " + icons.Count + " за " + watch.ElapsedMilliseconds + " мс");
                }
                catch (Exception exception)
                {
                    Log.Debug("Apps", "иконки: " + exception.Message);
                }

                if (icons == null || version != appsIconVersion || IsDisposed || !IsHandleCreated)
                {
                    return;
                }

                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (version == appsIconVersion)
                        {
                            ApplyAppIcons(icons);
                        }
                    }));
                }
                catch
                {
                }
            });

            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private void ApplyAppIcons(Dictionary<string, Bitmap> icons)
        {
            foreach (Panel row in appsContent.Controls.OfType<Panel>())
            {
                var package = row.Tag as AppPackage;
                if (package == null)
                {
                    continue;
                }

                Bitmap icon;
                if (!icons.TryGetValue(package.FullName, out icon))
                {
                    continue;
                }

                PictureBox picture = row.Controls.OfType<PictureBox>().FirstOrDefault();
                if (picture != null)
                {
                    picture.Image = icon;
                }
            }

            if (appsStatus != null && !appsStatus.IsDisposed)
            {
                int count = appsContent.Controls
                    .OfType<Panel>()
                    .Count(row => row.Tag is AppPackage);
                appsStatus.Text = "Приложений: " + count;
            }
        }

        private async void RemoveAppsAsync()
        {
            if (appsBusy)
            {
                return;
            }

            List<AppPackage> selected = CheckedAppRows(appsContent)
                .Select(row => row.Tag as AppPackage)
                .Where(item => item != null)
                .ToList();

            if (selected.Count == 0)
            {
                return;
            }

            DialogResult answer = WotboMessageBox.Show(
                "Удалить выбранные приложения: " + selected.Count + "?\n\n"
                    + "Приложения можно снова установить из Microsoft Store, но настройки и данные "
                    + "удалённого приложения будут потеряны. Откатить это действие нельзя.\n\n"
                    + "Продолжить?",
                "WOTBO",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes)
            {
                return;
            }

            appsBusy = true;
            appsRefresh.Enabled = false;
            appsRemove.Enabled = false;
            appsContent.Enabled = false;

            var failed = new List<string>();
            int done = 0;

            foreach (AppPackage package in selected)
            {
                appsStatus.Text = "Удаление " + (done + 1) + " из " + selected.Count + ": " + package.Name;
                bool ok = await appsService.RemoveAsync(package);
                if (!ok)
                {
                    failed.Add(package.Name);
                }
                else
                {
                    done++;
                }
            }

            appsBusy = false;
            appsContent.Enabled = true;
            appsRefresh.Enabled = true;
            ClearRows(appsContent);
            appsLoaded = false;
            LoadAppsAsync();

            if (failed.Count == 0)
            {
                WotboMessageBox.Show("Удалено приложений: " + done + ".", "WOTBO");
            }
            else
            {
                WotboMessageBox.Show(
                    "Удалено: " + done + ".\nНе удалось удалить: " + failed.Count
                        + "\n\n" + string.Join("\n", failed.Take(8))
                        + (failed.Count > 8 ? "\n…" : string.Empty),
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private async void ScanCleanupAsync()
        {
            if (cleanupBusy)
            {
                return;
            }

            cleanupLoaded = true;
            cleanupBusy = true;
            cleanupRefresh.Enabled = false;
            cleanupClean.Enabled = false;
            cleanupSelectAll.Enabled = false;
            ClearRows(cleanupContent);
            cleanupContent.Visible = false;
            cleanupStatus.Text = "Считаем размеры…";
            bool readyToReveal = false;

            try
            {
                List<CleanupItem> items = await Task.Run(() => cleanupService.CreateItems());
                string group = null;
                for (int i = 0; i < items.Count; i++)
                {
                    cleanupStatus.Text = "Считаем размеры… " + (i + 1) + " из " + items.Count;
                    CleanupItem item = await cleanupService.ScanAsync(items[i]);

                    // Пустые категории не показываем: список иначе превращается
                    // в десятки строк «0 Б». DISM показываем всегда.
                    if (item.Size <= 0 && item.Action == CleanupAction.Delete)
                    {
                        continue;
                    }

                    if (!string.Equals(group, item.Group, StringComparison.Ordinal))
                    {
                        group = item.Group;
                        AddCleanupHeader(cleanupContent, group);
                    }

                    AddRow(
                        cleanupContent,
                        item.ToString(),
                        CleanupTooltip(item),
                        item,
                        delegate { UpdateCleanupButtons(); });
                }

                PanelScroller.ResetContent(cleanupContent);

                long total = items.Sum(item => item.Size);
                cleanupStatus.Text = "Всего можно освободить: " + CleanupService.FormatSize(total);
                readyToReveal = true;
            }
            catch (Exception exception)
            {
                cleanupStatus.Text = "Ошибка подсчёта";
                Log.Error("Cleanup", "ScanCleanup: " + exception.Message, exception);
            }
            finally
            {
                cleanupBusy = false;
                cleanupRefresh.Enabled = true;
                UpdateCleanupButtons();
            }

            if (readyToReveal)
            {
                await RevealContentAsync(panel_cleanup, cleanupContent, null);
            }
            else
            {
                cleanupContent.Visible = true;
            }
        }

        private async void CleanSelectedAsync()
        {
            if (cleanupBusy)
            {
                return;
            }

            List<CleanupItem> selected = CheckedRows(cleanupContent)
                .Select(row => row.Tag as CleanupItem)
                .Where(item => item != null)
                .ToList();

            if (selected.Count == 0)
            {
                return;
            }

            CleanupItem leftovers = selected.FirstOrDefault(item => item.Id == "leftovers");
            if (leftovers != null && leftovers.Paths != null && leftovers.Paths.Count > 0)
            {
                var examples = leftovers.Paths.Take(25).ToList();
                string list = string.Join("\n", examples.ToArray());
                if (leftovers.Paths.Count > examples.Count)
                {
                    list += "\n… и ещё " + (leftovers.Paths.Count - examples.Count);
                }

                DialogResult confirmLeftovers = WotboMessageBox.Show(
                    "Будут удалены целые папки из AppData, которые WOTBO счёл остатками программ:\n\n"
                    + list
                    + "\n\nПроверьте список: внутри могут быть данные пользователя или portable-программ.\nУдалить эти папки?",
                    "WOTBO — остатки программ",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (confirmLeftovers != DialogResult.Yes)
                {
                    return;
                }
            }

            string warning = selected.Any(item => item.Action == CleanupAction.Dism)
                ? "\n\nDISM ResetBase необратим: после него нельзя удалить установленные обновления. Может занять 10–30 минут."
                : string.Empty;

            DialogResult answer = WotboMessageBox.Show(
                "Очистить выбранные пункты (" + selected.Count + ")?\n\n"
                    + "Файлы будут удалены без корзины. Занятые файлы останутся на месте." + warning,
                "WOTBO",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (answer != DialogResult.Yes)
            {
                return;
            }

            cleanupLoaded = true;
            cleanupBusy = true;
            cleanupRefresh.Enabled = false;
            cleanupClean.Enabled = false;
            cleanupSelectAll.Enabled = false;
            cleanupContent.Enabled = false;
            long freed = 0;
            bool failed = false;

            try
            {
                foreach (CleanupItem item in selected)
                {
                    if (IsDisposed || Disposing)
                    {
                        return;
                    }

                    cleanupStatus.Text = "Чистим: " + item.Name;
                    try
                    {
                        freed += await cleanupService.CleanAsync(item);
                    }
                    catch (Exception exception)
                    {
                        failed = true;
                        Log.Error("Cleanup", "ошибка очистки «" + item.Name + "»", exception);
                    }
                }
            }
            catch (Exception exception)
            {
                failed = true;
                Log.Error("Cleanup", "очистка прервана ошибкой", exception);
            }
            finally
            {
                cleanupBusy = false;
                if (!IsDisposed && !Disposing)
                {
                    cleanupContent.Enabled = true;
                    cleanupRefresh.Enabled = true;
                    UpdateCleanupButtons();
                    ScanCleanupAsync();
                }
            }

            if (failed)
            {
                WotboMessageBox.Show(
                    "Очистка завершилась ошибкой. Подробности — в логе.",
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            WotboMessageBox.Show(
                freed > 0
                    ? "Освобождено: " + CleanupService.FormatSize(freed) + "."
                    : "Очистка завершена.",
                "WOTBO",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private static string CleanupTooltip(CleanupItem item)
        {
            if (item.Action == CleanupAction.Dism)
            {
                return "DISM /StartComponentCleanup /ResetBase — необратимо, может занять 10–30 минут";
            }

            if (item.Action == CleanupAction.EmptyRecycleBin)
            {
                return "Корзина";
            }

            if (item.Action == CleanupAction.HibernateOff)
            {
                return "Отключит гибернацию и быстрый запуск. Вернуть можно твиком «Гибернация».";
            }

            string detail = string.IsNullOrEmpty(item.Detail)
                ? CleanupService.FormatSize(item.Size)
                : item.Detail;

            if (item.Safety == CleanupSafety.Review)
            {
                detail = "На ваше усмотрение. " + detail;
            }

            if (item.Paths == null || item.Paths.Count == 0)
            {
                return detail;
            }

            return item.Paths.Count == 1
                ? detail + "\n" + item.Paths[0]
                : detail + "\n" + item.Paths.Count + " мест";
        }
    }
}
