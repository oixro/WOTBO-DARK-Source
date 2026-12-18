using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Горизонтальный ползунок в тёмном стиле приложения: тонкая дорожка,
    /// заполненная часть и светлый бегунок. Нужен для лимита размера журнала.
    /// </summary>
    public sealed class DarkTrackBar : Control
    {
        private int _minimum = 0;
        private int _maximum = 100;
        private int _value = 0;
        private bool _dragging;

        public DarkTrackBar()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable,
                true);

            BackColor = Color.Transparent;
            TabStop = true;
            Cursor = SystemCursors.Hand;
            Height = Dpi.Px(22);
        }

        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return _minimum; }
            set
            {
                _minimum = value;
                if (_maximum < _minimum) _maximum = _minimum;
                Value = _value;
                Invalidate();
            }
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = value;
                if (_minimum > _maximum) _minimum = _maximum;
                Value = _value;
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_minimum, Math.Min(_maximum, value));
                if (clamped == _value)
                {
                    return;
                }

                _value = clamped;
                Invalidate();
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private RectangleF TrackArea()
        {
            int thumbRadius = Dpi.Scale(this, 6);
            int pad = thumbRadius + 1;
            float left = pad;
            float right = Math.Max(left, Width - pad - 1);
            return new RectangleF(left, 0, right - left, Height);
        }

        private float ValueToX(int value)
        {
            RectangleF area = TrackArea();
            if (_maximum <= _minimum) return area.Left;
            float fraction = (value - _minimum) / (float)(_maximum - _minimum);
            return area.Left + area.Width * fraction;
        }

        private void SetValueFromX(int x)
        {
            RectangleF area = TrackArea();
            if (area.Width <= 0)
            {
                return;
            }

            float fraction = (x - area.Left) / area.Width;
            fraction = Math.Max(0f, Math.Min(1f, fraction));
            Value = _minimum + (int)Math.Round(fraction * (_maximum - _minimum));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int lineWidth = Math.Max(2, Dpi.Scale(this, 4));
            float centerY = Height / 2f;
            RectangleF area = TrackArea();
            int thumbRadius = Dpi.Scale(this, 6);
            float thumbX = ValueToX(_value);

            using (var backPen = new Pen(LogTheme.Palette.TrackLineColor, lineWidth))
            {
                backPen.StartCap = LineCap.Round;
                backPen.EndCap = LineCap.Round;
                graphics.DrawLine(backPen, area.Left, centerY, area.Right, centerY);
            }

            if (thumbX > area.Left)
            {
                using (var activePen = new Pen(LogTheme.Palette.TrackActiveColor, lineWidth))
                {
                    activePen.StartCap = LineCap.Round;
                    activePen.EndCap = LineCap.Round;
                    graphics.DrawLine(activePen, area.Left, centerY, thumbX, centerY);
                }
            }

            var thumb = new RectangleF(
                thumbX - thumbRadius,
                centerY - thumbRadius,
                thumbRadius * 2,
                thumbRadius * 2);

            using (var fill = new SolidBrush(LogTheme.Palette.TrackThumbFill))
            using (var border = new Pen(LogTheme.Palette.TrackThumbBorder, Math.Max(1, Dpi.Scale(this, 1))))
            {
                graphics.FillEllipse(fill, thumb);
                graphics.DrawEllipse(border, thumb);
            }

            if (Focused)
            {
                var focus = Rectangle.Inflate(
                    Rectangle.Round(thumb),
                    Dpi.Scale(this, 2),
                    Dpi.Scale(this, 2));
                using (var focusPen = new Pen(LogTheme.Palette.TrackFocusColor, 1))
                {
                    focusPen.DashStyle = DashStyle.Dot;
                    graphics.DrawEllipse(focusPen, focus);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            Focus();
            _dragging = true;
            SetValueFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                SetValueFromX(e.X);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                _dragging = false;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int step = Math.Max(1, (_maximum - _minimum) / 50);
            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Down:
                    Value = _value - 1;
                    e.Handled = true;
                    break;
                case Keys.Right:
                case Keys.Up:
                    Value = _value + 1;
                    e.Handled = true;
                    break;
                case Keys.PageDown:
                    Value = _value - step;
                    e.Handled = true;
                    break;
                case Keys.PageUp:
                    Value = _value + step;
                    e.Handled = true;
                    break;
                case Keys.Home:
                    Value = _minimum;
                    e.Handled = true;
                    break;
                case Keys.End:
                    Value = _maximum;
                    e.Handled = true;
                    break;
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
