using System;
using WOTBO.App;

namespace WOTBO.UI
{
    public enum AppThemeMode
    {
        Dark = 0,
        Light = 1,
        Auto = 2,
    }

    /// <summary>
    /// Текущая тема WOTBO: тёмная, светлая «Дневной» или автоматически по
    /// теме Windows. Режим хранится в настройках пользователя и применяется
    /// ко всем окнам приложения.
    /// </summary>
    public static class AppTheme
    {
        private static readonly ThemePalette DarkPalette = ThemePalette.CreateDark();
        private static readonly ThemePalette LightPalette = ThemePalette.CreateLight();

        private static bool _initialized;
        private static AppThemeMode _mode = AppThemeMode.Dark;
        private static bool _light;
        private static ThemePalette _palette = DarkPalette;

        /// <summary>Режим темы или эффективная тема изменились.</summary>
        public static event EventHandler Changed;

        public static AppThemeMode Mode
        {
            get
            {
                EnsureInitialized();
                return _mode;
            }
        }

        internal static ThemePalette Palette
        {
            get
            {
                EnsureInitialized();
                return _palette;
            }
        }

        internal static ThemePalette DarkPaletteValue { get { return DarkPalette; } }

        internal static ThemePalette LightPaletteValue { get { return LightPalette; } }

        /// <summary>Фактически активна ли светлая палитра (для Auto — по Windows).</summary>
        public static bool IsLight
        {
            get
            {
                EnsureInitialized();
                return _light;
            }
        }

        public static AppThemeMode NextMode(AppThemeMode mode)
        {
            switch (mode)
            {
                case AppThemeMode.Light: return AppThemeMode.Auto;
                case AppThemeMode.Auto: return AppThemeMode.Dark;
                default: return AppThemeMode.Light;
            }
        }

        public static bool ResolveIsLight(AppThemeMode mode)
        {
            switch (mode)
            {
                case AppThemeMode.Light: return true;
                case AppThemeMode.Auto: return WindowsTheme.IsLight();
                default: return false;
            }
        }

        /// <summary>Прочитать сохранённую тему (один раз при старте).</summary>
        public static void Initialize()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// Перечитать тему из настроек без события Changed — для отдельного
        /// процесса журнала и проверки смены темы Windows в режиме «Авто».
        /// </summary>
        public static void Reload()
        {
            try
            {
                int stored = AppSettings.ThemeMode;
                AppThemeMode mode;
                if (stored == 1) mode = AppThemeMode.Light;
                else if (stored == 2) mode = AppThemeMode.Auto;
                else mode = AppThemeMode.Dark;

                _initialized = true;
                _mode = mode;
                _light = ResolveIsLight(mode);
                _palette = _light ? LightPalette : DarkPalette;
            }
            catch
            {
            }
        }

        private static void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            Reload();
        }

        public static void SetMode(AppThemeMode mode)
        {
            EnsureInitialized();
            AppThemeMode oldMode = _mode;
            bool oldLight = _light;

            _mode = mode;
            _light = ResolveIsLight(mode);
            _palette = _light ? LightPalette : DarkPalette;

            try
            {
                AppSettings.ThemeMode = (int)mode;
            }
            catch
            {
            }

            if (oldMode == mode && oldLight == _light)
            {
                return;
            }

            RaiseChanged();
        }

        public static void CycleMode()
        {
            SetMode(NextMode(Mode));
        }

        /// <summary>
        /// В режиме «Авто» проверить тему Windows; при смене обновить палитру
        /// и вернуть true. В остальных режимах ничего не делает.
        /// </summary>
        public static bool RefreshAuto()
        {
            EnsureInitialized();
            if (_mode != AppThemeMode.Auto)
            {
                return false;
            }

            bool light = WindowsTheme.IsLight();
            if (light == _light)
            {
                return false;
            }

            _light = light;
            _palette = light ? LightPalette : DarkPalette;
            RaiseChanged();
            return true;
        }

        private static void RaiseChanged()
        {
            EventHandler handler = Changed;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }
    }
}
