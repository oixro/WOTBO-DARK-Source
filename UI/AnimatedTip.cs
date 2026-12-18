using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Одно общее всплывающее окно-подсказка с плавным появлением и
    /// исчезновением. Через него идут и описания твиков, и подробности
    /// применённых твиков, поэтому две подсказки никогда не накладываются.
    /// </summary>
    public static class AnimatedTip
    {
        private const int FadeInMs = 140;
        private const int FadeOutMs = 90;
        private const int FrameMs = 15;

        private static TipForm _form;
        private static Timer _fadeTimer;
        private static Timer _hideTimer;
        private static readonly Stopwatch FadeClock = new Stopwatch();
        private static double _fadeFrom;
        private static double _fadeTo;
        private static int _fadeDurationMs = 1;
        private static object _owner;

        public static bool IsVisible
        {
            get { return _form != null && _form.Visible; }
        }

        /// <summary>Показать текст рядом с курсором. durationMs = 0 — без автозакрытия.</summary>
        public static void Show(object owner, string text, Point cursorPosition, int durationMs)
        {
            if (string.IsNullOrEmpty(text))
            {
                Hide(owner);
                return;
            }

            EnsureCreated();
            _owner = owner;
            _hideTimer.Stop();
            _form.Prepare(text, cursorPosition);

            if (!_form.Visible)
            {
                _form.Opacity = 0;
                _form.Show();
            }

            StartFade(_form.Opacity, 1f, FadeInMs);

            if (durationMs > 0)
            {
                _hideTimer.Interval = durationMs;
                _hideTimer.Start();
            }
        }

        /// <summary>Скрыть подсказку, только если она принадлежит этому владельцу.</summary>
        public static void Hide(object owner)
        {
            if (owner != null && _owner != null && !ReferenceEquals(_owner, owner))
            {
                return;
            }

            Hide();
        }

        public static void Hide()
        {
            if (_form == null)
            {
                return;
            }

            if (_hideTimer != null)
            {
                _hideTimer.Stop();
            }

            if (!_form.Visible)
            {
                return;
            }

            StartFade(_form.Opacity, 0f, FadeOutMs);
        }

        public static void DisposeShared()
        {
            if (_fadeTimer != null)
            {
                _fadeTimer.Stop();
                _fadeTimer.Dispose();
                _fadeTimer = null;
            }

            if (_hideTimer != null)
            {
                _hideTimer.Stop();
                _hideTimer.Dispose();
                _hideTimer = null;
            }

            if (_form != null)
            {
                _form.Dispose();
                _form = null;
            }

            _owner = null;
        }

        private static void EnsureCreated()
        {
            if (_form != null && !_form.IsDisposed)
            {
                return;
            }

            _form = new TipForm();
            _fadeTimer = new Timer { Interval = FrameMs };
            _fadeTimer.Tick += OnFadeTick;
            _hideTimer = new Timer();
            _hideTimer.Tick += delegate
            {
                _hideTimer.Stop();
                Hide();
            };
        }

        private static void StartFade(double from, double to, int durationMs)
        {
            _fadeFrom = Math.Max(0.0, Math.Min(1.0, from));
            _fadeTo = Math.Max(0.0, Math.Min(1.0, to));
            _fadeDurationMs = Math.Max(1, durationMs);
            FadeClock.Restart();
            if (_fadeTimer != null)
            {
                _fadeTimer.Start();
            }
        }

        private static void OnFadeTick(object sender, EventArgs e)
        {
            if (_form == null || _form.IsDisposed)
            {
                _fadeTimer.Stop();
                return;
            }

            float progress = Math.Min(1f, FadeClock.ElapsedMilliseconds / (float)_fadeDurationMs);
            double opacity = _fadeFrom + (_fadeTo - _fadeFrom) * progress;
            _form.Opacity = Math.Max(0.0, Math.Min(1.0, opacity));

            if (progress < 1f)
            {
                return;
            }

            _fadeTimer.Stop();
            if (_fadeTo <= 0f)
            {
                _form.Hide();
                _owner = null;
            }
        }

        private sealed class TipForm : Form
        {
            private string _text = string.Empty;
            private int _padH;
            private int _padV;

            public TipForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                BackColor = AppTheme.Palette.TipBackColor;
                ForeColor = AppTheme.Palette.TipTextColor;
                Font = Dpi.CreateFont("Tahoma", 8.5f, FontStyle.Regular);
                DoubleBuffered = true;
                SetStyle(
                    ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer,
                    true);
            }

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    // Не активировать окно и не перехватывать мышь.
                    cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020;
                    return cp;
                }
            }

            public void Prepare(string text, Point cursorPosition)
            {
                ThemePalette palette = AppTheme.Palette;
                BackColor = palette.TipBackColor;
                ForeColor = palette.TipTextColor;
                _text = text ?? string.Empty;
                _padH = Dpi.Px(10);
                _padV = Dpi.Px(8);

                Screen screen = Screen.FromPoint(cursorPosition);
                Rectangle work = screen.WorkingArea;
                int gap = Dpi.Px(8);
                int maxWidth = Math.Min(Dpi.Px(540), Math.Max(Dpi.Px(160), work.Width - Dpi.Px(32)));
                int innerMax = Math.Max(Dpi.Px(100), maxWidth - _padH * 2);
                TextFormatFlags flags = TextFormatFlags.WordBreak
                    | TextFormatFlags.TextBoxControl
                    | TextFormatFlags.NoPadding;
                Size measured = TextRenderer.MeasureText(
                    _text,
                    Font,
                    new Size(innerMax, 10000),
                    flags);

                int width = Math.Min(maxWidth, measured.Width + _padH * 2 + 3);
                int height = measured.Height + _padV * 2 + 3;
                int maxHeight = Math.Max(Dpi.Px(80), work.Height - Dpi.Px(24));
                if (height > maxHeight)
                {
                    height = maxHeight;
                }

                ClientSize = new Size(Math.Max(Dpi.Px(60), width), height);

                int x = cursorPosition.X + Dpi.Px(16);
                int y = cursorPosition.Y + Dpi.Px(18);
                if (x + Width > work.Right - gap)
                {
                    x = work.Right - gap - Width;
                }

                if (x < work.Left + gap)
                {
                    x = work.Left + gap;
                }

                if (y + Height > work.Bottom - gap)
                {
                    y = cursorPosition.Y - Height - Dpi.Px(10);
                }

                if (y < work.Top + gap)
                {
                    y = work.Top + gap;
                }

                Location = new Point(x, y);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);

                Rectangle bounds = ClientRectangle;
                using (var border = new Pen(AppTheme.Palette.TipBorderColor, 1f))
                {
                    e.Graphics.DrawRectangle(border, 0, 0, bounds.Width - 1, bounds.Height - 1);
                }

                var textRect = new Rectangle(
                    _padH,
                    _padV,
                    Math.Max(0, bounds.Width - _padH * 2),
                    Math.Max(0, bounds.Height - _padV * 2));
                TextRenderer.DrawText(
                    e.Graphics,
                    _text,
                    Font,
                    textRect,
                    ForeColor,
                    BackColor,
                    TextFormatFlags.WordBreak
                        | TextFormatFlags.TextBoxControl
                        | TextFormatFlags.NoPadding);
            }
        }
    }
}
