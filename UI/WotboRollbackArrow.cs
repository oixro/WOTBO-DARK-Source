using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Кнопка отката твика: дуга возврата рисуется вектором, поэтому остаётся
    /// чёткой при любом масштабе интерфейса. Наведение подсвечивает стрелку
    /// голубым и добавляет мягкую круглую подложку; кнопка занимает тот же
    /// слот 15×15, что и прежняя картинка, поэтому раскладка строк не меняется.
    /// </summary>
    public sealed class WotboRollbackArrow : PictureBox
    {
        private static readonly Color IconColor = Color.FromArgb(219, 228, 236);
        private static readonly Color Accent = Color.FromArgb(121, 192, 255);
        private static readonly Color HoverFill = Color.FromArgb(36, 121, 192, 255);
        private static readonly Color DisabledIcon = Color.FromArgb(115, 219, 228, 236);

        private bool _hover;

        public WotboRollbackArrow()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            Graphics graphics = e.Graphics;
            float size = Math.Min(Width, Height);
            if (size <= 0f)
            {
                return;
            }

            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            if (_hover && Enabled)
            {
                using (var fill = new SolidBrush(HoverFill))
                {
                    graphics.FillEllipse(fill, 0f, 0f, size, size);
                }
            }

            float offsetX = (Width - size) / 2f;
            float offsetY = (Height - size) / 2f;
            float scale = size / 16f;

            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(offsetX, offsetY);
            graphics.ScaleTransform(scale, scale);

            Color color = !Enabled ? DisabledIcon : (_hover ? Accent : IconColor);
            const float radius = 3.5f;
            using (var path = new GraphicsPath())
            using (var arrowHead = new GraphicsPath())
            using (var pen = new Pen(color, 1.55f))
            using (var headPen = new Pen(color, 1.55f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                headPen.StartCap = LineCap.Round;
                headPen.EndCap = LineCap.Round;
                headPen.LineJoin = LineJoin.Round;

                // Дуга возврата в системе координат 16×16:
                // верхняя полка, полукруг справа, нижняя полка и наконечник слева.
                path.AddLine(3.1f, 5.4f, 8.6f, 5.4f);
                path.AddArc(8.6f - radius, 5.4f, radius * 2f, radius * 2f, 270f, 180f);
                path.AddLine(8.6f, 12.4f, 6.2f, 12.4f);

                arrowHead.AddLines(new[]
                {
                    new PointF(5.9f, 2.4f),
                    new PointF(2.8f, 5.4f),
                    new PointF(5.9f, 8.4f),
                });

                graphics.DrawPath(pen, path);
                graphics.DrawPath(headPen, arrowHead);
            }

            graphics.Restore(state);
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
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible)
            {
                _hover = false;
            }

            Invalidate();
        }
    }
}
