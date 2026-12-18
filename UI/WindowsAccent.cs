using System;
using System.Drawing;
using Microsoft.Win32;

namespace WOTBO.UI
{
    /// <summary>Акцентный цвет Windows для основной палитры WOTBO.</summary>
    internal static class WindowsAccent
    {
        private const string DwmKey = @"Software\Microsoft\Windows\DWM";
        private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

        /// <summary>
        /// Акцентный цвет из реестра Windows. AccentColor/AccentColorMenu
        /// хранятся как 0xAABBGGRR; если их нет — берём ColorizationColor
        /// (0xAARRGGBB) или стандартный синий WOTBO.
        /// </summary>
        public static Color Get()
        {
            try
            {
                uint value;
                if (TryReadDword(DwmKey, "AccentColor", out value))
                {
                    return FromAbgr(value);
                }

                if (TryReadDword(AccentKey, "AccentColorMenu", out value))
                {
                    return FromAbgr(value);
                }

                if (TryReadDword(DwmKey, "ColorizationColor", out value))
                {
                    return FromArgb(value);
                }
            }
            catch
            {
            }

            return ThemePalette.DefaultAccent;
        }

        private static bool TryReadDword(string subKey, string name, out uint value)
        {
            value = 0;
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKey))
            {
                if (key == null)
                {
                    return false;
                }

                object raw = key.GetValue(name);
                if (raw == null)
                {
                    return false;
                }

                int number;
                if (!Services.Registry.RegistryValueConvert.TryToInt32(raw, out number))
                {
                    return false;
                }

                value = unchecked((uint)number);
                return true;
            }
        }

        private static Color FromAbgr(uint value)
        {
            int r = (int)(value & 0xFF);
            int g = (int)((value >> 8) & 0xFF);
            int b = (int)((value >> 16) & 0xFF);
            return Color.FromArgb(r, g, b);
        }

        private static Color FromArgb(uint value)
        {
            int r = (int)((value >> 16) & 0xFF);
            int g = (int)((value >> 8) & 0xFF);
            int b = (int)(value & 0xFF);
            return Color.FromArgb(r, g, b);
        }
    }
}
