using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Плавное появление окна: opacity 0 → 1 за ~170 мс. Подключается
    /// к любому Form через <see cref="Attach"/>; при выключенных анимациях
    /// или в неинтерактивном режиме окно показывается сразу.
    /// </summary>
    internal sealed class WindowFade : IDisposable
    {
        private const int OpenMs = 170;
        private const int FrameMs = 15;

        private readonly Form _form;
        private readonly Timer _timer;
        private readonly Stopwatch _clock = new Stopwatch();
        private bool _prepared;

        private WindowFade(Form form)
        {
            _form = form;
            _timer = new Timer { Interval = FrameMs };
            _timer.Tick += OnTick;
        }

        /// <summary>Подключить fade-in к форме (вызывать из конструктора).</summary>
        public static void Attach(Form form)
        {
            if (form == null)
            {
                return;
            }

            var fade = new WindowFade(form);
            form.Load += delegate { fade.Prepare(); };
            form.Shown += delegate { fade.Play(); };
            form.FormClosed += delegate { fade.Dispose(); };
        }

        private bool CanAnimate
        {
            get
            {
                return UiMotion.Enabled
                    && SystemInformation.UserInteractive
                    && _form != null
                    && !_form.IsDisposed
                    && !_form.Disposing;
            }
        }

        private void Prepare()
        {
            if (!CanAnimate)
            {
                _form.Opacity = 1;
                return;
            }

            _prepared = true;
            _form.Opacity = 0;
        }

        private void Play()
        {
            if (!_prepared || !CanAnimate)
            {
                if (_form != null && !_form.IsDisposed)
                {
                    _form.Opacity = 1;
                }

                return;
            }

            _prepared = false;
            _form.Opacity = 0;
            _clock.Restart();
            _timer.Start();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_form == null || _form.IsDisposed || _form.Disposing)
            {
                _timer.Stop();
                return;
            }

            double progress = Math.Min(1.0, _clock.ElapsedMilliseconds / (double)OpenMs);
            double eased = progress * progress * (3.0 - 2.0 * progress);
            _form.Opacity = Math.Max(0.0, Math.Min(1.0, eased));

            if (progress >= 1.0)
            {
                _timer.Stop();
                _form.Opacity = 1;
            }
        }

        public void Dispose()
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer.Tick -= OnTick;
                _timer.Dispose();
            }
        }
    }
}
