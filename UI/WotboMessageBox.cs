using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>Нативный диалог WOTBO вместо стандартного MessageBox.</summary>
    public static class WotboMessageBox
    {
        public static DialogResult Show(string text)
        {
            return ShowCore(null, text, "WOTBO", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(string text, string caption)
        {
            return ShowCore(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons)
        {
            return ShowCore(null, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon)
        {
            return ShowCore(null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
        {
            return ShowCore(null, text, caption, buttons, icon, defaultButton);
        }

        public static DialogResult Show(IWin32Window owner, string text)
        {
            return ShowCore(owner, text, "WOTBO", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(IWin32Window owner, string text, string caption)
        {
            return ShowCore(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons)
        {
            return ShowCore(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(
            IWin32Window owner,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon)
        {
            return ShowCore(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1);
        }

        public static DialogResult Show(
            IWin32Window owner,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
        {
            return ShowCore(owner, text, caption, buttons, icon, defaultButton);
        }

        private static DialogResult ShowCore(
            IWin32Window owner,
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
        {
            using (var dialog = new WotboMessageBoxForm(
                text,
                string.IsNullOrEmpty(caption) ? "WOTBO" : caption,
                buttons,
                icon,
                defaultButton))
            {
                Form ownerForm = owner as Form;
                if (ownerForm == null)
                {
                    try
                    {
                        ownerForm = Form.ActiveForm;
                    }
                    catch
                    {
                    }
                }

                if (ownerForm != null
                    && !ReferenceEquals(ownerForm, dialog)
                    && ownerForm.Visible
                    && ownerForm.IsHandleCreated
                    && !ownerForm.InvokeRequired)
                {
                    return dialog.ShowDialog(ownerForm);
                }

                return dialog.ShowDialog();
            }
        }
    }

    internal sealed class WotboMessageBoxForm : LogDialogForm
    {
        private readonly string _text;
        private readonly MessageBoxButtons _buttons;
        private readonly MessageBoxIcon _icon;
        private readonly MessageBoxDefaultButton _defaultButton;
        private readonly Button _defaultButtonControl;
        private readonly DialogResult _closeResult;

        public WotboMessageBoxForm(
            string text,
            string caption,
            MessageBoxButtons buttons,
            MessageBoxIcon icon,
            MessageBoxDefaultButton defaultButton)
            : base(caption, 460, 190)
        {
            _text = text ?? string.Empty;
            _buttons = buttons;
            _icon = icon;
            _defaultButton = defaultButton;
            KeyPreview = true;

            int padding = Dpi.Px(16);
            int width = Dpi.Px(460);
            bool hasIcon = icon != MessageBoxIcon.None;
            int iconSize = hasIcon ? Dpi.Px(36) : 0;
            int iconGap = hasIcon ? Dpi.Px(12) : 0;
            int textWidth = Math.Max(Dpi.Px(160), width - padding * 2 - iconSize - iconGap);
            Font bodyFont = LogTheme.BodyFont();

            var measureFlags = TextFormatFlags.WordBreak
                | TextFormatFlags.TextBoxControl
                | TextFormatFlags.NoPadding
                | TextFormatFlags.NoPrefix;
            Size measured = TextRenderer.MeasureText(
                _text,
                bodyFont,
                new Size(textWidth, int.MaxValue),
                measureFlags);
            int textHeight = Math.Max(Dpi.Px(20), measured.Height + Dpi.Px(4));
            int maxTextHeight = Dpi.Px(400);
            bool scrollable = textHeight > maxTextHeight;
            if (scrollable)
            {
                textHeight = maxTextHeight;
            }

            int contentHeight = Math.Max(iconSize, textHeight);
            int top = Dpi.Px(48);
            int buttonHeight = Dpi.Px(28);
            int buttonTop = top + contentHeight + Dpi.Px(16);
            int height = buttonTop + buttonHeight + Dpi.Px(16);
            ClientSize = new Size(width, height);

            int textLeft = padding + iconSize + iconGap;
            if (hasIcon)
            {
                var iconView = new MessageIconView(icon)
                {
                    Bounds = new Rectangle(padding, top, iconSize, iconSize),
                };
                Controls.Add(iconView);
            }

            if (scrollable)
            {
                var panel = new LogTextPanel(bodyFont, Dpi.Px(8))
                {
                    Bounds = new Rectangle(textLeft, top, textWidth, textHeight),
                    Text = _text,
                };
                Controls.Add(panel);
            }
            else
            {
                var label = new Label
                {
                    AutoSize = false,
                    BackColor = Color.Transparent,
                    ForeColor = LogTheme.TextColor,
                    Font = bodyFont,
                    Location = new Point(textLeft, top),
                    Size = new Size(textWidth, textHeight),
                    Text = _text,
                    UseMnemonic = false,
                };
                Controls.Add(label);
            }

            var specs = BuildButtonSpecs(buttons);
            int defaultIndex = ResolveDefaultIndex(specs.Count);
            if (defaultIndex < 0) defaultIndex = 0;

            int gap = Dpi.Px(8);
            int[] widths = new int[specs.Count];
            int total = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                int widthText = TextRenderer.MeasureText(specs[i].Text, LogTheme.SmallBoldFont()).Width;
                widths[i] = Math.Max(Dpi.Px(88), widthText + Dpi.Px(28));
                total += widths[i];
            }

            total += gap * Math.Max(0, specs.Count - 1);
            int x = Math.Max(padding, width - padding - total);
            Button[] created = new Button[specs.Count];
            for (int i = 0; i < specs.Count; i++)
            {
                ButtonSpec spec = specs[i];
                Button button = LogTheme.CreateActionButton(spec.Text, i == defaultIndex, true);
                button.Bounds = new Rectangle(x, buttonTop, widths[i], buttonHeight);
                button.DialogResult = spec.Result;
                button.Name = "msg_button_" + i;
                Controls.Add(button);
                created[i] = button;
                x += widths[i] + gap;
            }

            if (created.Length > 0)
            {
                _defaultButtonControl = created[defaultIndex];
                AcceptButton = _defaultButtonControl;

                int cancelIndex = FindResultIndex(specs, DialogResult.Cancel);
                if (cancelIndex < 0) cancelIndex = FindResultIndex(specs, DialogResult.No);
                if (cancelIndex < 0) cancelIndex = defaultIndex;
                CancelButton = created[cancelIndex];
            }

            _closeResult = ResolveCloseResult(buttons);
            FormClosing += OnBoxFormClosing;
            Shown += delegate
            {
                if (_defaultButtonControl != null && !_defaultButtonControl.IsDisposed)
                {
                    _defaultButtonControl.Focus();
                }
            };
        }

        private void OnBoxFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!e.Cancel && DialogResult == DialogResult.None)
            {
                DialogResult = _closeResult;
            }
        }

        private int ResolveDefaultIndex(int count)
        {
            if (count <= 0) return -1;
            int index;
            switch (_defaultButton)
            {
                case MessageBoxDefaultButton.Button2: index = 1; break;
                case MessageBoxDefaultButton.Button3: index = 2; break;
                default: index = 0; break;
            }

            if (index >= count) index = count - 1;
            return index;
        }

        private static int FindResultIndex(List<ButtonSpec> specs, DialogResult result)
        {
            for (int i = 0; i < specs.Count; i++)
            {
                if (specs[i].Result == result) return i;
            }

            return -1;
        }

        private static DialogResult ResolveCloseResult(MessageBoxButtons buttons)
        {
            switch (buttons)
            {
                case MessageBoxButtons.OKCancel:
                case MessageBoxButtons.YesNoCancel:
                case MessageBoxButtons.RetryCancel:
                    return DialogResult.Cancel;
                case MessageBoxButtons.YesNo:
                    return DialogResult.No;
                case MessageBoxButtons.AbortRetryIgnore:
                    return DialogResult.Abort;
                default:
                    return DialogResult.OK;
            }
        }

        private static List<ButtonSpec> BuildButtonSpecs(MessageBoxButtons buttons)
        {
            var specs = new List<ButtonSpec>();
            switch (buttons)
            {
                case MessageBoxButtons.OKCancel:
                    specs.Add(new ButtonSpec("ОК", DialogResult.OK));
                    specs.Add(new ButtonSpec("Отмена", DialogResult.Cancel));
                    break;
                case MessageBoxButtons.YesNo:
                    specs.Add(new ButtonSpec("Да", DialogResult.Yes));
                    specs.Add(new ButtonSpec("Нет", DialogResult.No));
                    break;
                case MessageBoxButtons.YesNoCancel:
                    specs.Add(new ButtonSpec("Да", DialogResult.Yes));
                    specs.Add(new ButtonSpec("Нет", DialogResult.No));
                    specs.Add(new ButtonSpec("Отмена", DialogResult.Cancel));
                    break;
                case MessageBoxButtons.RetryCancel:
                    specs.Add(new ButtonSpec("Повторить", DialogResult.Retry));
                    specs.Add(new ButtonSpec("Отмена", DialogResult.Cancel));
                    break;
                case MessageBoxButtons.AbortRetryIgnore:
                    specs.Add(new ButtonSpec("Прервать", DialogResult.Abort));
                    specs.Add(new ButtonSpec("Повторить", DialogResult.Retry));
                    specs.Add(new ButtonSpec("Пропустить", DialogResult.Ignore));
                    break;
                default:
                    specs.Add(new ButtonSpec("ОК", DialogResult.OK));
                    break;
            }

            return specs;
        }

        private sealed class ButtonSpec
        {
            public ButtonSpec(string text, DialogResult result)
            {
                Text = text;
                Result = result;
            }

            public string Text { get; private set; }

            public DialogResult Result { get; private set; }
        }

        private sealed class MessageIconView : Control
        {
            private readonly MessageBoxIcon _icon;
            private readonly Font _glyphFont;

            public MessageIconView(MessageBoxIcon icon)
            {
                _icon = icon;
                _glyphFont = Dpi.CreateFont("Tahoma", 14f, FontStyle.Bold);
                SetStyle(
                    ControlStyles.UserPaint
                    | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.SupportsTransparentBackColor,
                    true);
                BackColor = Color.Transparent;
                TabStop = false;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && _glyphFont != null)
                {
                    _glyphFont.Dispose();
                }

                base.Dispose(disposing);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                // Прозрачный фон: рисуем только круг с символом.
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                Color fill;
                string glyph;
                switch (_icon)
                {
                    case MessageBoxIcon.Hand:
                        fill = LogTheme.ErrorColor;
                        glyph = "×";
                        break;
                    case MessageBoxIcon.Exclamation:
                        fill = LogTheme.WarnColor;
                        glyph = "!";
                        break;
                    case MessageBoxIcon.Asterisk:
                        fill = LogTheme.InfoColor;
                        glyph = "i";
                        break;
                    case MessageBoxIcon.Question:
                        fill = LogTheme.InfoColor;
                        glyph = "?";
                        break;
                    default:
                        return;
                }

                float size = Math.Min(Width, Height);
                float pad = Math.Max(1f, size * 0.04f);
                using (var brush = new SolidBrush(fill))
                {
                    g.FillEllipse(brush, pad, pad, size - pad * 2f, size - pad * 2f);
                }

                var bounds = new Rectangle(0, 0, Width, Height);
                TextRenderer.DrawText(
                    g,
                    glyph,
                    _glyphFont,
                    bounds,
                    Color.White,
                    TextFormatFlags.HorizontalCenter
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.SingleLine
                        | TextFormatFlags.NoPadding);
            }
        }
    }
}
