using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>Градиентная окраска формы WOTBO.</summary>
    public static class FormPainter
    {
        /// <summary>
        /// Высота шапки в пикселях экрана. Градиент режется по ней, а не по
        /// проценту от высоты окна: иначе при растягивании окна «шапка»
        /// растёт вместе с ним. 0 — старое поведение (10.6 %).
        /// </summary>
        public static float HeaderHeight { get; set; }

        /// <param name="split">
        /// Доля высоты, которую занимает верхняя полоса (шапка). По умолчанию
        /// 10.6 % — так окрашено главное окно.
        /// </param>
        public static void Apply(Form form, Color color1, Color color2, float split = 0.106f)
        {
            if (form == null) throw new ArgumentNullException(nameof(form));

            void OnPaint(object sender, PaintEventArgs e)
            {
                if (form.ClientRectangle == Rectangle.Empty)
                {
                    return;
                }

                float position = split;
                if (HeaderHeight > 0 && form.ClientSize.Height > 0)
                {
                    position = Math.Min(1f, HeaderHeight / form.ClientSize.Height);
                }

                using (var brush = new LinearGradientBrush(form.ClientRectangle, Color.Empty, Color.Empty, 90))
                {
                    brush.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { color1, color1, color2, color2 },
                        Positions = new[] { 0, position, position, 1 },
                    };
                    e.Graphics.FillRectangle(brush, form.ClientRectangle);
                }
            }

            form.Paint -= OnPaint;
            form.Paint += OnPaint;
            form.Invalidate();
        }

        /// <summary>
        /// Оформление основного окна в стиле вспомогательных окон WOTBO:
        /// градиентная шапка с нижней линией и тёмный фон содержимого.
        /// </summary>
        public static void ApplyThemed(Form form)
        {
            if (form == null) throw new ArgumentNullException(nameof(form));
            form.Paint -= PaintThemed;
            form.Paint += PaintThemed;
            form.Invalidate();
        }

        private static void PaintThemed(object sender, PaintEventArgs e)
        {
            Form form = sender as Form;
            if (form == null || form.ClientRectangle == Rectangle.Empty)
            {
                return;
            }

            Rectangle bounds = form.ClientRectangle;
            int header = HeaderHeight > 0
                ? Math.Min(bounds.Height, (int)Math.Round(HeaderHeight))
                : Math.Min(bounds.Height, (int)Math.Round(bounds.Height * 0.106f));

            using (var body = new SolidBrush(LogTheme.WindowBackColor))
            {
                e.Graphics.FillRectangle(body, bounds);
            }

            if (header <= 0)
            {
                return;
            }

            using (var headerBrush = new LinearGradientBrush(
                new Rectangle(0, 0, Math.Max(1, bounds.Width), header),
                LogTheme.HeaderTopColor,
                LogTheme.HeaderBottomColor,
                LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(headerBrush, 0, 0, bounds.Width, header);
            }

            using (var line = new Pen(LogTheme.HeaderBorderColor))
            {
                e.Graphics.DrawLine(line, 0, header - 1, bounds.Width, header - 1);
            }
        }
    }
}
