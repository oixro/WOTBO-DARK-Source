using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Плавный fade при смене темы: поверх окна на короткое время кладётся
    /// снимок старой темы, который плавно растворяется, открывая новую.
    /// Клики сквозь себя пропускает, чтобы не блокировать интерфейс.
    /// </summary>
    internal sealed class ThemeFadeOverlay : Control
    {
        private const int DurationMs = 220;
        private const int FrameMs = 15;
        private const string OverlayName = "theme_fade_overlay";

        private readonly Bitmap _snapshot;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly Timer _timer;

        private ThemeFadeOverlay(Bitmap snapshot)
        {
            _snapshot = snapshot;
            Name = OverlayName;
            TabStop = false;
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer,
                true);
            _timer = new Timer { Interval = FrameMs };
            _timer.Tick += OnTick;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_snapshot == null || _snapshot.Width <= 0 || _snapshot.Height <= 0)
            {
                return;
            }

            double progress = Math.Min(1.0, _clock.ElapsedMilliseconds / (double)DurationMs);
            double eased = progress * progress * (3.0 - 2.0 * progress);
            float alpha = (float)Math.Max(0.0, 1.0 - eased);
            if (alpha <= 0.001f)
            {
                Visible = false;
                return;
            }

            var matrix = new ColorMatrix { Matrix33 = alpha };
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(matrix);
                e.Graphics.DrawImage(
                    _snapshot,
                    new Rectangle(0, 0, ClientSize.Width, ClientSize.Height),
                    0,
                    0,
                    _snapshot.Width,
                    _snapshot.Height,
                    GraphicsUnit.Pixel,
                    attributes);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Фон не нужен: непрозрачность даёт сам снимок.
        }

        /// <summary>WM_NCHITTEST → HTTRANSPARENT: клики проходят под оверлей.</summary>
        protected override void WndProc(ref Message message)
        {
            const int HitTestMessage = 0x0084;
            const int Transparent = -1;
            if (message.Msg == HitTestMessage)
            {
                message.Result = (IntPtr)Transparent;
                return;
            }

            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null)
                {
                    _timer.Stop();
                    _timer.Tick -= OnTick;
                    _timer.Dispose();
                }

                if (_snapshot != null)
                {
                    _snapshot.Dispose();
                }
            }

            base.Dispose(disposing);
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_clock.ElapsedMilliseconds >= DurationMs)
            {
                Finish();
                return;
            }

            Invalidate();
        }

        /// <summary>Снять текущий вид клиентской области окна для fade.</summary>
        public static Bitmap CaptureSnapshot(Form form)
        {
            if (form == null || form.IsDisposed || form.ClientSize.Width <= 0 || form.ClientSize.Height <= 0)
            {
                return null;
            }

            try
            {
                var bitmap = new Bitmap(
                    form.ClientSize.Width,
                    form.ClientSize.Height,
                    PixelFormat.Format32bppPArgb);
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(
                        form.PointToScreen(Point.Empty),
                        Point.Empty,
                        form.ClientSize,
                        CopyPixelOperation.SourceCopy);
                }

                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private void Finish()
        {
            _timer.Stop();
            Control parent = Parent;
            if (parent != null)
            {
                parent.Controls.Remove(this);
            }

            Dispose();
        }

        public static void Stop(Form form)
        {
            if (form == null || form.IsDisposed)
            {
                return;
            }

            foreach (Control control in form.Controls)
            {
                if (string.Equals(control.Name, OverlayName, StringComparison.Ordinal))
                {
                    Control existing = control;
                    form.Controls.Remove(existing);
                    existing.Dispose();
                    return;
                }
            }
        }

        public static void Play(Form form, Bitmap snapshot)
        {
            if (form == null || form.IsDisposed || snapshot == null)
            {
                if (snapshot != null) snapshot.Dispose();
                return;
            }

            if (!UiMotion.Enabled)
            {
                snapshot.Dispose();
                return;
            }

            Stop(form);
            var overlay = new ThemeFadeOverlay(snapshot)
            {
                Bounds = form.ClientRectangle,
                TabStop = false,
            };
            form.Controls.Add(overlay);
            overlay.BringToFront();
            overlay._clock.Restart();
            overlay._timer.Start();
        }
    }
}
