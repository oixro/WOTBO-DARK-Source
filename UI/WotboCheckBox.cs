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
    /// текстом. Оформление — объёмный градиент, голубая обводка и белая
    /// отметка у выбранного, в палитре главного окна WOTBO; поведение и
    /// доступность остаются обычного CheckBox. Наведение, нажатие и выбор
    /// анимируются короткими переходами (отключаются настройкой анимаций).
    /// </summary>
    public sealed class WotboCheckBox : CheckBox
    {
        private static readonly Color UncheckedTop = Color.FromArgb(46, 60, 73);
        private static readonly Color UncheckedBottom = Color.FromArgb(29, 38, 48);
        private static readonly Color UncheckedHoverTop = Color.FromArgb(53, 71, 88);
        private static readonly Color UncheckedHoverBottom = Color.FromArgb(34, 45, 56);
        private static readonly Color UncheckedBorder = Color.FromArgb(78, 99, 119);
        private static readonly Color UncheckedDisabledTop = Color.FromArgb(36, 46, 56);
        private static readonly Color UncheckedDisabledBottom = Color.FromArgb(27, 35, 43);
        private static readonly Color UncheckedDisabledBorder = Color.FromArgb(53, 65, 77);
        private static readonly Color CheckedTop = Color.FromArgb(76, 147, 207);
        private static readonly Color CheckedBottom = Color.FromArgb(44, 99, 150);
        private static readonly Color CheckedHoverTop = Color.FromArgb(90, 162, 221);
        private static readonly Color CheckedHoverBottom = Color.FromArgb(50, 114, 169);
        private static readonly Color CheckedDisabledTop = Color.FromArgb(69, 85, 102);
        private static readonly Color CheckedDisabledBottom = Color.FromArgb(52, 63, 75);
        private static readonly Color CheckedDisabledBorder = Color.FromArgb(77, 93, 110);
        private static readonly Color CheckedDisabledTick = Color.FromArgb(139, 153, 167);
        private static readonly Color Accent = Color.FromArgb(121, 192, 255);
        private static readonly Color DisabledText = Color.FromArgb(125, 139, 152);

        private const float HoverMs = 160f;
        private const float CheckMs = 130f;
        private const float UncheckMs = 110f;
        private const float TickDrawMs = 165f;
        private const float TickEraseMs = 100f;
        private const float PressDownMs = 80f;
        private const float PressUpMs = 180f;
        private const float PopMs = 180f;
        private const float PressAmount = 0.12f;

        private readonly AnimatedValue _hoverAnim = new AnimatedValue(0f);
        private readonly AnimatedValue _checkAnim = new AnimatedValue(0f);
        private readonly AnimatedValue _tickAnim = new AnimatedValue(0f);
        private readonly AnimatedValue _pressAnim = new AnimatedValue(0f);
        private readonly AnimatedValue _popAnim = new AnimatedValue(1f);
        private readonly Timer _animTimer;

        private bool _wasChecked;

        public WotboCheckBox()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);

            _animTimer = new Timer { Interval = 15 };
            _animTimer.Tick += OnAnimTick;
        }

        private static float ScaleFactor
        {
            get
            {
                float scale = Dpi.EffectiveScale;
                return scale > 0f ? scale : 1f;
            }
        }

        private static bool IsCheckedState(CheckState state)
        {
            return state == CheckState.Checked || state == CheckState.Indeterminate;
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

        protected override void Dispose(bool disposing)
        {
            if (disposing && _animTimer != null)
            {
                _animTimer.Stop();
                _animTimer.Tick -= OnAnimTick;
                _animTimer.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            bool more = false;
            if (_hoverAnim.Tick()) more = true;
            if (_checkAnim.Tick()) more = true;
            if (_tickAnim.Tick()) more = true;
            if (_pressAnim.Tick()) more = true;
            if (_popAnim.Tick()) more = true;

            Invalidate();
            if (!more)
            {
                _animTimer.Stop();
            }
        }

        private void StartTimerIfAnimating()
        {
            bool any = _hoverAnim.IsAnimating
                || _checkAnim.IsAnimating
                || _tickAnim.IsAnimating
                || _pressAnim.IsAnimating
                || _popAnim.IsAnimating;
            if (any && IsHandleCreated && Visible && !_animTimer.Enabled)
            {
                _animTimer.Start();
            }
        }

        private void SnapCheck(bool check)
        {
            _checkAnim.Snap(check ? 1f : 0f);
            _tickAnim.Snap(check ? 1f : 0f);
        }

        private static float PopScale(float progress)
        {
            progress = UiMotion.Clamp01(progress);
            if (progress < 0.4f)
            {
                return 1f + 0.06f * (progress / 0.4f);
            }

            if (progress < 0.72f)
            {
                return 1.06f + (0.973f - 1.06f) * ((progress - 0.4f) / 0.32f);
            }

            return 0.973f + (1f - 0.973f) * ((progress - 0.72f) / 0.28f);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            Graphics graphics = e.Graphics;
            float scale = ScaleFactor;
            int glyph = CheckBoxMetrics.GlyphSize(scale);
            int offset = CheckBoxMetrics.TextOffset(scale);
            int top = Math.Max(0, (Height - glyph) / 2);

            RectangleF glyphBounds = new RectangleF(0f, top, glyph, glyph);
            float glyphScale = 1f;
            if (Enabled)
            {
                glyphScale = (1f - PressAmount * _pressAnim.Value) * PopScale(_popAnim.Value);
            }

            if (Math.Abs(glyphScale - 1f) > 0.0005f)
            {
                GraphicsState state = graphics.Save();
                float centerX = glyphBounds.X + glyphBounds.Width / 2f;
                float centerY = glyphBounds.Y + glyphBounds.Height / 2f;
                graphics.TranslateTransform(centerX, centerY);
                graphics.ScaleTransform(glyphScale, glyphScale);
                graphics.TranslateTransform(-centerX, -centerY);
                DrawGlyph(graphics, glyphBounds, glyph, scale);
                graphics.Restore(state);
            }
            else
            {
                DrawGlyph(graphics, glyphBounds, glyph, scale);
            }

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

            bool check = IsCheckedState(CheckState);
            bool enabled = Enabled;
            float checkT = enabled ? UiMotion.Clamp01(_checkAnim.Value) : (check ? 1f : 0f);
            float hoverT = enabled ? UiMotion.Clamp01(_hoverAnim.Value) : 0f;
            float stroke = Math.Max(1f, 1f * scale);
            float radius = Math.Max(2f, size * 0.23f);

            Color top;
            Color bottom;
            Color border;
            Color highlight;
            if (!enabled)
            {
                top = check ? CheckedDisabledTop : UncheckedDisabledTop;
                bottom = check ? CheckedDisabledBottom : UncheckedDisabledBottom;
                border = check ? CheckedDisabledBorder : UncheckedDisabledBorder;
                highlight = Color.Empty;
            }
            else
            {
                Color baseTop = UiMotion.Mix(UncheckedTop, CheckedTop, checkT);
                Color baseBottom = UiMotion.Mix(UncheckedBottom, CheckedBottom, checkT);
                Color baseBorder = UiMotion.Mix(UncheckedBorder, Accent, checkT);
                Color hoverTop = UiMotion.Mix(UncheckedHoverTop, CheckedHoverTop, checkT);
                Color hoverBottom = UiMotion.Mix(UncheckedHoverBottom, CheckedHoverBottom, checkT);
                top = UiMotion.Mix(baseTop, hoverTop, hoverT);
                bottom = UiMotion.Mix(baseBottom, hoverBottom, hoverT);
                border = UiMotion.Mix(baseBorder, Accent, hoverT);
                int highlightAlpha = (int)Math.Round(20f + 51f * checkT);
                highlight = Color.FromArgb(highlightAlpha, 255, 255, 255);
            }

            RectangleF box = new RectangleF(
                bounds.X + stroke / 2f,
                bounds.Y + stroke / 2f,
                Math.Max(1f, bounds.Width - stroke),
                Math.Max(1f, bounds.Height - stroke));

            using (GraphicsPath path = CreateRoundedRect(box, radius))
            {
                using (var fillBrush = new LinearGradientBrush(
                    new RectangleF(
                        box.X,
                        box.Y,
                        Math.Max(1f, box.Width),
                        Math.Max(1f, box.Height)),
                    top,
                    bottom,
                    LinearGradientMode.Vertical))
                {
                    graphics.FillPath(fillBrush, path);
                }

                if (enabled)
                {
                    GraphicsState state = graphics.Save();
                    graphics.SetClip(path);
                    using (var highlightBrush = new SolidBrush(highlight))
                    {
                        graphics.FillRectangle(
                            highlightBrush,
                            box.X,
                            box.Y,
                            box.Width,
                            Math.Max(1f, 1f * scale));
                    }

                    graphics.Restore(state);
                }

                using (var borderPen = new Pen(border, stroke))
                {
                    graphics.DrawPath(borderPen, path);
                }
            }

            float tickProgress = UiMotion.Clamp01(_tickAnim.Value);
            if (tickProgress > 0.001f)
            {
                float width = Math.Max(1.5f, bounds.Width * 0.15f);
                Color tickColor = enabled ? Color.White : CheckedDisabledTick;
                using (var pen = new Pen(tickColor, width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (CheckState == CheckState.Indeterminate)
                    {
                        float midY = bounds.Y + bounds.Height * 0.5f;
                        float left = bounds.X + bounds.Width * 0.25f;
                        float right = bounds.X + bounds.Width * 0.75f;
                        graphics.DrawLine(
                            pen,
                            left,
                            midY,
                            left + (right - left) * tickProgress,
                            midY);
                    }
                    else
                    {
                        PointF first = new PointF(
                            bounds.X + bounds.Width * 0.25f,
                            bounds.Y + bounds.Height * 0.52f);
                        PointF middle = new PointF(
                            bounds.X + bounds.Width * 0.43f,
                            bounds.Y + bounds.Height * 0.70f);
                        PointF last = new PointF(
                            bounds.X + bounds.Width * 0.76f,
                            bounds.Y + bounds.Height * 0.32f);
                        DrawPartialTick(graphics, pen, first, middle, last, tickProgress);
                    }
                }
            }

            graphics.SmoothingMode = previousMode;
        }

        private static void DrawPartialTick(
            Graphics graphics,
            Pen pen,
            PointF first,
            PointF middle,
            PointF last,
            float progress)
        {
            float dx1 = middle.X - first.X;
            float dy1 = middle.Y - first.Y;
            float dx2 = last.X - middle.X;
            float dy2 = last.Y - middle.Y;
            float firstLength = (float)Math.Sqrt(dx1 * dx1 + dy1 * dy1);
            float secondLength = (float)Math.Sqrt(dx2 * dx2 + dy2 * dy2);
            if (firstLength + secondLength <= 0.001f)
            {
                return;
            }

            float limit = (firstLength + secondLength) * UiMotion.Clamp01(progress);
            if (limit <= 0.001f)
            {
                return;
            }

            if (limit <= firstLength)
            {
                float part = limit / firstLength;
                graphics.DrawLine(
                    pen,
                    first,
                    new PointF(first.X + dx1 * part, first.Y + dy1 * part));
                return;
            }

            graphics.DrawLine(pen, first, middle);
            float rest = (limit - firstLength) / secondLength;
            if (rest > 0.001f)
            {
                rest = Math.Min(1f, rest);
                graphics.DrawLine(
                    pen,
                    middle,
                    new PointF(middle.X + dx2 * rest, middle.Y + dy2 * rest));
            }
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

            bool check = IsCheckedState(CheckState);
            bool enabled = Enabled;
            bool canAnimate = _animTimer != null
                && IsHandleCreated
                && Visible
                && enabled
                && UiMotion.Enabled;
            bool changed = check != _wasChecked;
            _wasChecked = check;

            if (!canAnimate)
            {
                SnapCheck(check);
                _popAnim.Snap(1f);
                if (!enabled)
                {
                    _hoverAnim.Snap(0f);
                    _pressAnim.Snap(0f);
                }

                if (_animTimer != null)
                {
                    _animTimer.Stop();
                }

                Invalidate();
                return;
            }

            _checkAnim.Set(check ? 1f : 0f, check ? CheckMs : UncheckMs, UiMotion.EaseOut);
            _tickAnim.Set(check ? 1f : 0f, check ? TickDrawMs : TickEraseMs, UiMotion.EaseOut);

            if (changed && check)
            {
                _popAnim.Snap(0f);
                _popAnim.Set(1f, PopMs, UiMotion.Linear);
            }
            else if (!check)
            {
                _popAnim.Snap(1f);
            }

            StartTimerIfAnimating();
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);

            bool check = IsCheckedState(CheckState);
            _hoverAnim.Snap(0f);
            _pressAnim.Snap(0f);
            _popAnim.Snap(1f);
            SnapCheck(check);
            if (_animTimer != null)
            {
                _animTimer.Stop();
            }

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
            if (Enabled)
            {
                _hoverAnim.Set(1f, HoverMs, UiMotion.EaseOut);
                StartTimerIfAnimating();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverAnim.Set(0f, HoverMs, UiMotion.EaseOut);
            if (_pressAnim.Value != 0f || _pressAnim.IsAnimating)
            {
                _pressAnim.Set(0f, PressUpMs, UiMotion.EaseOutBack);
            }

            StartTimerIfAnimating();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled && IsHandleCreated)
            {
                _pressAnim.Set(1f, PressDownMs, UiMotion.EaseOut);
                StartTimerIfAnimating();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressAnim.Set(0f, PressUpMs, UiMotion.EaseOutBack);
                StartTimerIfAnimating();
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && (_pressAnim.Value != 0f || _pressAnim.IsAnimating))
            {
                _pressAnim.Set(0f, PressUpMs, UiMotion.EaseOutBack);
                StartTimerIfAnimating();
                Invalidate();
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
    }
}
