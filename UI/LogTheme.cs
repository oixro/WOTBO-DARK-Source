using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Единая палитра окон WOTBO: те же цвета, шрифты, плоские кнопки и
    /// оформление шапки используются и во вспомогательных окнах, и в
    /// основном окне, чтобы интерфейс выглядел цельно. Цвета читаются из
    /// текущей темы (<see cref="AppTheme"/>) при каждой отрисовке.
    /// </summary>
    internal static class LogTheme
    {
        private sealed class ButtonState
        {
            public bool Primary;
            public bool Toggle;
            public bool Selected;
        }

        private static readonly Dictionary<Button, ButtonState> ButtonStates =
            new Dictionary<Button, ButtonState>();

        static LogTheme()
        {
            AppTheme.Changed += delegate { RefreshButtonStyles(); };
        }

        internal static ThemePalette Palette
        {
            get { return AppTheme.Palette; }
        }

        public static Color WindowBackColor { get { return Palette.WindowBackColor; } }
        public static Color HeaderTopColor { get { return Palette.HeaderTopColor; } }
        public static Color HeaderBottomColor { get { return Palette.HeaderBottomColor; } }
        public static Color HeaderBorderColor { get { return Palette.HeaderBorderColor; } }
        public static Color HeaderTextColor { get { return Palette.HeaderTextColor; } }
        public static Color HeadingColor { get { return Palette.HeadingColor; } }
        public static Color TextColor { get { return Palette.TextColor; } }
        public static Color MutedColor { get { return Palette.MutedColor; } }
        public static Color SuccessColor { get { return Palette.SuccessColor; } }
        public static Color WarnColor { get { return Palette.WarnColor; } }
        public static Color ErrorColor { get { return Palette.ErrorColor; } }
        public static Color ErrorTextColor { get { return Palette.ErrorTextColor; } }
        public static Color InfoColor { get { return Palette.InfoColor; } }
        public static Color LinkHoverColor { get { return Palette.LinkHoverColor; } }
        public static Color InputBackColor { get { return Palette.InputBackColor; } }
        public static Color FieldBorderColor { get { return Palette.FieldBorderColor; } }

        public static Color ActionBackColor { get { return Palette.ActionBackColor; } }
        public static Color ActionHoverColor { get { return Palette.ActionHoverColor; } }
        public static Color ActionPressedColor { get { return Palette.ActionPressedColor; } }
        public static Color ActionBorderColor { get { return Palette.ActionBorderColor; } }
        public static Color ActionTextColor { get { return Palette.ActionTextColor; } }

        public static Color SecondaryBackColor { get { return Palette.SecondaryBackColor; } }
        public static Color SecondaryHoverColor { get { return Palette.SecondaryHoverColor; } }
        public static Color SecondaryPressedColor { get { return Palette.SecondaryPressedColor; } }
        public static Color SecondaryBorderColor { get { return Palette.SecondaryBorderColor; } }
        public static Color SecondaryTextColor { get { return Palette.SecondaryTextColor; } }

        public static Color NavActiveColor { get { return Palette.NavActiveColor; } }
        public static Color NavInactiveColor { get { return Palette.NavInactiveColor; } }
        public static Color NavHoverColor { get { return Palette.NavHoverColor; } }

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

        private static ButtonState GetButtonState(Button button)
        {
            ButtonState state;
            if (!ButtonStates.TryGetValue(button, out state))
            {
                state = new ButtonState();
                ButtonStates[button] = state;
                button.Disposed += delegate { ButtonStates.Remove(button); };
            }

            return state;
        }

        /// <summary>Оформление плоской кнопки в стиле вспомогательных окон.</summary>
        public static void StyleActionButton(Button button, bool primary)
        {
            if (button == null)
            {
                return;
            }

            ButtonState state = GetButtonState(button);
            state.Primary = primary;
            state.Toggle = false;
            state.Selected = false;
            ApplyButtonStyle(button, state);
        }

        /// <summary>Кнопка-переключатель: выбранное состояние подсвечено.</summary>
        public static void StyleToggleButton(Button button, bool selected)
        {
            if (button == null)
            {
                return;
            }

            ButtonState state = GetButtonState(button);
            state.Primary = false;
            state.Toggle = true;
            state.Selected = selected;
            ApplyButtonStyle(button, state);
        }

        /// <summary>Перекрасить все кнопки, оформленные через LogTheme.</summary>
        public static void RefreshButtonStyles()
        {
            if (ButtonStates.Count == 0)
            {
                return;
            }

            var buttons = new List<Button>(ButtonStates.Keys);
            foreach (Button button in buttons)
            {
                if (button == null || button.IsDisposed)
                {
                    if (button != null) ButtonStates.Remove(button);
                    continue;
                }

                ApplyButtonStyle(button, ButtonStates[button]);
            }
        }

        private static void ApplyButtonStyle(Button button, ButtonState state)
        {
            if (button == null || button.IsDisposed)
            {
                return;
            }

            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Cursor = SystemCursors.Hand;
            button.FlatAppearance.BorderSize = 1;

            if (state.Toggle && state.Selected)
            {
                button.BackColor = Palette.ToggleBackColor;
                button.ForeColor = Palette.ToggleTextColor;
                button.FlatAppearance.BorderColor = Palette.ToggleBorderColor;
                button.FlatAppearance.MouseOverBackColor = Palette.ToggleHoverColor;
                button.FlatAppearance.MouseDownBackColor = Palette.TogglePressedColor;
            }
            else if (state.Primary)
            {
                button.BackColor = Palette.ActionBackColor;
                button.ForeColor = Palette.ActionTextColor;
                button.FlatAppearance.BorderColor = Palette.ActionBorderColor;
                button.FlatAppearance.MouseOverBackColor = Palette.ActionHoverColor;
                button.FlatAppearance.MouseDownBackColor = Palette.ActionPressedColor;
            }
            else
            {
                button.BackColor = Palette.SecondaryBackColor;
                button.ForeColor = Palette.SecondaryTextColor;
                button.FlatAppearance.BorderColor = Palette.SecondaryBorderColor;
                button.FlatAppearance.MouseOverBackColor = Palette.SecondaryHoverColor;
                button.FlatAppearance.MouseDownBackColor = Palette.SecondaryPressedColor;
            }

            button.Invalidate();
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
