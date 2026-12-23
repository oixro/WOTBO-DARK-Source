using System;
using System.Drawing;
using System.Windows.Forms;
using WOTBO.App;

namespace WOTBO.UI
{
    /// <summary>
    /// Масштабирование координат, которые заданы в коде.
    /// WinForms сам масштабирует дизайнерские контролы, но новые точки
    /// и панели нужно пересчитывать из 96 DPI в текущий.
    /// </summary>
    public static class Dpi
    {
        private static Control _reference;
        private static float _designWidth;
        private static float _referenceWidth;
        private static float? _userScale;
        private static float? _systemScale;

        /// <summary>
        /// Системный масштаб Windows (1.0 = 100 %, 1.75 = 175 %), без
        /// пользовательской настройки WOTBO.
        /// </summary>
        public static float SystemScale
        {
            get
            {
                if (_systemScale == null)
                {
                    try
                    {
                        using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                        {
                            _systemScale = graphics.DpiX / 96f;
                        }
                    }
                    catch
                    {
                        _systemScale = 1f;
                    }
                }

                return _systemScale.Value;
            }
        }

        /// <summary>Системный масштаб Windows в процентах (100, 125, 175…).</summary>
        public static int SystemScalePercent
        {
            get { return (int)Math.Round(SystemScale * 100f); }
        }

        /// <summary>Итоговый масштаб окна: Windows × настройка WOTBO.</summary>
        public static float EffectiveScale
        {
            get { return SystemScale * UserScale; }
        }

        /// <summary>Итоговый масштаб в процентах для показа в настройках.</summary>
        public static int EffectiveScalePercent(int choicePercent)
        {
            return (int)Math.Round(
                SystemScalePercent * choicePercent / 100.0,
                MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// Пользовательский масштаб интерфейса из настроек (1.0 = 100 %).
        /// Меняется на лету через <see cref="SetUserScale"/>.
        /// </summary>
        public static float UserScale
        {
            get
            {
                if (_userScale == null)
                {
                    _userScale = AppSettings.UiScalePercent / 100f;
                }

                return _userScale.Value;
            }
        }

        /// <summary>
        /// Обновить пользовательский масштаб без перезапуска: сбрасывает
        /// кэш итогового масштаба, чтобы дальнейшие Dpi.Px/GetFonts считались
        /// уже по новому значению.
        /// </summary>
        public static void SetUserScale(float scale)
        {
            if (scale <= 0f)
            {
                scale = 1f;
            }

            _userScale = scale;
            _screenFactor = null;
        }

        /// <summary>Размер шрифта в пунктах с учётом пользовательского масштаба.</summary>
        public static float FontPoints(float points)
        {
            return points * UserScale;
        }

        /// <summary>
        /// Масштабирует шрифты дизайнерской формы после <see cref="Control.Scale"/>:
        /// Control.Scale меняет только размеры, а размер текста остаётся прежним.
        /// Наследуемые шрифты не трогаем — они меняются вместе с родителем.
        /// </summary>
        public static void ScaleFonts(Control root, float factor)
        {
            if (root == null || Math.Abs(factor - 1f) < 0.001f)
            {
                return;
            }

            if (root.Font != null)
            {
                root.Font = ScaleFont(root.Font, factor);
            }

            ScaleChildFonts(root, factor);
        }

        private static void ScaleChildFonts(Control parent, float factor)
        {
            System.Drawing.Font parentFont = parent.Font;
            foreach (Control child in parent.Controls)
            {
                System.Drawing.Font childFont = child.Font;
                if (childFont != null && !ReferenceEquals(childFont, parentFont))
                {
                    child.Font = ScaleFont(childFont, factor);
                }

                ScaleChildFonts(child, factor);
            }
        }

        private static System.Drawing.Font ScaleFont(System.Drawing.Font font, float factor)
        {
            try
            {
                return new System.Drawing.Font(
                    font.FontFamily,
                    font.Size * factor,
                    font.Style,
                    font.Unit,
                    font.GdiCharSet,
                    font.GdiVerticalFont);
            }
            catch
            {
                return font;
            }
        }

        /// <summary>Шрифт для окон, которые считают размеры вручную.</summary>
        public static System.Drawing.Font CreateFont(
            string family,
            float points,
            FontStyle style = FontStyle.Regular,
            GraphicsUnit unit = GraphicsUnit.Point)
        {
            return new System.Drawing.Font(family, FontPoints(points), style, unit);
        }

        /// <summary>
        /// Задаёт контроль, по ширине которого вычисляется масштаб.
        /// Нужно потому, что DeviceDpi может вернуть 96 даже при
        /// масштабировании 125–200 %.
        /// </summary>
        public static void Configure(Control reference, float designWidth)
        {
            _reference = reference;
            _designWidth = designWidth;

            // Ширину фиксируем на старте: панель теперь тянется вместе с
            // окном, и живое значение ломало бы коэффициент масштаба.
            _referenceWidth = reference == null ? 0f : reference.Width;
        }

        /// <summary>Пересчитать опорную ширину (после смены DPI).</summary>
        public static void RefreshReference(Control reference, float designWidth)
        {
            Configure(reference, designWidth);
        }

        public static float Factor(Control control)
        {
            if (control == null) return 1f;

            if (_reference != null && !_reference.IsDisposed &&
                _referenceWidth > 0 && _designWidth > 0)
            {
                Form referenceForm = _reference.FindForm();
                Form form = control as Form;
                if (form == null) form = control.FindForm();
                if (referenceForm == null || form == null || referenceForm == form)
                {
                    return _referenceWidth / _designWidth;
                }
            }

            int dpi = control.DeviceDpi;
            if (dpi <= 0)
            {
                using (Graphics graphics = control.CreateGraphics())
                {
                    dpi = (int)graphics.DpiX;
                }
            }

            return dpi <= 0 ? 1f : dpi / 96f;
        }

        private static float? _screenFactor;

        /// <summary>
        /// Масштаб основного экрана. Нужен формам, которые создаются в коде:
        /// у них ещё нет хендла, и <see cref="Control.DeviceDpi"/> врёт.
        /// </summary>
        public static float ScreenFactor
        {
            get
            {
                if (_screenFactor == null)
                {
                    _screenFactor = EffectiveScale;
                }

                return _screenFactor.Value;
            }
        }

        /// <summary>Пиксели дизайнера (96 DPI) → пиксели экрана.</summary>
        public static int Px(int value)
        {
            return (int)Math.Round(value * ScreenFactor);
        }

        public static int Scale(Control control, int value)
        {
            return (int)Math.Round(value * Factor(control));
        }

        public static Point Scale(Control control, int x, int y)
        {
            return new Point(Scale(control, x), Scale(control, y));
        }

        public static Size ScaleSize(Control control, int width, int height)
        {
            return new Size(Scale(control, width), Scale(control, height));
        }
    }
}
