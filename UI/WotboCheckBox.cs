using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Чекбокс, который сам рисует галочку в масштабе интерфейса.
    /// Стандартный WinForms-чекбокс рисует системный квадрат 13×13 без учёта
    /// масштаба WOTBO, поэтому при 150 % он теряется рядом с увеличенным
    /// текстом. Цвета и форма повторяют оформление Windows 11 из прежних
    /// скриншотов, а поведение и доступность остаются обычного CheckBox.
    /// </summary>
    public sealed class WotboCheckBox : CheckBox
    {
        private static readonly Color UncheckedFill = Color.FromArgb(249, 249, 249);
        private static readonly Color UncheckedBorder = Color.FromArgb(195, 195, 195);
        private static readonly Color CheckedFill = Color.FromArgb(0, 95, 184);
        private static readonly Color CheckedDisabledFill = Color.FromArgb(138, 148, 158);
        private static readonly Color DisabledText = Color.FromArgb(85, 85, 85);

        private bool _hover;

        public WotboCheckBox()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);
        }

        private static float ScaleFactor
        {
            get
            {
                float scale = Dpi.EffectiveScale;
                return scale > 0f ? scale : 1f;
            }
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            float scale = ScaleFactor;
            int glyph = CheckBoxMetrics.GlyphSize(scale);
            int offset = CheckBoxMetrics.TextOffset(scale);
            if (string.IsNullOrEmpty(Text))
            {
                return new Size(glyph, Math.Max(glyph, 17));
            }

            TextFormatFlags flags = TextFormatFlags.SingleLine;
            if (!UseMnemonic)
            {
                flags |= TextFormatFlags.NoPrefix;
            }

            Size textSize = TextRenderer.MeasureText(
                Text,
                Font,
                new Size(int.MaxValue, int.MaxValue),
                flags);
            int width = offset + textSize.Width;
            int height = Math.Max(textSize.Height, glyph + CheckBoxMetrics.Gap(scale));
            return new Size(width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            Graphics graphics = e.Graphics;
            float scale = ScaleFactor;
            int glyph = CheckBoxMetrics.GlyphSize(scale);
            int offset = CheckBoxMetrics.TextOffset(scale);
            int top = Math.Max(0, (Height - glyph) / 2);

            DrawGlyph(graphics, new RectangleF(0f, top, glyph, glyph), glyph, scale);

            if (!string.IsNullOrEmpty(Text))
            {
                int width = Math.Max(0, Width - offset);
                RectangleF textBounds = new RectangleF(offset, 0, width, Height);
                Color color = Enabled ? ForeColor : DisabledText;

                TextRenderingHint previousHint = graphics.TextRenderingHint;
                graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (var brush = new SolidBrush(color))
                using (var format = new StringFormat(StringFormat.GenericTypographic))
                {
                    format.Alignment = StringAlignment.Near;
                    format.LineAlignment = StringAlignment.Center;
                    format.FormatFlags |= StringFormatFlags.NoWrap;
                    format.Trimming = StringTrimming.EllipsisCharacter;
                    graphics.DrawString(Text, Font, brush, textBounds, format);
                }

                graphics.TextRenderingHint = previousHint;

                if (Focused && ShowFocusCues)
                {
                    Size textSize = TextRenderer.MeasureText(
                        Text,
                        Font,
                        new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.SingleLine | (UseMnemonic ? 0 : TextFormatFlags.NoPrefix));
                    Rectangle focus = new Rectangle(
                        offset,
                        Math.Max(0, (Height - textSize.Height) / 2),
                        Math.Min(width, textSize.Width + 2),
                        Math.Min(Height, textSize.Height));
                    ControlPaint.DrawFocusRectangle(
                        graphics,
                        focus,
                        color,
                        Color.FromArgb(35, 44, 55));
                }
            }
        }

        private void DrawGlyph(Graphics graphics, RectangleF bounds, int size, float scale)
        {
            SmoothingMode previousMode = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            bool check = CheckState == CheckState.Checked || CheckState == CheckState.Indeterminate;
            bool enabled = Enabled;
            bool active = enabled && _hover;
            float stroke = Math.Max(1f, 1f * scale);
            float radius = Math.Max(2f, size * 0.21f);

            Color fill;
            Color border;
            if (check)
            {
                fill = enabled ? CheckedFill : CheckedDisabledFill;
                border = fill;
            }
            else
            {
                fill = UncheckedFill;
                border = active ? Color.FromArgb(120, 160, 200) : UncheckedBorder;
            }

            RectangleF box = new RectangleF(
                bounds.X + stroke / 2f,
                bounds.Y + stroke / 2f,
                Math.Max(1f, bounds.Width - stroke),
                Math.Max(1f, bounds.Height - stroke));

            using (GraphicsPath path = CreateRoundedRect(box, radius))
            using (var fillBrush = new SolidBrush(fill))
            using (var borderPen = new Pen(border, stroke))
            {
                graphics.FillPath(fillBrush, path);
                graphics.DrawPath(borderPen, path);
            }

            if (check)
            {
                float width = Math.Max(1.5f, bounds.Width * 0.135f);
                using (var pen = new Pen(Color.White, width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (CheckState == CheckState.Indeterminate)
                    {
                        float midY = bounds.Y + bounds.Height * 0.5f;
                        graphics.DrawLine(
                            pen,
                            bounds.X + bounds.Width * 0.25f,
                            midY,
                            bounds.X + bounds.Width * 0.75f,
                            midY);
                    }
                    else
                    {
                        graphics.DrawLines(
                            pen,
                            new[]
                            {
                                new PointF(
                                    bounds.X + bounds.Width * 0.25f,
                                    bounds.Y + bounds.Height * 0.52f),
                                new PointF(
                                    bounds.X + bounds.Width * 0.43f,
                                    bounds.Y + bounds.Height * 0.70f),
                                new PointF(
                                    bounds.X + bounds.Width * 0.76f,
                                    bounds.Y + bounds.Height * 0.32f),
                            });
                    }
                }
            }

            graphics.SmoothingMode = previousMode;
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

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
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
            Invalidate();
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
    }
}
