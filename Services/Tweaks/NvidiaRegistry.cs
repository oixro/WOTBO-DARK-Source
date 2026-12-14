using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Поиск веток NVIDIA-адаптеров в классе дисплеев. На гибридных
    /// Intel + NVIDIA адаптер NVIDIA часто лежит не в 0000, а в 0001/0002,
    /// поэтому путь выбирается по DriverDesc/ProviderName.
    /// </summary>
    internal static class NvidiaRegistry
    {
        public const string DisplayClass =
            @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Шаблон пути, где {adapter} заменяется на конкретный 000N.</summary>
        public const string AdapterTemplate = DisplayClass + @"\{adapter}";

        public static string[] AdapterPaths(TweakContext context)
        {
            var result = new List<string>();
            if (context == null || context.Registry == null)
            {
                return result.ToArray();
            }

            IReadOnlyList<string> subKeys = context.Registry.GetSubKeyNames(
                RegistryHive.LocalMachine,
                DisplayClass);

            foreach (string subKey in subKeys)
            {
                // Только числовые ветки экземпляров (0000, 0001, ...).
                bool numeric = subKey.Length == 4;
                if (numeric)
                {
                    foreach (char c in subKey)
                    {
                        if (!char.IsDigit(c))
                        {
                            numeric = false;
                            break;
                        }
                    }
                }

                if (!numeric)
                {
                    continue;
                }

                string path = DisplayClass + "\\" + subKey;
                if (IsNvidiaAdapter(context, path))
                {
                    result.Add(path);
                }
            }

            return result.ToArray();
        }

        private static bool IsNvidiaAdapter(TweakContext context, string path)
        {
            foreach (string valueName in new[] { "DriverDesc", "ProviderName", "MatchingDeviceId" })
            {
                object value = context.Registry.GetValue(
                    RegistryHive.LocalMachine,
                    path,
                    valueName);

                string text = Convert.ToString(value);
                if (!string.IsNullOrEmpty(text) &&
                    text.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
