using System;
using Microsoft.Win32;
using WOTBO.Services.Processes;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Отключает виртуализацию безопасности (VBS/HVCI) и запуск гипервизора.
    ///
    /// VBS резервирует память и даёт накладные расходы, но это защита уровня
    /// ядра. Гипервизор нужен Hyper-V, WSL2, Docker, песочнице и эмуляторам.
    /// Твик предупреждает об этом, сохраняет исходный режим BCD и возвращает
    /// ровно его при откате.
    /// </summary>
    public sealed class VbsTweak : TweakBase
    {
        private const string LogName = "Tweak:main.vbs";
        private const string DeviceGuard = @"SYSTEM\CurrentControlSet\Control\DeviceGuard";
        private const string Hvci = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";
        private const string VbsValue = "EnableVirtualizationBasedSecurity";
        private const string HvciValue = "Enabled";
        private const string MarkerValue = "vbs.hypervisorlaunchtype";
        private const string AbsentMarker = "<absent>";
        private const string UntouchedMarker = "<unchanged>";
        private const int BcdTimeout = 8000;

        public override string Id
        {
            get { return "main.vbs"; }
        }

        public override string Category
        {
            get { return "Main"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            if (!RegistryOff(context))
            {
                return TweakState.NotApplied;
            }

            // If VBS/HVCI were already disabled before applying, WOTBO only
            // wrote the registry values and did not touch hypervisorlaunchtype.
            if (context.Store.IsApplied(Id) && !TweakTouchedBcd(context))
            {
                return TweakState.Applied;
            }

            string launchType;
            bool present;
            if (!TryReadLaunchType(context, out launchType, out present))
            {
                // bcdedit не ответил: не выдаём твик за применённый.
                return TweakState.NotApplied;
            }

            bool bcdOff = present
                && string.Equals(launchType, "Off", StringComparison.OrdinalIgnoreCase);
            if (bcdOff)
            {
                return TweakState.Applied;
            }

            // If WOTBO already saved a backup, the BCD value could have been
            // reset (for example by Windows or another tool). Keep reporting
            // the tweak as applied so the backup is not deleted and the user
            // can still roll back the registry part.
            if (context.Store.IsApplied(Id))
            {
                context.Log.Warn(
                    LogName,
                    "в BCD не найден hypervisorlaunchtype Off, но бэкап WOTBO есть — разрешаем откат");
                return TweakState.Applied;
            }

            return TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            RegistryValueSnapshot vbsBefore = context.Registry.ReadValue(
                RegistryHive.LocalMachine, DeviceGuard, VbsValue);
            RegistryValueSnapshot hvciBefore = context.Registry.ReadValue(
                RegistryHive.LocalMachine, Hvci, HvciValue);

            bool securityActive = IsSecurityActive(vbsBefore) || IsSecurityActive(hvciBefore);

            string original = null;
            bool present = false;
            if (securityActive && !TryReadLaunchType(context, out original, out present))
            {
                throw new TweakApplyException(
                    "Не удалось прочитать режим запуска гипервизора (bcdedit).\n\n" +
                    "Запустите WOTBO от администратора и повторите попытку.");
            }

            context.BackupRegistryKey(RegistryHive.LocalMachine, DeviceGuard);
            context.BackupRegistryKey(RegistryHive.LocalMachine, Hvci);

            // Исходный режим BCD храним в HKCU: TweakScope вернёт это значение
            // вместе с остальным бэкапом, а Rollback прочитает его до отката.
            // Если VBS/HVCI уже выключены, BCD не трогаем и помечаем это
            // отдельным значением, чтобы откат не менял hypervisorlaunchtype.
            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.AppRoot,
                MarkerValue,
                securityActive ? (present ? original : AbsentMarker) : UntouchedMarker,
                RegistryValueKind.String);

            try
            {
                if (securityActive)
                {
                    SetLaunchType(context, "Off");
                }

                context.Registry.WriteValue(
                    RegistryHive.LocalMachine, DeviceGuard, VbsValue, 0, RegistryValueKind.DWord);
                context.Registry.WriteValue(
                    RegistryHive.LocalMachine, Hvci, HvciValue, 0, RegistryValueKind.DWord);
            }
            catch
            {
                // Частичное применение не оставляем: возвращаем реестр и BCD.
                RestoreValue(context, RegistryHive.LocalMachine, DeviceGuard, vbsBefore);
                RestoreValue(context, RegistryHive.LocalMachine, Hvci, hvciBefore);
                if (securityActive)
                {
                    TryRestoreLaunchType(context, present, original);
                }

                DeleteMarker(context);
                throw;
            }

            if (securityActive)
            {
                context.Log.Info(LogName, "VBS/HVCI и запуск гипервизора отключены");
            }
            else
            {
                context.Log.Info(LogName, "VBS/HVCI уже выключены; запуск гипервизора не изменялся");
            }
        }

        public override void Rollback(TweakContext context)
        {
            object markerValue = context.Registry.GetValue(
                RegistryHive.CurrentUser, RegistryPaths.AppRoot, MarkerValue);

            string marker = Convert.ToString(markerValue) ?? string.Empty;
            bool present;
            string original;

            if (string.Equals(marker, UntouchedMarker, StringComparison.Ordinal))
            {
                context.Log.Info(LogName, "запуск гипервизора не изменялся — оставляем как есть");
                return;
            }

            if (marker.Length == 0)
            {
                // Старая версия твика не сохраняла BCD. Возвращаем штатный Auto.
                present = true;
                original = "Auto";
            }
            else if (string.Equals(marker, AbsentMarker, StringComparison.Ordinal))
            {
                present = false;
                original = null;
            }
            else
            {
                present = true;
                original = marker;
            }

            TryRestoreLaunchType(context, present, original);
        }

        private static bool IsSecurityActive(RegistryValueSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.Exists)
            {
                return false;
            }

            int value;
            return RegistryValueConvert.TryToInt32(snapshot.Data, out value) && value != 0;
        }

        private static bool TweakTouchedBcd(TweakContext context)
        {
            object marker = context.Registry.GetValue(
                RegistryHive.CurrentUser, RegistryPaths.AppRoot, MarkerValue);
            string text = Convert.ToString(marker) ?? string.Empty;
            return !string.Equals(text, UntouchedMarker, StringComparison.Ordinal);
        }

        private static bool RegistryOff(TweakContext context)
        {
            object vbs = context.Registry.GetValue(
                RegistryHive.LocalMachine, DeviceGuard, VbsValue);
            object hvci = context.Registry.GetValue(
                RegistryHive.LocalMachine, Hvci, HvciValue);

            int vbsNumber;
            int hvciNumber;
            return RegistryValueConvert.TryToInt32(vbs, out vbsNumber) && vbsNumber == 0
                && RegistryValueConvert.TryToInt32(hvci, out hvciNumber) && hvciNumber == 0;
        }

        /// <summary>Читает hypervisorlaunchtype из BCD текущей загрузки.</summary>
        private static bool TryReadLaunchType(
            TweakContext context,
            out string value,
            out bool present)
        {
            value = null;
            present = false;

            ProcessOutput output = RunBcd(context, "/enum {current}");
            if (!output.Ok)
            {
                context.Log.Warn(
                    LogName,
                    "bcdedit /enum завершился с кодом " + output.ExitCode + ": " + output.Text.Trim());
                return false;
            }

            foreach (string line in output.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                const string key = "hypervisorlaunchtype";
                int index = line.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                {
                    continue;
                }

                string rest = line.Substring(index + key.Length).Trim();
                if (rest.Length == 0)
                {
                    continue;
                }

                string[] tokens = rest.Split(
                    new[] { ' ', '\t' },
                    StringSplitOptions.RemoveEmptyEntries);

                value = tokens[tokens.Length - 1];
                present = true;
                return true;
            }

            // Строки нет: значение не задано, Windows использует Auto.
            return true;
        }

        /// <summary>Снимок hypervisorlaunchtype до операции DISM.</summary>
        public sealed class LaunchTypeState
        {
            public bool Present { get; set; }
            public string Value { get; set; }
        }

        /// <summary>
        /// Запомнить текущее значение hypervisorlaunchtype перед DISM:
        /// DISM при изменении компонентов Windows может удалить его из BCD.
        /// </summary>
        public static LaunchTypeState CaptureLaunchType(TweakContext context)
        {
            if (context == null)
            {
                return null;
            }

            string value;
            bool present;
            if (!TryReadLaunchType(context, out value, out present))
            {
                return null;
            }

            return new LaunchTypeState { Present = present, Value = value };
        }

        /// <summary>
        /// Вернуть hypervisorlaunchtype после DISM. Если VBS-твик всё ещё
        /// применён WOTBO — снова Off; иначе восстанавливаем снимок до DISM.
        /// </summary>
        public static void RestoreLaunchTypeAfterDism(TweakContext context, LaunchTypeState before)
        {
            if (context == null)
            {
                return;
            }

            try
            {
                if (context.Store.IsApplied("main.vbs")
                    && RegistryOff(context)
                    && TweakTouchedBcd(context))
                {
                    SetLaunchType(context, "Off");
                    context.Log.Info(LogName, "hypervisorlaunchtype Off возвращён после DISM");
                    return;
                }

                if (before == null)
                {
                    return;
                }

                if (before.Present)
                {
                    SetLaunchType(context, NormalizeLaunchType(before.Value));
                    context.Log.Info(LogName, "режим гипервизора восстановлен после DISM: " + NormalizeLaunchType(before.Value));
                }
                else
                {
                    DeleteLaunchType(context);
                    context.Log.Info(LogName, "hypervisorlaunchtype удалён после DISM (как было до операции)");
                }
            }
            catch (Exception exception)
            {
                context.Log.Error(LogName, "не удалось вернуть настройку запуска гипервизора после DISM", exception);
                throw new TweakApplyException(
                    "DISM сбросил настройку запуска гипервизора, и WOTBO не смог вернуть её обратно.\n\n"
                    + exception.Message, exception);
            }
        }

        private static void SetLaunchType(TweakContext context, string value)
        {
            ProcessOutput output = RunBcd(context, "/set hypervisorlaunchtype " + value);
            if (!output.Ok)
            {
                throw new TweakApplyException(
                    "bcdedit не смог изменить режим гипервизора.\n\n" +
                    "Код " + output.ExitCode + ". " + output.Text.Trim());
            }
        }

        private static void DeleteLaunchType(TweakContext context)
        {
            ProcessOutput output = RunBcd(context, "/deletevalue hypervisorlaunchtype");
            if (output.Ok)
            {
                return;
            }

            // bcdedit возвращает код 1 «Element not found», если значения уже
            // нет. Это нормальная ситуация при восстановлении снимка «<не
            // задан>» после DISM или откате: удалять нечего — не считаем ошибкой.
            string current;
            bool present;
            if (TryReadLaunchType(context, out current, out present) && !present)
            {
                context.Log.Debug(LogName, "hypervisorlaunchtype уже отсутствует — удаление не требуется");
                return;
            }

            throw new TweakApplyException(
                "bcdedit не смог удалить настройку гипервизора.\n\n" +
                "Код " + output.ExitCode + ". " + output.Text.Trim());
        }

        private static ProcessOutput RunBcd(TweakContext context, string arguments)
        {
            return context.Processes
                .RunAsync("bcdedit.exe", arguments, BcdTimeout, null)
                .GetAwaiter()
                .GetResult();
        }

        private static void TryRestoreLaunchType(
            TweakContext context,
            bool present,
            string original)
        {
            try
            {
                if (present)
                {
                    SetLaunchType(context, NormalizeLaunchType(original));
                }
                else
                {
                    DeleteLaunchType(context);
                }

                context.Log.Info(
                    LogName,
                    "режим гипервизора восстановлен: " + (present ? NormalizeLaunchType(original) : "<не задан>"));
            }
            catch (Exception exception)
            {
                context.Log.Error(LogName, "не удалось восстановить режим гипервизора", exception);
            }
        }

        private static string NormalizeLaunchType(string value)
        {
            if (string.Equals(value, "Off", StringComparison.OrdinalIgnoreCase))
            {
                return "Off";
            }

            return "Auto";
        }

        private static void RestoreValue(
            TweakContext context,
            RegistryHive hive,
            string keyPath,
            RegistryValueSnapshot snapshot)
        {
            try
            {
                if (snapshot.Exists)
                {
                    context.Registry.WriteValue(
                        hive, keyPath, snapshot.Name, snapshot.Data, snapshot.Kind.Value);
                }
                else
                {
                    context.Registry.DeleteValue(hive, keyPath, snapshot.Name);
                }
            }
            catch (Exception exception)
            {
                context.Log.Error(LogName, "не удалось вернуть " + snapshot.FullPath, exception);
            }
        }

        private static void DeleteMarker(TweakContext context)
        {
            try
            {
                context.Registry.DeleteValue(
                    RegistryHive.CurrentUser, RegistryPaths.AppRoot, MarkerValue);
            }
            catch
            {
            }
        }
    }
}
