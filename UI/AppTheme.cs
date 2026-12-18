using System;
using System.Drawing;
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
    /// теме Windows. Режим хранится в настройках пользователя; основной
    /// акцентный цвет берётся из акцента Windows.
    /// </summary>
    public static class AppTheme
    {
        private static ThemePalette _darkPalette = ThemePalette.CreateDark();
        private static ThemePalette _lightPalette = ThemePalette.CreateLight();
        private static ThemePalette _previousDarkPalette;
        private static ThemePalette _previousLightPalette;

        private static bool _initialized;
        private static AppThemeMode _mode = AppThemeMode.Dark;
        private static bool _light;
        private static Color _accent = ThemePalette.DefaultAccent;
        private static ThemePalette _palette = _darkPalette;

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

        internal static ThemePalette DarkPaletteValue { get { return _darkPalette; } }

        internal static ThemePalette LightPaletteValue { get { return _lightPalette; } }

        internal static ThemePalette PreviousDarkPaletteValue
        {
            get { return _previousDarkPalette ?? _darkPalette; }
        }

        internal static ThemePalette PreviousLightPaletteValue
        {
            get { return _previousLightPalette ?? _lightPalette; }
        }

        /// <summary>Фактически активна ли светлая палитра (для Auto — по Windows).</summary>
        public static bool IsLight
        {
            get
            {
                EnsureInitialized();
                return _light;
            }
        }

        internal static Color AccentColor
        {
            get
            {
                EnsureInitialized();
                return _accent;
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
        /// Перечитать тему и акцент из системы без события Changed — для
        /// отдельного процесса журнала.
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

                bool light = ResolveIsLight(mode);
                Color accent = WindowsAccent.Get();
                bool accentChanged = accent.ToArgb() != _accent.ToArgb();

                _initialized = true;
                _mode = mode;
                _light = light;
                if (accentChanged)
                {
                    RememberPreviousPalettes();
                    _accent = accent;
                    _darkPalette = ThemePalette.CreateDark(accent);
                    _lightPalette = ThemePalette.CreateLight(accent);
                }

                _palette = _light ? _lightPalette : _darkPalette;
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

        /// <summary>Есть ли не применённые изменения темы Windows или акцента.</summary>
        public static bool HasSystemChanges()
        {
            EnsureInitialized();
            bool desiredLight = ResolveIsLight(_mode);
            Color accent = WindowsAccent.Get();
            return desiredLight != _light || accent.ToArgb() != _accent.ToArgb();
        }

        /// <summary>
        /// Применить изменения темы Windows/акцента (для таймера). Возвращает
        /// true, если палитра изменилась.
        /// </summary>
        public static bool RefreshSystem()
        {
            EnsureInitialized();
            bool desiredLight = ResolveIsLight(_mode);
            Color accent = WindowsAccent.Get();
            if (desiredLight == _light && accent.ToArgb() == _accent.ToArgb())
            {
                return false;
            }

            RememberPreviousPalettes();
            _light = desiredLight;
            if (accent.ToArgb() != _accent.ToArgb())
            {
                _accent = accent;
                _darkPalette = ThemePalette.CreateDark(accent);
                _lightPalette = ThemePalette.CreateLight(accent);
            }

            _palette = _light ? _lightPalette : _darkPalette;
            RaiseChanged();
            return true;
        }

        public static void SetMode(AppThemeMode mode)
        {
            EnsureInitialized();
            AppThemeMode oldMode = _mode;
            bool oldLight = _light;

            _mode = mode;
            _light = ResolveIsLight(mode);
            _palette = _light ? _lightPalette : _darkPalette;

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

        public static void ReloadAccent()
        {
            RefreshSystem();
        }

        internal static void ClearPreviousPalettes()
        {
            _previousDarkPalette = null;
            _previousLightPalette = null;
        }

        private static void RememberPreviousPalettes()
        {
            _previousDarkPalette = _darkPalette;
            _previousLightPalette = _lightPalette;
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
