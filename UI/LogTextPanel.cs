using System;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Тёмная многострочная текстовая область с фирменной полосой прокрутки
    /// WOTBO (PanelScroller/ScrollThumb) вместо системной белой полосы.
    /// Используется в окнах, оформленных в стиле журнала.
    /// </summary>
    internal sealed class LogTextPanel : Panel
    {
        private readonly Label _label;
        private readonly PanelScroller _scroller;
        private readonly int _padding;

        public LogTextPanel(Font font, int padding)
        {
            _padding = Math.Max(1, padding);
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = LogTheme.InputBackColor;
            ForeColor = LogTheme.TextColor;

            _label = new Label
            {
                AutoSize = true,
                BackColor = LogTheme.InputBackColor,
                ForeColor = LogTheme.TextColor,
                Font = font,
                UseMnemonic = false,
                TabStop = false,
                Location = new Point(_padding, _padding),
                MaximumSize = new Size(100, 0),
            };
            Controls.Add(_label);

            _scroller = new PanelScroller(this);
            SizeChanged += delegate { UpdateLabelWidth(); };
            UpdateLabelWidth();
        }

        public override string Text
        {
            get { return _label.Text; }
            set
            {
                string text = value ?? string.Empty;
                if (string.Equals(_label.Text, text, StringComparison.Ordinal))
                {
                    return;
                }

                _label.Text = text;
                UpdateLabelWidth();
                _scroller.ScrollToBottom();
                Invalidate();
            }
        }

        public void ScrollToBottom()
        {
            _scroller.ScrollToBottom();
        }

        public void ScrollToTop()
        {
            _scroller.ScrollToTop();
        }

        private void UpdateLabelWidth()
        {
            int width = ClientSize.Width - _padding * 2 - Dpi.Px(10);
            if (width < Dpi.Px(40))
            {
                width = Dpi.Px(40);
            }

            _label.MaximumSize = new Size(width, 0);
            _label.Location = new Point(_padding, _padding);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(LogTheme.FieldBorderColor))
            {
                e.Graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    Math.Max(0, ClientSize.Width - 1),
                    Math.Max(0, ClientSize.Height - 1));
            }
        }
    }
}
