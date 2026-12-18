using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using WOTBO.App;
using WOTBO.Services.Registry;
using WOTBO.UI;

namespace WOTBO
{
    /// <summary>
    /// Диалог выбора Win32PrioritySeparation в стиле WOTBO. Значение пишется
    /// в HKLM\SYSTEM\ControlSet001\Control\PriorityControl.
    /// </summary>
    public sealed class Win32PriorityForm : LogDialogForm
    {
        private const string InfoText =
            "Win32PrioritySeparation задаёт, сколько времени получают фоновые и активные " +
            "процессы. Прямо влияет на «задержку ввода».\n\n" +
            "Однозначно лучшего значения нет — пробуйте разные варианты. Перезагрузка " +
            "не требуется: можно оставить окно открытым и менять значение во время игры.\n\n" +
            "40 — максимально отзывчивый ввод ценой небольшого падения FPS.\n" +
            "21 — наиболее плавный игровой процесс.\n" +
            "21, 22, 24, 37, 38, 40 сдвигают баланс в ту или иную сторону.\n" +
            "2 — стандартное значение Windows.\n\n" +
            "Выберите значение ниже и нажмите «Применить».";

        private static readonly int[] Values = { 2, 21, 22, 24, 37, 38, 40 };

        private readonly Button[] _valueButtons;
        private int _selectedValue;

        public Win32PriorityForm()
            : base("Win32 Priority Separation", 580, 360)
        {
            int pad = Dpi.Px(14);
            int infoTop = Dpi.Px(48);
            int buttonHeight = Dpi.Px(28);

            var info = new LogTextPanel(LogTheme.BodyFont(), Dpi.Px(10))
            {
                Bounds = new Rectangle(
                    pad,
                    infoTop,
                    Math.Max(Dpi.Px(200), ClientSize.Width - pad * 2),
                    Dpi.Px(198)),
                Text = InfoText,
            };
            Controls.Add(info);

            var valueLabel = new Label
            {
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = LogTheme.MutedColor,
                Font = LogTheme.SmallBoldFont(),
                Location = new Point(pad, Dpi.Px(258)),
                Text = "Значение Win32PrioritySeparation:",
            };
            Controls.Add(valueLabel);

            _selectedValue = ReadCurrentValue();
            int gap = Dpi.Px(6);
            int valueWidth = Dpi.Px(66);
            int rowWidth = Values.Length * valueWidth + (Values.Length - 1) * gap;
            int startX = Math.Max(pad, (ClientSize.Width - rowWidth) / 2);
            int rowTop = Dpi.Px(280);
            _valueButtons = new Button[Values.Length];
            for (int i = 0; i < Values.Length; i++)
            {
                int value = Values[i];
                Button button = new Button
                {
                    Font = LogTheme.SmallBoldFont(),
                    Location = new Point(startX + i * (valueWidth + gap), rowTop),
                    Name = "priority_value_" + value,
                    Size = new Size(valueWidth, buttonHeight),
                    TabStop = false,
                    Text = value.ToString(),
                };
                LogTheme.StyleToggleButton(button, value == _selectedValue);
                button.Click += delegate { SelectValue(value); };
                _valueButtons[i] = button;
                Controls.Add(button);
            }

            int bottom = ClientSize.Height - Dpi.Px(14) - buttonHeight;
            int applyWidth = Dpi.Px(124);
            int cancelWidth = Dpi.Px(96);
            var apply = LogTheme.CreateActionButton("Применить", true, true);
            apply.Bounds = new Rectangle(
                ClientSize.Width - pad - applyWidth,
                bottom,
                applyWidth,
                buttonHeight);
            apply.Name = "priority_apply";
            apply.Click += ApplyClick;
            Controls.Add(apply);

            var cancel = LogTheme.CreateActionButton("Отмена", false, true);
            cancel.Bounds = new Rectangle(
                apply.Left - Dpi.Px(8) - cancelWidth,
                bottom,
                cancelWidth,
                buttonHeight);
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Name = "priority_cancel";
            Controls.Add(cancel);

            AcceptButton = apply;
            CancelButton = cancel;
        }

        private void SelectValue(int value)
        {
            _selectedValue = value;
            for (int i = 0; i < Values.Length; i++)
            {
                LogTheme.StyleToggleButton(_valueButtons[i], Values[i] == _selectedValue);
                _valueButtons[i].Invalidate();
            }
        }

        private static int ReadCurrentValue()
        {
            try
            {
                object raw = AppServices.Registry.GetValue(
                    RegistryHive.LocalMachine,
                    RegistryPaths.PriorityControl,
                    "Win32PrioritySeparation");
                int value;
                if (RegistryValueConvert.TryToInt32(raw, out value)
                    && Array.IndexOf(Values, value) >= 0)
                {
                    return value;
                }
            }
            catch
            {
            }

            return 40;
        }

        private void ApplyClick(object sender, EventArgs e)
        {
            int value = _selectedValue;
            try
            {
                AppServices.Registry.WriteValue(
                    RegistryHive.LocalMachine,
                    RegistryPaths.PriorityControl,
                    "Win32PrioritySeparation",
                    value,
                    RegistryValueKind.DWord);

                object raw = AppServices.Registry.GetValue(
                    RegistryHive.LocalMachine,
                    RegistryPaths.PriorityControl,
                    "Win32PrioritySeparation");
                int written;
                if (!RegistryValueConvert.TryToInt32(raw, out written) || written != value)
                {
                    WotboMessageBox.Show(
                        "Не удалось изменить Win32PrioritySeparation.\n" +
                        "Проверьте права администратора и повторите попытку.",
                        "WOTBO",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception exception)
            {
                WotboMessageBox.Show(
                    "Не удалось изменить Win32PrioritySeparation.\n\n" + exception.Message,
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
    }
}
