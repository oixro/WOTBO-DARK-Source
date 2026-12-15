using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.Services.Registry;
using WOTBO.Services.State;

namespace WOTBO.UI
{
    /// <summary>
    /// Подсказка при наведении на применённый твик:
    /// путь, старое/новое значение и время применения.
    ///
    /// Работает и для выключенных чекбоксов: событие берётся с любого
    /// контрола, а цель определяется рекурсивным hit-test'ом по координатам.
    /// </summary>
    public static class TweakHoverInfo
    {
        private static readonly Dictionary<string, string> ControlToTweak =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly object MapSync = new object();
        private static readonly object CacheSync = new object();

        /// <summary>Регистрация контрола из TweakUiBinder.</summary>
        public static void Register(string controlName, string tweakId)
        {
            if (string.IsNullOrEmpty(controlName) || string.IsNullOrEmpty(tweakId))
            {
                return;
            }

            lock (MapSync)
            {
                ControlToTweak[controlName] = tweakId;
            }
        }

        private const int MaxRegistryValues = 5;
        private const int MaxExportValues = 3;
        private const int MaxFiles = 3;

        private const int CacheSeconds = 30;
        private const int HoverDelayMs = 500;
        private const int AutoHideMs = 20000;

        private static Form _form;
        private static readonly object TipOwner = new object();
        private static Timer _hoverTimer;
        private static string _currentTweakId;
        private static string _pendingTweakId;
        private static Control _pendingMapped;
        private static Point _pendingScreenPoint;
        private static bool _attached;
        private static bool _enabled;
        private static readonly Dictionary<string, CachedTooltip> Cache =
            new Dictionary<string, CachedTooltip>(StringComparer.OrdinalIgnoreCase);

        private sealed class CachedTooltip
        {
            public string Text;
            public DateTime ExpiresUtc;
        }

        public static void Attach(Form form)
        {
            if (_attached || form == null)
            {
                return;
            }

            _attached = true;
            _form = form;
            _hoverTimer = new Timer { Interval = HoverDelayMs };
            _hoverTimer.Tick += OnHoverTimerTick;

            AppServices.Tweaks.Changed += OnStateChanged;
            form.FormClosed += delegate
            {
                ClearHover();
                if (_hoverTimer != null)
                {
                    _hoverTimer.Stop();
                    _hoverTimer.Dispose();
                    _hoverTimer = null;
                }

                AnimatedTip.DisposeShared();
                _form = null;
                _attached = false;
            };
            AttachRecursive(form);
        }

        /// <summary>
        /// Не показывать обычное описание твика, если для него сейчас
        /// выводится или готовится подробная подсказка о применении.
        /// </summary>
        public static bool ShouldSuppressDescription(Control control)
        {
            if (!_enabled || control == null)
            {
                return false;
            }

            string tweakId;
            Control mapped = FindMapped(control, out tweakId);
            if (mapped == null || string.IsNullOrEmpty(tweakId))
            {
                return false;
            }

            return string.Equals(_currentTweakId, tweakId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(_pendingTweakId, tweakId, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Включает или выключает подсказки. По умолчанию они выключены;
        /// состояние задаётся настройкой на вкладке «Интерфейс».
        /// </summary>
        public static void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (!enabled)
            {
                ClearHover();
            }
        }

        private static void OnStateChanged(string tweakId)
        {
            lock (CacheSync)
            {
                Cache.Remove(tweakId);
            }

            Form form = _form;
            if (form == null || form.IsDisposed)
            {
                return;
            }

            if (form.InvokeRequired)
            {
                try
                {
                    form.BeginInvoke(new Action<string>(OnStateChangedOnUi), tweakId);
                }
                catch
                {
                }

                return;
            }

            OnStateChangedOnUi(tweakId);
        }

        private static void OnStateChangedOnUi(string tweakId)
        {
            Form form = _form;
            if (form == null || form.IsDisposed)
            {
                return;
            }

            if (string.Equals(_currentTweakId, tweakId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(_pendingTweakId, tweakId, StringComparison.OrdinalIgnoreCase))
            {
                ClearHover();
            }
        }

        private static void AttachRecursive(Control control)
        {
            control.MouseMove += OnMouseMove;
            control.MouseLeave += OnMouseLeave;

            foreach (Control child in control.Controls)
            {
                AttachRecursive(child);
            }
        }

        private static void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_enabled)
            {
                ClearHover();
                return;
            }

            if (_form == null || _hoverTimer == null)
            {
                return;
            }

            Point clientPoint = _form.PointToClient(Cursor.Position);
            if (!_form.ClientRectangle.Contains(clientPoint))
            {
                ClearHover();
                return;
            }

            Control target = HitTest(_form, clientPoint);
            string tweakId;
            Control mapped = FindMapped(target, out tweakId);
            if (mapped == null || string.IsNullOrEmpty(tweakId))
            {
                ClearHover();
                return;
            }

            // Смена «того же твика» (чекбокс <-> стрелка) не требует
            // повторного чтения реестра.
            if (string.Equals(_currentTweakId, tweakId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(_pendingTweakId, tweakId, StringComparison.OrdinalIgnoreCase))
            {
                _pendingScreenPoint = Cursor.Position;
                return;
            }

            // Сначала ждём, пока курсор задержится на твике: тогда быстрый
            // проход мышью не дёргает подсказку и не читает реестр зря.
            ClearHover();
            _pendingTweakId = tweakId;
            _pendingMapped = mapped;
            _pendingScreenPoint = Cursor.Position;
            _hoverTimer.Interval = HoverDelayMs;
            _hoverTimer.Start();
        }

        private static void OnHoverTimerTick(object sender, EventArgs e)
        {
            if (_hoverTimer != null)
            {
                _hoverTimer.Stop();
            }

            string tweakId = _pendingTweakId;
            Control mapped = _pendingMapped;
            Point screenPoint = _pendingScreenPoint;
            _pendingTweakId = null;
            _pendingMapped = null;

            if (!_enabled || string.IsNullOrEmpty(tweakId) || mapped == null
                || mapped.IsDisposed || _form == null || _form.IsDisposed)
            {
                return;
            }

            CachedTooltip cached;
            string text;
            bool fromCache = false;
            lock (CacheSync)
            {
                if (Cache.TryGetValue(tweakId, out cached) && cached.ExpiresUtc > DateTime.UtcNow)
                {
                    text = cached.Text;
                    fromCache = true;
                }
                else
                {
                    text = null;
                }
            }

            if (!fromCache)
            {
                text = BuildTooltip(mapped, tweakId);
                lock (CacheSync)
                {
                    Cache[tweakId] = new CachedTooltip
                    {
                        Text = text,
                        ExpiresUtc = DateTime.UtcNow.AddSeconds(CacheSeconds),
                    };
                }
            }

            if (string.IsNullOrEmpty(text))
            {
                _currentTweakId = null;
                AnimatedTip.Hide(TipOwner);
                return;
            }

            _currentTweakId = tweakId;
            AnimatedTip.Show(TipOwner, text, screenPoint, AutoHideMs);
        }

        private static void OnMouseLeave(object sender, EventArgs e)
        {
            if (_form == null)
            {
                return;
            }

            Point clientPoint = _form.PointToClient(Cursor.Position);
            if (!_form.ClientRectangle.Contains(clientPoint))
            {
                ClearHover();
            }
        }

        private static void ClearHover()
        {
            if (_hoverTimer != null)
            {
                _hoverTimer.Stop();
            }

            _pendingTweakId = null;
            _pendingMapped = null;
            _currentTweakId = null;
            AnimatedTip.Hide(TipOwner);
        }

        private static Control FindMapped(Control target, out string tweakId)
        {
            tweakId = null;
            Control mapped = target;
            while (mapped != null)
            {
                lock (MapSync)
                {
                    if (ControlToTweak.TryGetValue(mapped.Name, out tweakId))
                    {
                        return mapped;
                    }
                }

                mapped = mapped.Parent;
            }

            return null;
        }

        private static Control HitTest(Control parent, Point pointInParent)
        {
            Control child = parent.GetChildAtPoint(pointInParent, GetChildAtPointSkip.Invisible);
            if (child == null || child == parent)
            {
                return parent;
            }

            Point childPoint = child.PointToClient(parent.PointToScreen(pointInParent));
            return HitTest(child, childPoint);
        }

        private static string BuildTooltip(Control mapped, string tweakId)
        {
            if (mapped == null || string.IsNullOrEmpty(tweakId))
            {
                return null;
            }

            TweakStateStore store = AppServices.Tweaks;
            if (!store.IsApplied(tweakId))
            {
                return null;
            }

            TweakBackup backup = store.LoadBackup(tweakId);
            string title = mapped is CheckBox && !string.IsNullOrEmpty(mapped.Text)
                ? mapped.Text
                : tweakId;

            var builder = new StringBuilder();
            builder.Append(title).Append(" (").Append(tweakId).AppendLine(")");

            string appliedAt = backup != null && !string.IsNullOrEmpty(backup.AppliedAt)
                ? backup.AppliedAt
                : store.GetAppliedAt(tweakId);

            DateTimeOffset when;
            if (!string.IsNullOrEmpty(appliedAt) &&
                DateTimeOffset.TryParse(appliedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out when))
            {
                builder.AppendLine("Применён: " + when.LocalDateTime.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture));
            }
            else if (!string.IsNullOrEmpty(appliedAt))
            {
                builder.AppendLine("Применён: " + appliedAt);
            }

            if (!TweakStateStore.SupportsBackup(tweakId))
            {
                // Очистки/сжатие/DISM: показываем только время применения.
                return builder.ToString().TrimEnd();
            }

            if (backup == null || !backup.HasData)
            {
                builder.AppendLine();
                builder.Append("Бэкап не сохранён: твик применён до перехода на новый формат.");
                return builder.ToString();
            }

            builder.AppendLine();

            int shown = 0;
            if (backup.RegistryValues != null)
            {
                foreach (RegistryBackupValue value in backup.RegistryValues)
                {
                    if (shown >= MaxRegistryValues)
                    {
                        break;
                    }

                    RegistryValueSnapshot snapshot = value.ToSnapshot();
                    builder.AppendLine("Путь: " + FormatPath(snapshot.Hive, snapshot.KeyPath, snapshot.Name));
                    builder.AppendLine("  Было: " + (snapshot.Exists ? RegistryValueSnapshot.Describe(snapshot.Data) : "<отсутствовало>"));

                    RegistryValueSnapshot current = AppServices.Registry.ReadValue(snapshot.Hive, snapshot.KeyPath, snapshot.Name);
                    builder.AppendLine("  Стало: " + (current.Exists ? RegistryValueSnapshot.Describe(current.Data) : "<удалено>"));
                    builder.AppendLine();
                    shown++;
                }
            }

            int exportShown = 0;
            if (backup.RegistryExports != null)
            {
                foreach (RegistryExportEntry export in backup.RegistryExports)
                {
                    if (exportShown >= MaxExportValues)
                    {
                        break;
                    }

                    if (!export.Existed)
                    {
                        continue;
                    }

                    AppendExportValues(builder, export, ref exportShown);
                }
            }

            int filesShown = 0;
            if (backup.Files != null)
            {
                foreach (FileBackupEntry file in backup.Files)
                {
                    if (filesShown >= MaxFiles)
                    {
                        break;
                    }

                    builder.AppendLine("Файл: " + file.OriginalPath);
                    builder.AppendLine("  Было: " + (file.Existed ? "сохранена копия" : "<файла не было>"));
                    builder.AppendLine("  Стало: " + (File.Exists(file.OriginalPath) ? "файл на месте" : "<удалён>"));
                    builder.AppendLine();
                    filesShown++;
                }
            }

            if (backup.Directories != null && backup.Directories.Count > 0)
            {
                foreach (DirectoryBackupEntry directory in backup.Directories)
                {
                    builder.AppendLine("Каталог: " + directory.Path);
                    builder.AppendLine("  Было: " + (directory.Existed ? "существовал" : "<каталога не было>"));
                    builder.AppendLine();
                    break;
                }
            }

            int totalValues = backup.RegistryValues != null ? backup.RegistryValues.Count : 0;
            if (totalValues > shown)
            {
                builder.AppendLine("… ещё значений: " + (totalValues - shown));
            }

            return builder.ToString().TrimEnd();
        }

        private static void AppendExportValues(StringBuilder builder, RegistryExportEntry export, ref int shown)
        {
            if (string.IsNullOrEmpty(export.ExportPath) || !File.Exists(export.ExportPath))
            {
                return;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(export.ExportPath);
            }
            catch
            {
                return;
            }

            string section = null;
            int added = 0;
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    section = line.Substring(1, line.Length - 2).TrimStart('-');
                    continue;
                }

                if (section == null || added >= 2 || line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal))
                {
                    continue;
                }

                int equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                string name = line.Substring(0, equals).Trim().Trim('"');
                string oldValue = line.Substring(equals + 1).Trim();
                if (name == "@")
                {
                    name = string.Empty;
                }

                string keyPath = StripHive(section, export.Hive);

                builder.AppendLine("Путь: " + section + "\\" + (name.Length == 0 ? "(default)" : name));
                builder.AppendLine("  Было: " + FormatRegValue(oldValue));

                RegistryHive hive;
                if (Enum.TryParse(export.Hive, true, out hive))
                {
                    RegistryValueSnapshot current = AppServices.Registry.ReadValue(hive, keyPath, name);
                    builder.AppendLine("  Стало: " + (current.Exists ? RegistryValueSnapshot.Describe(current.Data) : "<удалено>"));
                }

                builder.AppendLine();
                added++;
                shown++;
            }
        }

        private static string StripHive(string section, string hive)
        {
            string prefix = hive == null ? string.Empty : HivePrefix(hive);
            if (!string.IsNullOrEmpty(prefix) && section.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return section.Substring(prefix.Length + 1);
            }

            int slash = section.IndexOf('\\');
            return slash < 0 ? section : section.Substring(slash + 1);
        }

        private static string HivePrefix(string hiveName)
        {
            RegistryHive hive;
            if (!Enum.TryParse(hiveName, true, out hive))
            {
                return string.Empty;
            }

            switch (hive)
            {
                case RegistryHive.CurrentUser: return "HKEY_CURRENT_USER";
                case RegistryHive.ClassesRoot: return "HKEY_CLASSES_ROOT";
                case RegistryHive.Users: return "HKEY_USERS";
                case RegistryHive.CurrentConfig: return "HKEY_CURRENT_CONFIG";
                default: return "HKEY_LOCAL_MACHINE";
            }
        }

        private static string FormatRegValue(string raw)
        {
            if (raw.StartsWith("\"", StringComparison.Ordinal))
            {
                return raw;
            }

            if (raw.StartsWith("dword:", StringComparison.OrdinalIgnoreCase))
            {
                int value;
                if (int.TryParse(raw.Substring(6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
                {
                    return value.ToString(CultureInfo.InvariantCulture) + " (DWORD)";
                }
            }

            if (raw.StartsWith("hex:", StringComparison.OrdinalIgnoreCase))
            {
                return "двоичные данные";
            }

            return raw;
        }

        private static string FormatPath(RegistryHive hive, string keyPath, string name)
        {
            string path = ShortHive(hive) + "\\" + keyPath;
            if (string.IsNullOrEmpty(name))
            {
                return path + " (default)";
            }

            return path + "\\" + name;
        }

        private static string ShortHive(RegistryHive hive)
        {
            switch (hive)
            {
                case RegistryHive.LocalMachine: return "HKLM";
                case RegistryHive.CurrentUser: return "HKCU";
                case RegistryHive.ClassesRoot: return "HKCR";
                case RegistryHive.Users: return "HKU";
                case RegistryHive.CurrentConfig: return "HKCC";
                default: return hive.ToString();
            }
        }
    }
}
