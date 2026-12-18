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

        /// <summary>
        /// true — в Windows включена светлая тема приложений. Если параметр
        /// недоступен, считаем тему светлой (вариант Windows по умолчанию).
        /// </summary>
        public static bool IsLight()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(AppsUseLightThemeValue);
                        if (value != null)
                        {
                            int number;
                            if (Services.Registry.RegistryValueConvert.TryToInt32(value, out number))
                            {
                                return number != 0;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return true;
        }
    }
}
