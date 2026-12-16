using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Панель со списком твиков. Рисует собственный фон цвета содержимого
    /// окон WOTBO, чтобы прокрутка и анимация появления шли без артефактов
    /// и совпадали с фоном основного окна.
    /// </summary>
    public sealed class ScrollPanel : Panel
    {
        public ScrollPanel()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.AllPaintingInWmPaint,
                true);

            DoubleBuffered = true;
            BackColor = LogTheme.WindowBackColor;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Rectangle bounds = ClientRectangle;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                return;
            }

            using (var brush = new SolidBrush(LogTheme.WindowBackColor))
            {
                e.Graphics.FillRectangle(brush, bounds);
            }
        }
    }
}
