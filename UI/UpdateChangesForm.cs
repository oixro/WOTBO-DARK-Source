using System;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Окно «доступна новая beta-версия»: показывает, какая сборка
    /// установлена и какая доступна, список изменений релиза и кнопки
    /// «Обновить» / «Позже». Длинный список прокручивается.
    /// </summary>
    public sealed class UpdateChangesForm : Form
    {
        public UpdateChangesForm(
            string windowTitle,
            string heading,
            string subtitle,
            string releaseName,
            string notes,
            bool changesAreDelta = false)
        {
            Text = windowTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(22, 22, 22);
            ForeColor = Color.White;
            Font = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;

            ClientSize = new Size(Dpi.Px(560), Dpi.Px(470));

            var headingLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(12), Dpi.Px(532), Dpi.Px(24)),
                Text = heading,
                Font = Dpi.CreateFont("Tahoma", 11.25f, FontStyle.Bold),
                ForeColor = Color.White,
                AutoEllipsis = true,
            };

            var subtitleLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(40), Dpi.Px(532), Dpi.Px(34)),
                Text = subtitle,
                ForeColor = Color.FromArgb(190, 198, 206),
            };

            var releaseLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(80), Dpi.Px(532), Dpi.Px(18)),
                Text = changesAreDelta
                    ? (string.IsNullOrEmpty(releaseName)
                        ? "Изменения с вашей сборки:"
                        : "Изменения с вашей сборки — " + releaseName + ":")
                    : (string.IsNullOrEmpty(releaseName)
                        ? "Изменения в этом релизе:"
                        : "Изменения в релизе " + releaseName + ":"),
                Font = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Bold),
                ForeColor = Color.FromArgb(121, 192, 255),
                AutoEllipsis = true,
            };

            var notesBox = new TextBox
            {
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(102), Dpi.Px(532), Dpi.Px(306)),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BackColor = Color.FromArgb(16, 21, 26),
                ForeColor = Color.FromArgb(215, 223, 231),
                BorderStyle = BorderStyle.FixedSingle,
                Font = Dpi.CreateFont("Tahoma", 8.5f, FontStyle.Regular),
                Text = string.IsNullOrEmpty(notes) ? "Список изменений недоступен." : notes,
                TabStop = false,
            };

            var updateButton = new Button
            {
                Bounds = new Rectangle(Dpi.Px(426), Dpi.Px(424), Dpi.Px(120), Dpi.Px(28)),
                Text = "Обновить",
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(52, 78, 104),
                ForeColor = Color.White,
                Cursor = SystemCursors.Hand,
                UseVisualStyleBackColor = false,
            };
            updateButton.FlatAppearance.BorderColor = Color.FromArgb(91, 127, 160);
            updateButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(64, 95, 126);

            var laterButton = new Button
            {
                Bounds = new Rectangle(Dpi.Px(318), Dpi.Px(424), Dpi.Px(98), Dpi.Px(28)),
                Text = "Позже",
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(44, 57, 67),
                ForeColor = Color.White,
                Cursor = SystemCursors.Hand,
                UseVisualStyleBackColor = false,
            };
            laterButton.FlatAppearance.BorderColor = Color.FromArgb(70, 86, 102);
            laterButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 52, 59);

            Controls.Add(headingLabel);
            Controls.Add(subtitleLabel);
            Controls.Add(releaseLabel);
            Controls.Add(notesBox);
            Controls.Add(updateButton);
            Controls.Add(laterButton);

            AcceptButton = updateButton;
            CancelButton = laterButton;
        }
    }
}
