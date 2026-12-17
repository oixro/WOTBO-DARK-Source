using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Единая палитра окон WOTBO: те же цвета, шрифты, плоские кнопки и
    /// оформление шапки используются и во вспомогательных окнах, и в
    /// основном окне, чтобы интерфейс выглядел цельно.
    /// </summary>
    internal static class LogTheme
    {
        public static readonly Color WindowBackColor = Color.FromArgb(24, 30, 36);
        public static readonly Color HeaderTopColor = Color.FromArgb(44, 57, 67);
        public static readonly Color HeaderBottomColor = Color.FromArgb(35, 44, 55);
        public static readonly Color HeaderBorderColor = Color.FromArgb(17, 22, 28);
        public static readonly Color TextColor = Color.FromArgb(215, 223, 231);
        public static readonly Color MutedColor = Color.FromArgb(125, 139, 152);
        public static readonly Color SuccessColor = Color.FromArgb(123, 200, 147);
        public static readonly Color WarnColor = Color.FromArgb(240, 180, 90);
        public static readonly Color ErrorColor = Color.FromArgb(255, 120, 120);
        public static readonly Color ErrorTextColor = Color.FromArgb(235, 158, 158);
        public static readonly Color InfoColor = Color.FromArgb(121, 192, 255);
        public static readonly Color InputBackColor = Color.FromArgb(16, 21, 26);
        public static readonly Color FieldBorderColor = Color.FromArgb(48, 59, 70);

        public static readonly Color ActionBackColor = Color.FromArgb(42, 59, 77);
        public static readonly Color ActionHoverColor = Color.FromArgb(52, 73, 94);
        public static readonly Color ActionPressedColor = Color.FromArgb(33, 47, 62);
        public static readonly Color ActionBorderColor = Color.FromArgb(62, 86, 110);
        public static readonly Color ActionTextColor = Color.FromArgb(230, 238, 246);

        public static readonly Color SecondaryBackColor = Color.FromArgb(35, 44, 55);
        public static readonly Color SecondaryHoverColor = Color.FromArgb(44, 57, 67);
        public static readonly Color SecondaryPressedColor = Color.FromArgb(30, 38, 46);
        public static readonly Color SecondaryBorderColor = Color.FromArgb(48, 59, 70);

        public static Font TitleFont()
        {
            return Dpi.CreateFont("Tahoma", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static Font HeadingFont()
        {
            return Dpi.CreateFont("Tahoma", 11.25f, FontStyle.Bold, GraphicsUnit.Point);
        }

        public static Font BodyFont()
        {
            return Dpi.CreateFont("Tahoma", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font SmallFont()
        {
            return Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Regular, GraphicsUnit.Point);
        }

        public static Font SmallBoldFont()
        {
            return Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
        }

        /// <summary>Оформление плоской кнопки в стиле вспомогательных окон.</summary>
        public static void StyleActionButton(Button button, bool primary)
        {
            if (button == null)
            {
                return;
            }

            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Cursor = SystemCursors.Hand;
            button.ForeColor = ActionTextColor;
            button.BackColor = primary ? ActionBackColor : SecondaryBackColor;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = primary ? ActionBorderColor : SecondaryBorderColor;
            button.FlatAppearance.MouseOverBackColor = primary ? ActionHoverColor : SecondaryHoverColor;
            button.FlatAppearance.MouseDownBackColor = primary ? ActionPressedColor : SecondaryPressedColor;
        }

        /// <summary>Кнопка-переключатель: выбранное состояние подсвечено.</summary>
        public static void StyleToggleButton(Button button, bool selected)
        {
            if (button == null)
            {
                return;
            }

            StyleActionButton(button, false);
            if (selected)
            {
                button.BackColor = Color.FromArgb(52, 78, 104);
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Color.FromArgb(91, 127, 160);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(64, 95, 126);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(44, 67, 89);
            }
        }

        public static Button CreateActionButton(string text, bool primary, bool compact)
        {
            var button = new Button
            {
                Text = text,
                Font = compact ? SmallBoldFont() : SmallFont(),
                TabStop = true,
            };
            StyleActionButton(button, primary);
            return button;
        }

        public static Color Blend(Color color, Color background, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)Math.Round(color.R * amount + background.R * (1f - amount)),
                (int)Math.Round(color.G * amount + background.G * (1f - amount)),
                (int)Math.Round(color.B * amount + background.B * (1f - amount)));
        }
    }
}
