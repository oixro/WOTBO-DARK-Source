using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Кнопка со скруглёнными углами в духе кнопок Windows 11: мягкий
    /// градиент, тонкая рамка и собственные состояния наведения, нажатия
    /// и недоступности в палитре WOTBO. Размер и радиус масштабируются
    /// вместе с интерфейсом, поэтому геометрия на панели не меняется.
    /// </summary>
    public sealed class WotboRoundedButton : Button
    {
        private const float CornerRadiusDip = 4f;

        private static readonly Color BaseTopColor =
            LogTheme.Blend(LogTheme.ActionTextColor, LogTheme.ActionBackColor, 0.06f);
        private static readonly Color HoverTopColor =
            LogTheme.Blend(LogTheme.ActionTextColor, LogTheme.ActionHoverColor, 0.06f);
        private static readonly Color PressedBottomColor =
            LogTheme.Blend(LogTheme.ActionBackColor, LogTheme.ActionPressedColor, 0.35f);
        private static readonly Color HoverBorderColor =
            LogTheme.Blend(LogTheme.ActionTextColor, LogTheme.ActionBorderColor, 0.12f);
        private static readonly Color PressedBorderColor =
            LogTheme.Blend(LogTheme.ActionBorderColor, LogTheme.ActionPressedColor, 0.55f);
        private static readonly Color DisabledTopColor =
            LogTheme.Blend(LogTheme.ActionBackColor, LogTheme.WindowBackColor, 0.55f);
        private static readonly Color DisabledBottomColor =
            LogTheme.Blend(LogTheme.ActionBackColor, LogTheme.WindowBackColor, 0.45f);
        private static readonly Color DisabledBorderColor =
            LogTheme.Blend(LogTheme.ActionBorderColor, LogTheme.WindowBackColor, 0.5f);

        private bool _hover;
        private bool _pressed;

        public WotboRoundedButton()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            Cursor = SystemCursors.Hand;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled)
            {
                _hover = false;
                _pressed = false;
            }

            Cursor = Enabled ? SystemCursors.Hand : Cursors.Default;
            Invalidate();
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
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaintBackground(e);

            Graphics graphics = e.Graphics;
            SmoothingMode previousMode = graphics.SmoothingMode;
            PixelOffsetMode previousOffset = graphics.PixelOffsetMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Dpi.Factor(this);
            if (scale <= 0f)
            {
                scale = 1f;
            }

            Color top;
            Color bottom;
            Color border;
            Color text;
            if (!Enabled)
            {
                top = DisabledTopColor;
                bottom = DisabledBottomColor;
                border = DisabledBorderColor;
                text = LogTheme.MutedColor;
            }
            else if (_pressed)
            {
                top = LogTheme.ActionPressedColor;
                bottom = PressedBottomColor;
                border = PressedBorderColor;
                text = LogTheme.ActionTextColor;
            }
            else if (_hover)
            {
                top = HoverTopColor;
                bottom = LogTheme.ActionHoverColor;
                border = HoverBorderColor;
                text = LogTheme.ActionTextColor;
            }
            else
            {
                top = BaseTopColor;
                bottom = LogTheme.ActionBackColor;
                border = LogTheme.ActionBorderColor;
                text = LogTheme.ActionTextColor;
            }

            float stroke = Math.Max(1f, scale);
            float radius = Math.Max(1f, CornerRadiusDip * scale);
            RectangleF bounds = new RectangleF(
                stroke / 2f,
                stroke / 2f,
                Math.Max(1f, Width - stroke),
                Math.Max(1f, Height - stroke));

            using (GraphicsPath path = CreateRoundedRect(bounds, radius))
            {
                using (var fillBrush = new LinearGradientBrush(
                    bounds, top, bottom, LinearGradientMode.Vertical))
                {
                    graphics.FillPath(fillBrush, path);
                }

                if (Enabled)
                {
                    GraphicsState state = graphics.Save();
                    graphics.SetClip(path);
                    using (var highlightBrush = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
                    {
                        graphics.FillRectangle(
                            highlightBrush,
                            bounds.X,
                            bounds.Y,
                            bounds.Width,
                            Math.Max(1f, scale));
                    }

                    graphics.Restore(state);
                }

                using (var borderPen = new Pen(border, stroke))
                {
                    graphics.DrawPath(borderPen, path);
                }
            }

            graphics.SmoothingMode = previousMode;
            graphics.PixelOffsetMode = previousOffset;

            TextFormatFlags flags =
                TextFormatFlags.HorizontalCenter
                | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis;
            if (!UseMnemonic)
            {
                flags |= TextFormatFlags.NoPrefix;
            }

            TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, text, flags);
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            float diameter = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            var path = new GraphicsPath();
            if (diameter <= 0.1f)
            {
                path.AddRectangle(rect);
                return path;
            }

            RectangleF arc = new RectangleF(rect.Location, new SizeF(diameter, diameter));
            path.AddArc(arc, 180f, 90f);
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270f, 90f);
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0f, 90f);
            arc.X = rect.Left;
            path.AddArc(arc, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
