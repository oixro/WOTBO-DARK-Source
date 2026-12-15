using System;
using Microsoft.Win32;

namespace WOTBO.App
{
    /// <summary>
    /// Пользовательские настройки, не привязанные к конкретному твику.
    /// Хранятся в <c>HKCU\Software\oixro\wotbo</c>.
    /// </summary>
    public static class AppSettings
    {
        private const string RootPath = WOTBO.Services.Registry.RegistryPaths.AppRoot;

        /// <summary>
        /// Анимация переключения разделов WOTBO. По умолчанию включена.
        /// Это обычная настройка, а не твик Windows.
        /// </summary>
        public static bool AnimationsEnabled
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.AnimationsEnabled);

                return value == null || Convert.ToInt32(value) == 1;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.AnimationsEnabled,
                    value ? 1 : 0);
            }
        }

        /// <summary>
        /// Показывать подсказки при наведении на твики (описания).
        /// По умолчанию включено — так было всегда.
        /// </summary>
        public static bool TooltipsEnabled
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.Tooltips);

                return value == null || Convert.ToInt32(value) == 1;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.Tooltips,
                    value ? 1 : 0);
            }
        }

        /// <summary>
        /// Высота окна в единицах 96 DPI. 0 — размер по умолчанию.
        /// Ширина фиксирована, поэтому храним только высоту.
        /// </summary>
        public static int WindowHeight
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.WindowHeight);

                int height;
                return value != null && int.TryParse(Convert.ToString(value), out height) && height > 0
                    ? height
                    : 0;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.WindowHeight,
                    Math.Max(0, value));
            }
        }

        /// <summary>
        /// Пользователь переключился на beta-канал (обновление из master).
        /// По умолчанию выключено.
        /// </summary>
        public static bool BetaChannel
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.BetaChannel);

                return value != null && Convert.ToInt32(value) == 1;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.BetaChannel,
                    value ? 1 : 0);
            }
        }

        /// <summary>
        /// Показывать подсказки о применённых твиках. По умолчанию выключено.
        /// </summary>
        public static bool TweakTooltipsEnabled
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.TweakTooltips);

                return value != null && Convert.ToInt32(value) == 1;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.TweakTooltips,
                    value ? 1 : 0);
            }
        }

        /// <summary>
        /// Максимальный размер wotbo.log в мегабайтах. При достижении лимита
        /// старые записи удаляются с начала файла. По умолчанию 5 МБ.
        /// </summary>
        public static int LogMaxMb
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.LogMaxMb);

                int mb;
                if (value == null || !int.TryParse(Convert.ToString(value), out mb))
                {
                    return DefaultLogMaxMb;
                }

                return Math.Max(MinLogMaxMb, Math.Min(MaxLogMaxMb, mb));
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.LogMaxMb,
                    Math.Max(MinLogMaxMb, Math.Min(MaxLogMaxMb, value)));
            }
        }

        public const int MinLogMaxMb = 1;
        public const int MaxLogMaxMb = 50;
        public const int DefaultLogMaxMb = 5;

        /// <summary>Имя раздела, открытого последним. Пусто — стартовый экран.</summary>
        public static string LastTab
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.LastTab);

                return value == null ? string.Empty : Convert.ToString(value) ?? string.Empty;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.LastTab,
                    value ?? string.Empty);
            }
        }

        /// <summary>
        /// Запоминать последнюю открытую вкладку и возвращаться в неё при
        /// запуске. По умолчанию включено.
        /// </summary>
        public static bool RememberLastTab
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.RememberLastTab);

                return value == null || Convert.ToInt32(value) == 1;
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.RememberLastTab,
                    value ? 1 : 0);
            }
        }

        /// <summary>
        /// Масштаб интерфейса в процентах: 100, 110, 125 или 150.
        /// Применяется при следующем запуске.
        /// </summary>
        public static int UiScalePercent
        {
            get
            {
                object value = AppServices.Registry.GetValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.UiScale);

                int percent;
                if (value == null || !int.TryParse(Convert.ToString(value), out percent))
                {
                    return DefaultUiScalePercent;
                }

                return NormalizeUiScale(percent);
            }
            set
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.CurrentUser,
                    RootPath,
                    WOTBO.Services.Registry.RegistryPaths.UiScale,
                    NormalizeUiScale(value));
            }
        }

        public static readonly int[] UiScaleChoices = { 100, 110, 125, 150 };
        public const int DefaultUiScalePercent = 100;

        /// <summary>Ближайший допустимый масштаб из списка.</summary>
        public static int NormalizeUiScale(int percent)
        {
            int best = UiScaleChoices[0];
            int bestDelta = Math.Abs(percent - best);
            for (int i = 1; i < UiScaleChoices.Length; i++)
            {
                int delta = Math.Abs(percent - UiScaleChoices[i]);
                if (delta < bestDelta)
                {
                    best = UiScaleChoices[i];
                    bestDelta = delta;
                }
            }

            return best;
        }
    }
}
