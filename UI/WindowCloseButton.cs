using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Кнопка закрытия в стиле вспомогательных окон WOTBO: тонкий крестик
    /// в шапке, красная подсветка при наведении и нажатии.
    /// </summary>
    internal sealed class WindowCloseButton : Control
    {
        private bool _hover;
        private bool _pressed;

        public WindowCloseButton()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);
            BackColor = Color.Transparent;
            Cursor = SystemCursors.Hand;
            TabStop = true;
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

            Focus();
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
                Color hoverBack = _pressed
                    ? palette.ClosePressedColor
                    : palette.CloseHoverColor;
                using (var brush = new SolidBrush(hoverBack))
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
            else if (_hover || _pressed)
            {
                iconColor = Color.White;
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

            using (var pen = new Pen(iconColor, Math.Max(1.4f, 1.8f * s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                GraphicsState state = g.Save();
                g.TranslateTransform(Width / 2f, Height / 2f);
                g.DrawLine(pen, -5.5f * s, -5.5f * s, 5.5f * s, 5.5f * s);
                g.DrawLine(pen, 5.5f * s, -5.5f * s, -5.5f * s, 5.5f * s);
                g.Restore(state);
            }

            if (Focused && Enabled)
            {
                var focus = Rectangle.Inflate(ClientRectangle, -Dpi.Px(3), -Dpi.Px(3));
                using (var focusPen = new Pen(LogTheme.InfoColor, 1f))
                {
                    focusPen.DashStyle = DashStyle.Dot;
                    g.DrawRectangle(focusPen, focus);
                }
            }
        }
    }
}
