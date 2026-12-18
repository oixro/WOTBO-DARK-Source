using System;
using WOTBO.App;

namespace WOTBO.UI
{
    /// <summary>
    /// Текущая тема WOTBO: тёмная или светлая «Дневной». Выбор хранится в
    /// настройках пользователя и применяется ко всем окнам приложения.
    /// </summary>
    public static class AppTheme
    {
        private static readonly ThemePalette DarkPalette = ThemePalette.CreateDark();
        private static readonly ThemePalette LightPalette = ThemePalette.CreateLight();

        private static bool _initialized;
        private static bool _light;
        private static ThemePalette _palette = DarkPalette;

        /// <summary>Тема изменилась; подписчики должны перекрасить свои контролы.</summary>
        public static event EventHandler Changed;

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

        public static bool IsLight
        {
            get
            {
                EnsureInitialized();
                return _light;
            }
        }

        /// <summary>Прочитать сохранённую тему (один раз при старте).</summary>
        public static void Initialize()
        {
            EnsureInitialized();
        }

        /// <summary>
        /// Перечитать тему из настроек без события Changed — для отдельного
        /// процесса журнала, которому основной WOTBO сообщает о переключении.
        /// </summary>
        public static void Reload()
        {
            try
            {
                bool light = AppSettings.LightTheme;
                _initialized = true;
                _light = light;
                _palette = light ? LightPalette : DarkPalette;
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
            try
            {
                _light = AppSettings.LightTheme;
            }
            catch
            {
                _light = false;
            }

            _palette = _light ? LightPalette : DarkPalette;
        }

        public static void Toggle()
        {
            SetLight(!IsLight);
        }

        public static void SetLight(bool light)
        {
            EnsureInitialized();
            bool changed = _light != light;
            _light = light;
            _palette = light ? LightPalette : DarkPalette;

            try
            {
                AppSettings.LightTheme = light;
            }
            catch
            {
            }

            if (!changed)
            {
                return;
            }

            EventHandler handler = Changed;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }
    }
}
