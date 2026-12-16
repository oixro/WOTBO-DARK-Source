using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WOTBO.App;

namespace WOTBO.UI
{
    /// <summary>
    /// Базовое вспомогательное окно в стиле журнала WOTBO: без системной
    /// рамки, с градиентной шапкой, кнопкой закрытия и фоном журнала.
    /// </summary>
    public class LogDialogForm : ShadowForm
    {
        private const int HeaderHeightDesign = 36;
        private const int CloseWidthDesign = 40;

        private readonly Panel _header;
        private readonly Label _title;
        private readonly DialogCloseButton _closeButton;

        public LogDialogForm(string title, int width, int height)
        {
            Text = title ?? string.Empty;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = LogTheme.WindowBackColor;
            ForeColor = LogTheme.TextColor;
            Font = LogTheme.BodyFont();
            ClientSize = new Size(Dpi.Px(width), Dpi.Px(height));
            Resizable = false;

            AppIcon.Apply(this);

            _header = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(ClientSize.Width, Dpi.Px(HeaderHeightDesign)),
            };
            _header.Paint += PaintHeader;

            _title = new Label
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                ForeColor = Color.White,
                Font = LogTheme.TitleFont(),
                Text = title ?? string.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
            };

            _closeButton = new DialogCloseButton
            {
                Name = "dialog_close",
                AccessibleName = "Закрыть",
            };
            _closeButton.Activated += delegate { Close(); };

            _header.Controls.Add(_title);
            _header.Controls.Add(_closeButton);
            Controls.Add(_header);
            WindowDragBehavior.Attach(new Control[] { _header, _title });

            Resize += delegate { LayoutHeader(); };
            LayoutHeader();
        }

        /// <summary>Верхняя координата содержимого под шапкой.</summary>
        protected int ContentTop
        {
            get { return Dpi.Px(HeaderHeightDesign); }
        }

        /// <summary>Кнопка закрытия в шапке (например, блокируется на время работы).</summary>
        protected bool CloseButtonEnabled
        {
            get { return _closeButton.Enabled; }
            set { _closeButton.Enabled = value; }
        }

        protected void LayoutHeader()
        {
            if (_header == null)
            {
                return;
            }

            int width = ClientSize.Width;
            _header.Bounds = new Rectangle(0, 0, width, Dpi.Px(HeaderHeightDesign));
            _title.Bounds = new Rectangle(
                Dpi.Px(13),
                0,
                Math.Max(Dpi.Px(40), width - Dpi.Px(CloseWidthDesign) - Dpi.Px(17)),
                Dpi.Px(HeaderHeightDesign));
            _closeButton.Bounds = new Rectangle(
                width - Dpi.Px(CloseWidthDesign),
                0,
                Dpi.Px(CloseWidthDesign),
                Dpi.Px(HeaderHeightDesign));
            _header.Invalidate();
        }

        private void PaintHeader(object sender, PaintEventArgs e)
        {
            Rectangle bounds = _header.ClientRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            using (var brush = new LinearGradientBrush(
                bounds, LogTheme.HeaderTopColor, LogTheme.HeaderBottomColor, LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, bounds);
            }

            using (var pen = new Pen(LogTheme.HeaderBorderColor))
            {
                e.Graphics.DrawLine(pen, 0, bounds.Height - 1, bounds.Width, bounds.Height - 1);
            }
        }

        /// <summary>Кнопка-крестик в шапке, нарисованная как в окне журнала.</summary>
        private sealed class DialogCloseButton : Control
        {
            private bool _hover;
            private bool _pressed;

            public DialogCloseButton()
            {
                SetStyle(
                    ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.SupportsTransparentBackColor
                    | ControlStyles.Selectable,
                    true);
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                TabStop = true;
            }

            public event EventHandler Activated;

            private void Activate()
            {
                if (!Enabled)
                {
                    return;
                }

                EventHandler handler = Activated;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }

            protected override void OnEnabledChanged(EventArgs e)
            {
                base.OnEnabledChanged(e);
                _hover = false;
                _pressed = false;
                Cursor = Enabled ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                using (var brush = new LinearGradientBrush(
                    ClientRectangle, LogTheme.HeaderTopColor, LogTheme.HeaderBottomColor, LinearGradientMode.Vertical))
                {
                    e.Graphics.FillRectangle(brush, ClientRectangle);
                }

                using (var pen = new Pen(LogTheme.HeaderBorderColor))
                {
                    e.Graphics.DrawLine(
                        pen,
                        0,
                        ClientRectangle.Height - 1,
                        ClientRectangle.Width,
                        ClientRectangle.Height - 1);
                }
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
                _pressed = false;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || !Enabled)
                {
                    return;
                }

                Focus();
                _pressed = true;
                Invalidate();
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button != MouseButtons.Left || !_pressed)
                {
                    return;
                }

                _pressed = false;
                if (ClientRectangle.Contains(e.Location))
                {
                    Activate();
                }

                Invalidate();
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!Capture)
                {
                    _pressed = false;
                }

                Invalidate();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
                {
                    e.Handled = true;
                    Activate();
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

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;

                if (Enabled && (_hover || _pressed))
                {
                    Color hoverBack = _pressed
                        ? Color.FromArgb(150, 52, 52)
                        : Color.FromArgb(180, 70, 70);
                    using (var brush = new SolidBrush(hoverBack))
                    {
                        g.FillRectangle(brush, ClientRectangle);
                    }
                }

                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color iconColor;
                if (!Enabled)
                {
                    iconColor = Color.FromArgb(95, 108, 120);
                }
                else if (_hover || _pressed)
                {
                    iconColor = Color.White;
                }
                else
                {
                    iconColor = Color.FromArgb(205, 215, 225);
                }

                float s = Math.Min(Width, Height) / 36f;
                if (s <= 0f)
                {
                    return;
                }

                using (var pen = new Pen(iconColor, Math.Max(1.4f, 1.8f * s)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    GraphicsState state = g.Save();
                    g.TranslateTransform(Width / 2f, Height / 2f);
                    g.DrawLine(pen, -5.5f * s, -5.5f * s, 5.5f * s, 5.5f * s);
                    g.DrawLine(pen, 5.5f * s, -5.5f * s, -5.5f * s, 5.5f * s);
                    g.Restore(state);
                }

                if (Focused && Enabled)
                {
                    var focus = Rectangle.Inflate(ClientRectangle, -Dpi.Px(3), -Dpi.Px(3));
                    using (var focusPen = new Pen(LogTheme.InfoColor, 1f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        g.DrawRectangle(focusPen, focus);
                    }
                }
            }
        }
    }
}
