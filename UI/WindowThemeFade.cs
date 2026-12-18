using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Смена темы через плавное затухание самого окна: opacity 1 → 0,
    /// применение новой темы при полностью прозрачном окне и обратный
    /// fade 0 → 1. Не использует снимки экрана, поэтому не даёт вспышек
    /// и артефактов.
    /// </summary>
    internal sealed class WindowThemeFade : IDisposable
    {
        private const int FadeOutMs = 120;
        private const int FadeInMs = 170;
        private const int FrameMs = 15;

        private readonly Form _form;
        private readonly Timer _timer;
        private readonly Stopwatch _clock = new Stopwatch();

        private Action _change;
        private double _from;
        private double _to = 1;
        private int _duration = 1;
        private bool _fadeOutPhase;
        private bool _running;

        public WindowThemeFade(Form form)
        {
            if (form == null) throw new ArgumentNullException(nameof(form));
            _form = form;
            _timer = new Timer { Interval = FrameMs };
            _timer.Tick += OnTick;
        }

        public bool IsRunning
        {
            get { return _running; }
        }

        /// <summary>
        /// Запустить переход: fade out → change() при opacity 0 → fade in.
        /// Если анимации выключены или окно не готово, change() вызывается сразу.
        /// </summary>
        public void Start(Action change)
        {
            if (_form.IsDisposed)
            {
                if (change != null) change();
                return;
            }

            if (_running)
            {
                return;
            }

            if (!UiMotion.Enabled || !_form.IsHandleCreated || !_form.Visible)
            {
                if (change != null) change();
                return;
            }

            _change = change;
            _fadeOutPhase = true;
            _running = true;
            _from = Clamp(_form.Opacity);
            _to = 0;
            _duration = FadeOutMs;
            _clock.Restart();
            _timer.Start();
        }

        public void Cancel()
        {
            if (_timer != null)
            {
                _timer.Stop();
            }

            _running = false;
            _fadeOutPhase = false;
            _change = null;
        }

        public void Dispose()
        {
            Cancel();
            if (_timer != null)
            {
                _timer.Tick -= OnTick;
                _timer.Dispose();
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_form.IsDisposed || _form.Disposing)
            {
                Cancel();
                return;
            }

            double progress = Math.Min(1.0, _clock.ElapsedMilliseconds / (double)_duration);
            double eased = progress * progress * (3.0 - 2.0 * progress);
            double opacity = _from + (_to - _from) * eased;
            _form.Opacity = Clamp(opacity);

            if (progress < 1.0)
            {
                return;
            }

            if (_fadeOutPhase)
            {
                _fadeOutPhase = false;
                _form.Opacity = 0;
                Action change = _change;
                _change = null;
                try
                {
                    if (change != null)
                    {
                        change();
                    }
                }
                finally
                {
                    if (!_form.IsDisposed && !_form.Disposing)
                    {
                        // Перерисовать уже новую тему, пока окно полностью прозрачно,
                        // чтобы fade-in начался сразу с готового кадра.
                        _form.Opacity = 0;
                        try
                        {
                            _form.Refresh();
                        }
                        catch
                        {
                        }

                        _from = 0;
                        _to = 1;
                        _duration = FadeInMs;
                        _clock.Restart();
                    }
                }

                if (_form.IsDisposed || _form.Disposing)
                {
                    Cancel();
                }

                return;
            }

            _timer.Stop();
            _running = false;
            _form.Opacity = 1;
        }

        private static double Clamp(double value)
        {
            if (value < 0.0) return 0.0;
            if (value > 1.0) return 1.0;
            return value;
        }
    }
}
