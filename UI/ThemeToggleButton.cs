using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Кнопка переключения светлой/тёмной темы в шапке основного окна
    /// (слева от кнопки закрытия, как булавка в журнале). При светлой теме
    /// солнце подсвечивается акцентом.
    /// </summary>
    internal sealed class ThemeToggleButton : Control
    {
        private bool _hover;
        private bool _pressed;

        public ThemeToggleButton()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            Cursor = SystemCursors.Hand;
            TabStop = false;
            AccessibleName = "Переключить тему";
        }

        public event EventHandler Activated;

        private void Activate()
        {
            if (!Enabled)
            {
                return;
            }

            EventHandler handler = Activated;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _hover = false;
            _pressed = false;
            Cursor = Enabled ? SystemCursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var brush = new LinearGradientBrush(
                ClientRectangle, LogTheme.HeaderTopColor, LogTheme.HeaderBottomColor, LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }

            using (var pen = new Pen(LogTheme.HeaderBorderColor))
            {
                e.Graphics.DrawLine(
                    pen,
                    0,
                    ClientRectangle.Height - 1,
                    ClientRectangle.Width,
                    ClientRectangle.Height - 1);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled)
            {
                return;
            }

            _pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !_pressed)
            {
                return;
            }

            _pressed = false;
            if (ClientRectangle.Contains(e.Location))
            {
                Activate();
            }

            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                _pressed = false;
            }

            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                Activate();
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            ThemePalette palette = AppTheme.Palette;

            if (Enabled && (_hover || _pressed))
            {
                Color back = palette.HeaderButtonHoverBack;
                int alpha = back.A;
                if (_pressed && alpha < 128) alpha = Math.Min(255, alpha * 2);
                using (var brush = new SolidBrush(Color.FromArgb(alpha, back.R, back.G, back.B)))
                {
                    g.FillRectangle(brush, ClientRectangle);
                }
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color iconColor;
            if (!Enabled)
            {
                iconColor = palette.CloseDisabledIconColor;
            }
            else if (AppTheme.IsLight)
            {
                iconColor = palette.InfoColor;
            }
            else if (_hover || _pressed)
            {
                iconColor = palette.HeaderButtonHoverIcon;
            }
            else
            {
                iconColor = palette.CloseIconColor;
            }

            float s = Math.Min(Width, Height) / 36f;
            if (s <= 0f)
            {
                return;
            }

            AppThemeMode mode = AppTheme.Mode;
            using (var pen = new Pen(iconColor, Math.Max(1.4f, 1.55f * s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                GraphicsState state = g.Save();
                g.TranslateTransform(Width / 2f, Height / 2f);

                if (mode == AppThemeMode.Dark)
                {
                    // Луна: серп — разность двух окружностей, открытый вправо-вверх.
                    g.RotateTransform(-18f);
                    using (var brush = new SolidBrush(iconColor))
                    using (var outerPath = new GraphicsPath())
                    using (var innerPath = new GraphicsPath())
                    {
                        outerPath.AddEllipse(-6.8f * s, -5.6f * s, 11.6f * s, 11.6f * s);
                        innerPath.AddEllipse(-2.6f * s, -7.1f * s, 10.8f * s, 10.8f * s);
                        using (var moon = new Region(outerPath))
                        {
                            moon.Exclude(innerPath);
                            g.FillRegion(brush, moon);
                        }
                    }
                }
                else if (mode == AppThemeMode.Auto)
                {
                    // Авто: контрастный круг — контур и заполненная половина.
                    const float radius = 5.2f;
                    g.DrawEllipse(pen, -radius * s, -radius * s, radius * 2f * s, radius * 2f * s);
                    using (var brush = new SolidBrush(iconColor))
                    using (var half = new GraphicsPath())
                    {
                        half.AddArc(-radius * s, -radius * s, radius * 2f * s, radius * 2f * s, 90f, 180f);
                        half.CloseFigure();
                        g.FillPath(brush, half);
                    }
                }
                else
                {
                    // Светлая тема: солнце — круг и восемь лучей.
                    const float coreRadius = 3.1f;
                    g.DrawEllipse(pen, -coreRadius * s, -coreRadius * s, coreRadius * 2f * s, coreRadius * 2f * s);
                    for (int i = 0; i < 8; i++)
                    {
                        double angle = Math.PI * 2.0 * i / 8.0;
                        float cos = (float)Math.Cos(angle);
                        float sin = (float)Math.Sin(angle);
                        g.DrawLine(
                            pen,
                            cos * 5.3f * s,
                            sin * 5.3f * s,
                            cos * 7.2f * s,
                            sin * 7.2f * s);
                    }
                }

                g.Restore(state);
            }

            if (Focused && Enabled && ShowFocusCues)
            {
                var focus = Rectangle.Inflate(ClientRectangle, -Dpi.Px(3), -Dpi.Px(3));
                using (var focusPen = new Pen(palette.InfoColor, 1f))
                {
                    focusPen.DashStyle = DashStyle.Dot;
                    g.DrawRectangle(focusPen, focus);
                }
            }
        }
    }
}
