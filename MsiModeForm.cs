using System;
using System.Drawing;
using System.Windows.Forms;
using WOTBO.UI;

namespace WOTBO
{
    /// <summary>
    /// Подсказка к MSI Mode: открывается вместе с MSI_util_v3 и остаётся
    /// поверх окон, пока пользователь настраивает устройства.
    /// </summary>
    public sealed class MsiModeForm : LogDialogForm
    {
        private const string HintText =
            "1. В MSI_util посмотрите графу IRQ: число с минусом (-x) — устройство уже " +
            "в MSI/MSI-X, обычное число — line-based.\n\n" +
            "2. NVMe всегда работает в MSI-X. В MSI-X также могут работать SATA Intel, " +
            "сетевые Intel/Realtek, Wi-Fi/Bluetooth и USB-хабы.\n\n" +
            "3. Универсальная настройка: у всех устройств приоритет Undefined, у всех " +
            "USB-хабов limit = 1. У NVMe limit всегда 2048.\n\n" +
            "4. Видеокарты RTX 5000: приоритет High (не обязательно, с Undefined результат " +
            "тот же) и limit 2048. Для AMD — так же, если в графе max limit стоит число, " +
            "отличное от 1.\n\n" +
            "5. Если в строке Supported modes есть MSI — переводите устройство в MSI.\n\n" +
            "6. Всегда ставьте актуальные чипсетные INF-драйверы и свежие драйверы " +
            "сетевых карт и Wi-Fi/Bluetooth.\n\n" +
            "● Примените настройки кнопкой «Apply» в правом верхнем углу MSI_util " +
            "и перезагрузите ПК.";

        public MsiModeForm()
            : base("Режим MSI", 660, 490)
        {
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;

            int pad = Dpi.Px(14);
            int infoTop = Dpi.Px(48);
            int buttonHeight = Dpi.Px(28);
            int bottom = ClientSize.Height - Dpi.Px(14) - buttonHeight;
            int infoHeight = Math.Max(Dpi.Px(120), bottom - Dpi.Px(16) - infoTop);

            var info = new LogTextPanel(LogTheme.BodyFont(), Dpi.Px(10))
            {
                Bounds = new Rectangle(
                    pad,
                    infoTop,
                    Math.Max(Dpi.Px(200), ClientSize.Width - pad * 2),
                    infoHeight),
                Text = HintText,
            };
            Controls.Add(info);

            int buttonWidth = Dpi.Px(112);
            var ok = LogTheme.CreateActionButton("Понятно", true, true);
            ok.Bounds = new Rectangle(
                ClientSize.Width - pad - buttonWidth,
                bottom,
                buttonWidth,
                buttonHeight);
            ok.DialogResult = DialogResult.OK;
            ok.Name = "msi_ok";
            Controls.Add(ok);

            AcceptButton = ok;
            CancelButton = ok;
        }
    }
}
