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
        private readonly WindowCloseButton _closeButton;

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
                ForeColor = LogTheme.HeaderTextColor,
                Font = LogTheme.TitleFont(),
                Text = title ?? string.Empty,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
            };

            _closeButton = new WindowCloseButton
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
            WindowFade.Attach(this);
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

    }
}
