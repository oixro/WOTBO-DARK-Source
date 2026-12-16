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
    public sealed class UpdateChangesForm : LogDialogForm
    {
        public UpdateChangesForm(
            string windowTitle,
            string heading,
            string subtitle,
            string releaseName,
            string notes,
            bool changesAreDelta = false)
            : base(windowTitle, 560, 506)
        {
            var headingLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(48), Dpi.Px(532), Dpi.Px(24)),
                Text = heading,
                Font = LogTheme.HeadingFont(),
                ForeColor = LogTheme.TextColor,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            var subtitleLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(76), Dpi.Px(532), Dpi.Px(34)),
                Text = subtitle,
                ForeColor = LogTheme.MutedColor,
                Font = LogTheme.SmallFont(),
                BackColor = Color.Transparent,
            };

            var releaseLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(116), Dpi.Px(532), Dpi.Px(18)),
                Text = changesAreDelta
                    ? (string.IsNullOrEmpty(releaseName)
                        ? "Изменения с вашей сборки:"
                        : "Изменения с вашей сборки — " + releaseName + ":")
                    : (string.IsNullOrEmpty(releaseName)
                        ? "Изменения в этом релизе:"
                        : "Изменения в релизе " + releaseName + ":"),
                Font = LogTheme.SmallBoldFont(),
                ForeColor = LogTheme.InfoColor,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            var notesBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                Font = Dpi.CreateFont("Tahoma", 8.5f, FontStyle.Regular),
                Text = string.IsNullOrEmpty(notes) ? "Список изменений недоступен." : notes,
                TabStop = false,
            };
            Panel notesPanel = LogTheme.CreateInputPanel(notesBox, Dpi.Px(8));
            notesPanel.Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(138), Dpi.Px(532), Dpi.Px(306));

            var updateButton = LogTheme.CreateActionButton("Обновить", true, true);
            updateButton.Bounds = new Rectangle(Dpi.Px(426), Dpi.Px(460), Dpi.Px(120), Dpi.Px(28));
            updateButton.DialogResult = DialogResult.OK;

            var laterButton = LogTheme.CreateActionButton("Позже", false, true);
            laterButton.Bounds = new Rectangle(Dpi.Px(318), Dpi.Px(460), Dpi.Px(98), Dpi.Px(28));
            laterButton.DialogResult = DialogResult.Cancel;

            Controls.Add(headingLabel);
            Controls.Add(subtitleLabel);
            Controls.Add(releaseLabel);
            Controls.Add(notesPanel);
            Controls.Add(updateButton);
            Controls.Add(laterButton);

            AcceptButton = updateButton;
            CancelButton = laterButton;
        }
    }
}
