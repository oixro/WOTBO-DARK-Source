using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Полоса прогресса в палитре журнала: тёмная дорожка, тонкая рамка
    /// и сине-стальная заливка вместо системного зелёного ProgressBar.
    /// </summary>
    internal sealed class LogProgressBar : Control
    {
        private readonly Timer _timer;
        private int _minimum;
        private int _maximum = 100;
        private int _value;
        private ProgressBarStyle _style = ProgressBarStyle.Continuous;
        private int _marqueeOffset;

        public LogProgressBar()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);
            BackColor = LogTheme.WindowBackColor;
            TabStop = false;

            _timer = new Timer { Interval = 30 };
            _timer.Tick += delegate
            {
                _marqueeOffset = (_marqueeOffset + 3) % Math.Max(1, ClientSize.Width + Dpi.Px(64));
                Invalidate();
            };
        }

        public int Minimum
        {
            get { return _minimum; }
            set
            {
                _minimum = value;
                if (_maximum < _minimum + 1)
                {
                    _maximum = _minimum + 1;
                }

                Invalidate();
            }
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = Math.Max(_minimum + 1, value);
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                _value = Math.Max(_minimum, Math.Min(_maximum, value));
                Invalidate();
            }
        }

        public ProgressBarStyle Style
        {
            get { return _style; }
            set
            {
                _style = value;
                UpdateTimer();
                Invalidate();
            }
        }

        /// <summary>Совместимость с прежним кодом форм (скорость анимации).</summary>
        public int MarqueeAnimationSpeed { get; set; }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateTimer();
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            UpdateTimer();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _timer.Stop();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
            }

            base.Dispose(disposing);
        }

        private void UpdateTimer()
        {
            if (_style == ProgressBarStyle.Marquee && Visible && IsHandleCreated && !IsDisposed)
            {
                if (!_timer.Enabled)
                {
                    _timer.Start();
                }
            }
            else
            {
                _timer.Stop();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Rectangle bounds = ClientRectangle;
            if (bounds.Width <= 2 || bounds.Height <= 2)
            {
                return;
            }

            using (var back = new SolidBrush(LogTheme.InputBackColor))
            {
                g.FillRectangle(back, bounds);
            }

            Rectangle inner = new Rectangle(1, 1, bounds.Width - 3, bounds.Height - 3);
            if (inner.Width <= 0 || inner.Height <= 0)
            {
                return;
            }

            if (_style == ProgressBarStyle.Marquee)
            {
                int segment = Math.Max(Dpi.Px(54), inner.Width / 4);
                int travel = inner.Width + segment;
                int left = inner.Left + (_marqueeOffset % Math.Max(1, travel)) - segment;
                Rectangle fill = Rectangle.Intersect(inner, new Rectangle(left, inner.Top, segment, inner.Height));
                if (fill.Width > 0)
                {
                    using (var brush = new LinearGradientBrush(
                        fill,
                        LogTheme.ActionBackColor,
                        LogTheme.ActionBorderColor,
                        LinearGradientMode.Horizontal))
                    {
                        g.FillRectangle(brush, fill);
                    }
                }
            }
            else
            {
                int range = Math.Max(1, _maximum - _minimum);
                double fraction = (_value - _minimum) / (double)range;
                fraction = Math.Max(0.0, Math.Min(1.0, fraction));
                int width = (int)Math.Round(inner.Width * fraction);
                if (width > 0)
                {
                    var fill = new Rectangle(inner.Left, inner.Top, width, inner.Height);
                    using (var brush = new LinearGradientBrush(
                        fill,
                        LogTheme.ActionBorderColor,
                        LogTheme.InfoColor,
                        LinearGradientMode.Horizontal))
                    {
                        g.FillRectangle(brush, fill);
                    }
                }
            }

            using (var pen = new Pen(LogTheme.FieldBorderColor))
            {
                g.DrawRectangle(pen, 0, 0, bounds.Width - 1, bounds.Height - 1);
            }
        }
    }
}
