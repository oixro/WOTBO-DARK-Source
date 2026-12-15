using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;
using WOTBO.Services.Processes;
using Win32Registry = Microsoft.Win32.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Схема питания (U)_Shingeki_no_Windows_8.0.
    ///
    /// Ветка PowerSchemes защищена, поэтому .reg импортируется одноразовой
    /// задачей от SYSTEM. Бэкап фиксирует отсутствие/состояние ветки схемы
    /// (целиком), а также прежнюю активную схему в Extra. Откат возвращает
    /// прежнюю схему, удаляет импортированную и проверяет результат.
    /// </summary>
    public sealed class PowerSchemeTweak : TweakBase
    {
        private const string LogName = "Tweak:main.powerscheme";
        private const string SchemeGuid = "f11ccd69-bf9c-459c-9114-66ebd91073e8";
        private const string PreviousName = "previousScheme";
        private const string PowerSchemes = @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes";
        private const string SchemeKey = PowerSchemes + @"\" + SchemeGuid;
        private const string RestoreSchemeGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
        private const string SchemeName = "Shingeki_no_Windows";
        private const string HelperTask = @"\WOTBO\PowerSchemeHelper";

        private const int ProcessTimeoutMs = 30000;

        public override string Id
        {
            get { return "main.powerscheme"; }
        }

        public override string Category
        {
            get { return "Main"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            string active = ActiveSchemeFromRegistry(context);
            if (!string.IsNullOrEmpty(active))
            {
                if (string.Equals(active, SchemeGuid, StringComparison.OrdinalIgnoreCase))
                {
                    return TweakState.Applied;
                }

                string name = SchemeNameOf(context, active);
                if (name != null && name.IndexOf(SchemeName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return TweakState.Applied;
                }
            }

            string output = GetActiveSchemeOutput(context);
            string fromPowerCfg = GuidOf(output);

            if (string.Equals(fromPowerCfg, SchemeGuid, StringComparison.OrdinalIgnoreCase))
            {
                return TweakState.Applied;
            }

            if (!string.IsNullOrEmpty(output)
                && output.IndexOf(SchemeName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return TweakState.Applied;
            }

            return TweakState.NotApplied;
        }

        private static string ActiveSchemeFromRegistry(TweakContext context)
        {
            try
            {
                object value = context.Registry.GetValue(
                    RegistryHive.LocalMachine,
                    PowerSchemes,
                    "ActivePowerScheme");

                return value == null ? null : Convert.ToString(value).Trim();
            }
            catch
            {
                return null;
            }
        }

        private static string SchemeNameOf(TweakContext context, string guid)
        {
            try
            {
                object value = context.Registry.GetValue(
                    RegistryHive.LocalMachine,
                    SchemeKeyOf(guid),
                    "FriendlyName");

                return value == null ? null : Convert.ToString(value);
            }
            catch
            {
                return null;
            }
        }

        public override void Apply(TweakContext context)
        {
            string previous = GetActiveScheme(context);
            if (string.IsNullOrEmpty(previous) || string.Equals(previous, SchemeGuid, StringComparison.OrdinalIgnoreCase))
            {
                // Схема уже активна (повторное применение после старой версии):
                // не сохраняем её саму как «прежнюю», иначе откат не сможет
                // удалить активную схему.
                string saved = context.Store.ReadExtra(Id, PreviousName) as string;
                previous = !string.IsNullOrEmpty(saved)
                    && !string.Equals(saved, SchemeGuid, StringComparison.OrdinalIgnoreCase)
                    ? saved
                    : RestoreSchemeGuid;
                context.Log.Warn(LogName, "прежняя схема не определена — откат вернёт сбалансированную");
            }

            context.Store.WriteExtra(Id, PreviousName, previous);

            string path = Path.Combine(context.Workspace.Root, "scheme_shingeki.reg");
            if (!WriteSchemeFile(path, context))
            {
                throw new TweakApplyException(
                    "Не удалось извлечь встроенный файл схемы питания (scheme_shingeki.reg).");
            }

            // Для новой установки ветки схемы нет — экспорт зафиксирует это,
            // и откат удалит созданную ветку. Если схема уже была (старая
            // версия WOTBO), не экспортируем её как «пользовательскую»:
            // откат всё равно должен удалить схему WOTBO, а не вернуть её.
            if (!RegistryKeyExists(context))
            {
                context.BackupRegistryKey(RegistryHive.LocalMachine, SchemeKey);
            }
            else
            {
                context.Log.Info(LogName, "ветка схемы уже существует (старая установка) — экспорт ветки пропущен");
            }

            try
            {
                if (!RunAsSystem(context, "regedit.exe /s \"" + path + "\""))
                {
                    throw new TweakApplyException(
                        "Не удалось импортировать схему питания от SYSTEM (regedit).");
                }

                if (!WaitForKey(context, false))
                {
                    throw new TweakApplyException(
                        "Схема питания не появилась в реестре после импорта.");
                }

                SetActiveOrThrow(context, SchemeGuid);
            }
            catch
            {
                // Частичное применение не оставляем: возвращаем прежнюю схему
                // и убираем импортированную.
                try
                {
                    RestorePreviousAndDelete(context, previous);
                }
                catch (Exception cleanup)
                {
                    context.Log.Error(LogName, "не удалось отменить частичное применение схемы", cleanup);
                }

                throw;
            }
        }

        public override void Rollback(TweakContext context)
        {
            string previous = context.Store.ReadExtra(Id, PreviousName) as string;
            if (string.Equals(previous, SchemeGuid, StringComparison.OrdinalIgnoreCase))
            {
                previous = null;
            }

            if (!TrySetActive(context, previous))
            {
                if (!TrySetActive(context, RestoreSchemeGuid))
                {
                    throw new TweakApplyException(
                        "Не удалось вернуть прежнюю схему питания (powercfg -setactive).");
                }
            }

            DeleteImportedScheme(context);
        }

        private static void RestorePreviousAndDelete(TweakContext context, string previous)
        {
            if (!TrySetActive(context, previous))
            {
                TrySetActive(context, RestoreSchemeGuid);
            }

            if (SchemeExists(context) || RegistryKeyExists(context))
            {
                DeleteImportedScheme(context);
            }
        }

        private static void DeleteImportedScheme(TweakContext context)
        {
            // Активную схему powercfg -delete не удаляет: сначала уходим
            // на другую схему.
            if (IsActive(context, SchemeGuid))
            {
                if (!TrySetActive(context, RestoreSchemeGuid))
                {
                    throw new TweakApplyException(
                        "Не удалось переключиться со схемы WOTBO перед её удалением.");
                }
            }

            if (SchemeExists(context))
            {
                ProcessOutput delete = RunPowercfg(context, "-delete " + SchemeGuid);
                if (delete.ExitCode != 0)
                {
                    context.Log.Warn(LogName, "powercfg -delete завершился с кодом " + delete.ExitCode + ": " + delete.Text);
                }
            }

            if (RegistryKeyExists(context))
            {
                if (!RunAsSystem(context, "reg.exe delete \"HKLM\\" + SchemeKey + "\" /f"))
                {
                    context.Log.Warn(LogName, "не удалось удалить ключ схемы от SYSTEM");
                }

                WaitForKey(context, true);
            }

            if (RegistryKeyExists(context))
            {
                throw new TweakApplyException(
                    "Импортированная схема питания осталась в реестре — откат не завершён.");
            }
        }

        /// <summary>
        /// Выполнить команду от SYSTEM через одноразовую задачу: ключи
        /// PowerSchemes недоступны даже администратору. Возвращает false,
        /// если задачу не удалось создать или запустить.
        /// </summary>
        private static bool RunAsSystem(TweakContext context, string command)
        {
            string runner = Path.Combine(context.Workspace.Root, "powerscheme-helper.cmd");

            try
            {
                Directory.CreateDirectory(context.Workspace.Root);
                File.WriteAllText(runner, "@echo off\r\n" + command + "\r\n");

                // Задача создаётся через XML, чтобы разрешить запуск от
                // батареи: обычный schtasks /create ставит
                // DisallowStartIfOnBatteries=true, и на ноутбуках/VM задача
                // остаётся в очереди и никогда не выполняется.
                string taskXml = Path.Combine(context.Workspace.Root, "powerscheme-task.xml");
                File.WriteAllText(taskXml, BuildTaskXml(runner), System.Text.Encoding.Unicode);

                ProcessOutput create = context.Processes
                    .RunAsync(
                        "schtasks.exe",
                        "/create /tn \"" + HelperTask + "\" /xml \"" + taskXml + "\" /f",
                        ProcessTimeoutMs,
                        null)
                    .GetAwaiter()
                    .GetResult();

                if (create.ExitCode != 0)
                {
                    context.Log.Error(
                        LogName,
                        "schtasks /create завершился с кодом " + create.ExitCode + ": " + create.Text,
                        null);
                    return false;
                }

                ProcessOutput run = context.Processes
                    .RunAsync(
                        "schtasks.exe",
                        "/run /tn \"" + HelperTask + "\"",
                        ProcessTimeoutMs,
                        null)
                    .GetAwaiter()
                    .GetResult();

                if (run.ExitCode != 0)
                {
                    context.Log.Error(
                        LogName,
                        "schtasks /run завершился с кодом " + run.ExitCode + ": " + run.Text,
                        null);
                    TryDeleteHelperTask(context);
                    return false;
                }

                return true;
            }
            catch (Exception exception)
            {
                context.Log.Error(LogName, "не удалось выполнить команду от SYSTEM", exception);
                TryDeleteHelperTask(context);
                return false;
            }
        }

        private static string BuildTaskXml(string runner)
        {
            string escaped = (runner ?? string.Empty)
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;");

            return
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.3\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <Principals>\r\n" +
                "    <Principal id=\"Author\">\r\n" +
                "      <UserId>S-1-5-18</UserId>\r\n" +
                "      <RunLevel>HighestAvailable</RunLevel>\r\n" +
                "    </Principal>\r\n" +
                "  </Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <IdleSettings>\r\n" +
                "      <Duration>PT10M</Duration>\r\n" +
                "      <WaitTimeout>PT1H</WaitTimeout>\r\n" +
                "      <StopOnIdleEnd>true</StopOnIdleEnd>\r\n" +
                "      <RestartOnIdle>false</RestartOnIdle>\r\n" +
                "    </IdleSettings>\r\n" +
                "    <UseUnifiedSchedulingEngine>true</UseUnifiedSchedulingEngine>\r\n" +
                "  </Settings>\r\n" +
                "  <Triggers />\r\n" +
                "  <Actions Context=\"Author\">\r\n" +
                "    <Exec>\r\n" +
                "      <Command>cmd.exe</Command>\r\n" +
                "      <Arguments>/c \"" + escaped + "\"</Arguments>\r\n" +
                "    </Exec>\r\n" +
                "  </Actions>\r\n" +
                "</Task>\r\n";
        }

        private static bool WaitForKey(TweakContext context, bool absent)
        {
            bool result = false;
            for (int i = 0; i < 75; i++)
            {
                bool exists = RegistryKeyExists(context);
                if (absent ? !exists : exists)
                {
                    result = true;
                    break;
                }

                Thread.Sleep(200);
            }

            TryDeleteHelperTask(context);
            return result;
        }

        private static void TryDeleteHelperTask(TweakContext context)
        {
            try
            {
                context.Processes
                    .RunAsync(
                        "schtasks.exe",
                        "/delete /tn \"" + HelperTask + "\" /f",
                        ProcessTimeoutMs,
                        null)
                    .GetAwaiter()
                    .GetResult();
            }
            catch
            {
            }
        }

        private static string SchemeKeyOf(string guid)
        {
            return PowerSchemes + @"\" + guid;
        }

        private static bool RegistryKeyExists(TweakContext context)
        {
            try
            {
                using (RegistryKey key = Win32Registry.LocalMachine.OpenSubKey(SchemeKey))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool WriteSchemeFile(string path, TweakContext context)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                if (WOTBO.App.EmbeddedPayload.Extract("scheme_shingeki.reg", path))
                {
                    return true;
                }

                context.Log.Warn(LogName, "встроенный .reg схемы не найден");
                return false;
            }
            catch (Exception exception)
            {
                context.Log.Error(LogName, "не удалось записать .reg схемы", exception);
                return false;
            }
        }

        private static bool TrySetActive(TweakContext context, string guid)
        {
            if (string.IsNullOrEmpty(guid) || !SchemeExists(context, guid))
            {
                return false;
            }

            ProcessOutput output = RunPowercfg(context, "-setactive " + guid);
            if (output.ExitCode != 0)
            {
                context.Log.Warn(LogName, "powercfg -setactive завершился с кодом " + output.ExitCode + ": " + output.Text);
                return false;
            }

            return IsActive(context, guid);
        }

        private static void SetActiveOrThrow(TweakContext context, string guid)
        {
            if (!SchemeExists(context, guid))
            {
                throw new TweakApplyException("Схема питания отсутствует в реестре: " + guid);
            }

            ProcessOutput output = RunPowercfg(context, "-setactive " + guid);
            if (output.ExitCode != 0 || !IsActive(context, guid))
            {
                throw new TweakApplyException(
                    "Не удалось активировать схему питания (код " + output.ExitCode + ").\n" +
                    output.Text);
            }
        }

        private static bool IsActive(TweakContext context, string guid)
        {
            return string.Equals(GetActiveScheme(context), guid, StringComparison.OrdinalIgnoreCase);
        }

        private static bool SchemeExists(TweakContext context)
        {
            return SchemeExists(context, SchemeGuid);
        }

        private static bool SchemeExists(TweakContext context, string guid)
        {
            try
            {
                using (RegistryKey key = Win32Registry.LocalMachine.OpenSubKey(SchemeKeyOf(guid)))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string GetActiveSchemeOutput(TweakContext context)
        {
            return context.Processes
                .ReadOutputAsync("powercfg.exe", "-getactivescheme")
                .GetAwaiter()
                .GetResult();
        }

        private static string GetActiveScheme(TweakContext context)
        {
            return GuidOf(GetActiveSchemeOutput(context));
        }

        /// <summary>Вывод powercfg локализован, поэтому ищем просто GUID.</summary>
        private static string GuidOf(string output)
        {
            Match match = Regex.Match(
                output ?? string.Empty,
                @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

            return match.Success ? match.Value : null;
        }

        private static ProcessOutput RunPowercfg(TweakContext context, string arguments)
        {
            ProcessOutput output = context.Processes
                .RunAsync("powercfg.exe", arguments, ProcessTimeoutMs, null)
                .GetAwaiter()
                .GetResult();

            if (!string.IsNullOrWhiteSpace(output.Text))
            {
                context.Log.Debug(LogName, output.Text.Trim());
            }

            return output;
        }
    }
}
