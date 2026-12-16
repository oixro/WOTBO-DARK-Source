using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Кнопка отката твика: дуга возврата рисуется вектором, поэтому остаётся
    /// чёткой при любом масштабе интерфейса. Наведение подсвечивает стрелку
    /// голубым, поворачивает её к возврату и добавляет мягкую круглую
    /// подложку; при нажатии стрелка сжимается, а при появлении мягко
    /// «выпрыгивает». Кнопка занимает тот же слот 15×15, что и прежняя
    /// картинка, поэтому раскладка строк не меняется.
    /// </summary>
    public sealed class WotboRollbackArrow : PictureBox
    {
        private static readonly Color IconColor = Color.FromArgb(219, 228, 236);
        private static readonly Color Accent = Color.FromArgb(121, 192, 255);
        private static readonly Color DisabledIcon = Color.FromArgb(219, 228, 236);

        private const float HoverMs = 160f;
        private const float PressDownMs = 90f;
        private const float PressUpMs = 160f;
        private const float AppearMs = 210f;
        private const float RollbackHideMs = 250f;

        private readonly AnimatedValue _hoverAnim = new AnimatedValue(0f);
        private readonly AnimatedValue _pressAnim = new AnimatedValue(0f);
        private readonly AnimatedValue _appearAnim = new AnimatedValue(1f);
        private readonly AnimatedValue _rollAnim = new AnimatedValue(1f);
        private readonly Timer _animTimer;
        private bool _hidingForRollback;

        public WotboRollbackArrow()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;

            _animTimer = new Timer { Interval = 15 };
            _animTimer.Tick += OnAnimTick;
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
            if (_pressAnim.Tick()) more = true;
            if (_appearAnim.Tick()) more = true;
            if (_rollAnim.Tick()) more = true;

            if (_hidingForRollback && !_rollAnim.IsAnimating)
            {
                _hidingForRollback = false;
                Visible = false;
                return;
            }

            Invalidate();
            if (!more)
            {
                _animTimer.Stop();
            }
        }

        private void StartTimerIfAnimating()
        {
            bool any = _hoverAnim.IsAnimating
                || _pressAnim.IsAnimating
                || _appearAnim.IsAnimating
                || _rollAnim.IsAnimating;
            if (any && IsHandleCreated && Visible && !_animTimer.Enabled)
            {
                _animTimer.Start();
            }
        }

        private static float AppearOpacity(float t)
        {
            t = UiMotion.Clamp01(t);
            return t >= 0.7f ? 1f : t / 0.7f;
        }

        private static float AppearScale(float t)
        {
            t = UiMotion.Clamp01(t);
            if (t < 0.7f)
            {
                return 0.45f + (1.07f - 0.45f) * (t / 0.7f);
            }

            return 1.07f + (1f - 1.07f) * ((t - 0.7f) / 0.3f);
        }

        private static float AppearRotation(float t)
        {
            t = UiMotion.Clamp01(t);
            if (t < 0.7f)
            {
                return -28f + (3f + 28f) * (t / 0.7f);
            }

            return 3f + (0f - 3f) * ((t - 0.7f) / 0.3f);
        }

        /// <summary>
        /// Видимый откат: стрелка остаётся на 250 мс, разворачивается и
        /// плавно исчезает, после чего скрывается. При выключенных
        /// анимациях просто прячется сразу.
        /// </summary>
        public void HideAfterRollback()
        {
            if (!Visible)
            {
                return;
            }

            if (!UiMotion.Enabled || !IsHandleCreated)
            {
                Visible = false;
                return;
            }

            _hidingForRollback = true;
            _hoverAnim.Snap(0f);
            _pressAnim.Snap(0f);
            _rollAnim.Snap(0f);
            _rollAnim.Set(1f, RollbackHideMs, UiMotion.Linear);
            StartTimerIfAnimating();
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            if (_hidingForRollback)
            {
                return;
            }

            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            Graphics graphics = e.Graphics;
            float size = Math.Min(Width, Height);
            if (size <= 0f)
            {
                return;
            }

            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            bool enabled = Enabled;
            float appearT = UiMotion.Clamp01(_appearAnim.Value);
            float appearOpacity = AppearOpacity(appearT);
            float appearScale = AppearScale(appearT);
            float appearRotation = AppearRotation(appearT);
            bool hiding = _hidingForRollback;
            float rollT = hiding ? UiMotion.Clamp01(_rollAnim.Value) : 1f;
            float rollEase = UiMotion.EaseOut(rollT);
            float rollOpacity = hiding
                ? (rollT < 0.55f ? 1f : 1f - (rollT - 0.55f) / 0.45f)
                : 1f;
            float rollScale = hiding
                ? (rollT < 0.6f ? 1f : 1f - 0.35f * UiMotion.EaseOut((rollT - 0.6f) / 0.4f))
                : 1f;
            float hover = hiding ? 1f : (enabled ? UiMotion.Clamp01(_hoverAnim.Value) : 0f);
            float press = hiding || !enabled ? 0f : _pressAnim.Value;

            float centerX = Width / 2f;
            float centerY = Height / 2f;

            float backgroundScale = appearScale * rollScale * (0.7f + 0.3f * hover);
            float backgroundAlpha = 36f * hover * appearOpacity * rollOpacity;
            if (backgroundAlpha > 0.5f)
            {
                float radius = size * 0.5f * backgroundScale;
                using (var fill = new SolidBrush(Color.FromArgb(
                    (int)Math.Round(backgroundAlpha),
                    121,
                    192,
                    255)))
                {
                    graphics.FillEllipse(
                        fill,
                        centerX - radius,
                        centerY - radius,
                        radius * 2f,
                        radius * 2f);
                }
            }

            Color baseColor = enabled ? UiMotion.Mix(IconColor, Accent, hover) : DisabledIcon;
            int iconAlpha = (int)Math.Round((enabled || hiding ? 255f : 115f) * appearOpacity * rollOpacity);
            Color color = Color.FromArgb(iconAlpha, baseColor.R, baseColor.G, baseColor.B);
            float iconScale = appearScale * rollScale * (1f - 0.14f * press);
            float angle = appearRotation - 18f * hover - 20f * press - 180f * (hiding ? rollEase : 0f);

            float offsetX = (Width - size) / 2f;
            float offsetY = (Height - size) / 2f;

            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(offsetX, offsetY);
            graphics.ScaleTransform(size / 16f, size / 16f);
            graphics.TranslateTransform(8f, 8f);
            graphics.RotateTransform(angle);
            graphics.ScaleTransform(iconScale, iconScale);
            graphics.TranslateTransform(-8f, -8f);

            const float radiusArc = 3.5f;
            using (var path = new GraphicsPath())
            using (var arrowHead = new GraphicsPath())
            using (var pen = new Pen(color, 1.55f))
            using (var headPen = new Pen(color, 1.55f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                headPen.StartCap = LineCap.Round;
                headPen.EndCap = LineCap.Round;
                headPen.LineJoin = LineJoin.Round;

                // Дуга возврата в системе координат 16×16:
                // верхняя полка, полукруг справа, нижняя полка и наконечник слева.
                path.AddLine(3.1f, 5.4f, 8.6f, 5.4f);
                path.AddArc(8.6f - radiusArc, 5.4f, radiusArc * 2f, radiusArc * 2f, 270f, 180f);
                path.AddLine(8.6f, 12.4f, 6.2f, 12.4f);

                arrowHead.AddLines(new[]
                {
                    new PointF(5.9f, 2.4f),
                    new PointF(2.8f, 5.4f),
                    new PointF(5.9f, 8.4f),
                });

                graphics.DrawPath(pen, path);
                graphics.DrawPath(headPen, arrowHead);
            }

            graphics.Restore(state);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);

            if (Visible)
            {
                _hoverAnim.Snap(0f);
                _pressAnim.Snap(0f);
                if (IsHandleCreated && UiMotion.Enabled)
                {
                    _appearAnim.Snap(0f);
                    _appearAnim.Set(1f, AppearMs, UiMotion.Linear);
                    StartTimerIfAnimating();
                }
                else
                {
                    _appearAnim.Snap(1f);
                }

                Invalidate();
                return;
            }

            _hoverAnim.Snap(0f);
            _pressAnim.Snap(0f);
            _appearAnim.Snap(1f);
            if (_animTimer != null)
            {
                _animTimer.Stop();
            }

            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _hoverAnim.Snap(0f);
            _pressAnim.Snap(0f);
            if (_animTimer != null)
            {
                _animTimer.Stop();
            }

            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (Enabled && !_hidingForRollback)
            {
                _hoverAnim.Set(1f, HoverMs, UiMotion.EaseOut);
                StartTimerIfAnimating();
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hidingForRollback)
            {
                return;
            }

            _hoverAnim.Set(0f, HoverMs, UiMotion.EaseOut);
            if (_pressAnim.Value != 0f || _pressAnim.IsAnimating)
            {
                _pressAnim.Set(0f, PressUpMs, UiMotion.EaseOut);
            }

            StartTimerIfAnimating();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled && IsHandleCreated && !_hidingForRollback)
            {
                _pressAnim.Set(1f, PressDownMs, UiMotion.EaseOut);
                StartTimerIfAnimating();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && Visible && !_hidingForRollback)
            {
                _pressAnim.Set(0f, PressUpMs, UiMotion.EaseOut);
                StartTimerIfAnimating();
                Invalidate();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!_hidingForRollback && !Capture && (_pressAnim.Value != 0f || _pressAnim.IsAnimating))
            {
                _pressAnim.Set(0f, PressUpMs, UiMotion.EaseOut);
                StartTimerIfAnimating();
                Invalidate();
            }
        }
    }
}
