using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>Плавная смена цвета подписи при наведении.</summary>
    public static class HoverAnimator
    {
        private const int DurationMs = 50;
        private const int StepDelayMs = 15;

        /// <param name="normal">
        /// Цвет, к которому возвращаться после курсора (читается в момент
        /// события, чтобы смена темы применялась без перепривязки).
        /// </param>
        /// <param name="resting">
        /// Цвет покоя для пунктов меню: активный раздел остаётся своим
        /// цветом, а не становится цветом неактивного пункта.
        /// </param>
        public static void Attach(
            IEnumerable<Control> controls,
            Func<Color> normal,
            Func<Color> hover,
            Func<Control, Color> resting = null)
        {
            if (controls == null) return;

            foreach (Control control in controls)
            {
                if (control == null) continue;

                Control target = control;

                target.MouseHover += async (sender, args) =>
                {
                    Color to = hover != null ? hover() : target.ForeColor;
                    await FadeAsync(target, target.ForeColor, to);
                };
                target.MouseLeave += async (sender, args) =>
                {
                    Color back;
                    if (resting != null)
                    {
                        back = resting(target);
                    }
                    else if (normal != null)
                    {
                        back = normal();
                    }
                    else
                    {
                        back = target.ForeColor;
                    }

                    await FadeAsync(target, target.ForeColor, back);
                };
            }
        }

        private static async Task FadeAsync(Control control, Color from, Color to)
        {
            int steps = DurationMs / 5;
            for (int i = 0; i <= steps; i++)
            {
                if (control.IsDisposed)
                {
                    return;
                }

                int r = from.R + (to.R - from.R) * i / steps;
                int g = from.G + (to.G - from.G) * i / steps;
                int b = from.B + (to.B - from.B) * i / steps;
                control.ForeColor = Color.FromArgb(r, g, b);
                await Task.Delay(StepDelayMs);
            }
        }
    }
}
