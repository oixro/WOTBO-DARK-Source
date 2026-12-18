using System;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Перекрашивает обычные контролы (подписи, чекбоксы, текстовые поля,
    /// панели) при смене темы: цвета из палитры переводятся в соответствующие
    /// роли новой палитры. Кастомные контролы читают цвета сами при отрисовке.
    /// </summary>
    internal static class ThemeApplier
    {
        private static readonly Func<ThemePalette, Color>[] ForeRoles =
        {
            p => p.HeaderTextColor,
            p => p.HeadingColor,
            p => p.TextColor,
            p => p.MutedColor,
            p => p.SuccessColor,
            p => p.WarnColor,
            p => p.ErrorColor,
            p => p.ErrorTextColor,
            p => p.InfoColor,
        };

        private static readonly Func<ThemePalette, Color>[] BackRoles =
        {
            p => p.WindowBackColor,
            p => p.InputBackColor,
        };

        public static Color MapForeColor(Color color, ThemePalette target)
        {
            return MapColor(color, target, ForeRoles);
        }

        public static Color MapBackColor(Color color, ThemePalette target)
        {
            return MapColor(color, target, BackRoles);
        }

        private static Color MapColor(
            Color color,
            ThemePalette target,
            Func<ThemePalette, Color>[] roles)
        {
            if (color.IsEmpty || color == Color.Transparent)
            {
                return color;
            }

            Color mapped;
            if (TryMap(color, AppTheme.DarkPaletteValue, target, roles, out mapped))
            {
                return mapped;
            }

            if (TryMap(color, AppTheme.LightPaletteValue, target, roles, out mapped))
            {
                return mapped;
            }

            if (TryMap(color, AppTheme.PreviousDarkPaletteValue, target, roles, out mapped))
            {
                return mapped;
            }

            if (TryMap(color, AppTheme.PreviousLightPaletteValue, target, roles, out mapped))
            {
                return mapped;
            }

            return color;
        }

        private static bool TryMap(
            Color color,
            ThemePalette source,
            ThemePalette target,
            Func<ThemePalette, Color>[] roles,
            out Color mapped)
        {
            int argb = color.ToArgb();
            for (int i = 0; i < roles.Length; i++)
            {
                Color candidate = roles[i](source);
                if (candidate.A != 255)
                {
                    continue;
                }

                if (candidate.ToArgb() == argb)
                {
                    mapped = roles[i](target);
                    return true;
                }
            }

            mapped = color;
            return false;
        }

        /// <summary>Рекурсивно перекрасить контролы в текущую тему и перерисовать их.</summary>
        public static void Apply(Control root)
        {
            if (root == null || root.IsDisposed)
            {
                return;
            }

            ThemePalette target = AppTheme.Palette;
            ApplyOne(root, target);
            foreach (Control child in root.Controls)
            {
                Apply(child);
            }
        }

        private static void ApplyOne(Control control, ThemePalette target)
        {
            if (control == null || control.IsDisposed)
            {
                return;
            }

            // Кнопки, оформленные через LogTheme, перекрашиваются своим
            // обработчиком; кастомные кнопки читают палитру при отрисовке.
            if (control is Button)
            {
                control.Invalidate();
                return;
            }

            Color back = control.BackColor;
            Color mappedBack = MapBackColor(back, target);
            if (mappedBack != back)
            {
                control.BackColor = mappedBack;
            }

            Color fore = control.ForeColor;
            Color mappedFore = MapForeColor(fore, target);
            if (mappedFore != fore)
            {
                control.ForeColor = mappedFore;
            }

            control.Invalidate();
        }
    }
}
