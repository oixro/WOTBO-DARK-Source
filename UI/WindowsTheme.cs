using System;
using Microsoft.Win32;

namespace WOTBO.UI
{
    /// <summary>Определение светлой/тёмной темы Windows для режима «Автоматически».</summary>
    internal static class WindowsTheme
    {
        private const string PersonalizeKey =
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        private const string AppsUseLightThemeValue = "AppsUseLightTheme";
        private const string SystemUsesLightThemeValue = "SystemUsesLightTheme";

        /// <summary>
        /// true — в Windows включена светлая тема. Сначала смотрим системную
        /// тему (панель задач/меню «Пуск» — то, что пользователь видит как
        /// тему Windows), затем тему приложений; если параметров нет —
        /// считаем светлой (вариант Windows по умолчанию).
        /// </summary>
        public static bool IsLight()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
                {
                    if (key != null)
                    {
                        bool? system = ReadBool(key, SystemUsesLightThemeValue);
                        if (system.HasValue)
                        {
                            return system.Value;
                        }

                        bool? apps = ReadBool(key, AppsUseLightThemeValue);
                        if (apps.HasValue)
                        {
                            return apps.Value;
                        }
                    }
                }
            }
            catch
            {
            }

            return true;
        }

        private static bool? ReadBool(RegistryKey key, string name)
        {
            object value = key.GetValue(name);
            if (value == null)
            {
                return null;
            }

            int number;
            if (Services.Registry.RegistryValueConvert.TryToInt32(value, out number))
            {
                return number != 0;
            }

            return null;
        }
    }
}
