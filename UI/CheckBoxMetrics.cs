using System;

namespace WOTBO.UI
{
    /// <summary>
    /// Размеры галочки, которые WinForms сам не масштабирует вместе с формой.
    /// При 100 % это исходные 13 px и отступ 4 px, при увеличении интерфейса
    /// они растут тем же коэффициентом, чтобы чекбокс выглядел пропорционально.
    /// </summary>
    public static class CheckBoxMetrics
    {
        public const int BaseGlyphSize = 13;
        public const int BaseGap = 4;

        public static int GlyphSize(float scale)
        {
            if (scale < 1f)
            {
                scale = 1f;
            }

            return Math.Max(
                BaseGlyphSize,
                (int)Math.Round(BaseGlyphSize * scale, MidpointRounding.AwayFromZero));
        }

        public static int Gap(float scale)
        {
            if (scale < 1f)
            {
                scale = 1f;
            }

            return Math.Max(
                BaseGap,
                (int)Math.Round(BaseGap * scale, MidpointRounding.AwayFromZero));
        }

        public static int TextOffset(float scale)
        {
            return GlyphSize(scale) + Gap(scale);
        }
    }
}
