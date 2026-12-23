using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Прокрутка панели с тонкой полосой в стиле WOTBO.
    ///
    /// Системная полоса отнимает 17 px ширины у строк (а они уже почти
    /// вплотную) и рисуется светлым прямоугольником на тёмном фоне, поэтому
    /// полоса своя: 6 px поверх контента, без сдвига строк.
    /// </summary>
    public sealed class PanelScroller
    {
        private const int WheelMessage = 0x020A;
        private const int SetRedrawMessage = 0x000B;
        private const int ThumbWidth = 6;
        private const int ThumbMargin = 3;
        private const int WheelStep = 48;
        private const int MinThumbHeight = 28;

        private static readonly List<PanelScroller> Active = new List<PanelScroller>();
        private static readonly Dictionary<Panel, PanelScroller> ByPanel = new Dictionary<Panel, PanelScroller>();
        private static readonly HashSet<Panel> Locked = new HashSet<Panel>();
        private static bool _filterInstalled;

        private readonly Panel _panel;
        private readonly ScrollThumb _thumb;
        private int _offset;
        private bool _dragging;
        private int _dragCursorY;
        private int _dragOffset;

        public PanelScroller(Panel panel)
        {
            if (panel == null) throw new ArgumentNullException(nameof(panel));

            _panel = panel;
            _panel.AutoScroll = false;

            _thumb = new ScrollThumb
            {
                Name = panel.Name + "_thumb",
                Width = ThumbWidth,
            };
            _thumb.MouseDown += ThumbMouseDown;
            _thumb.MouseMove += ThumbMouseMove;
            _thumb.MouseUp += ThumbMouseUp;

            _panel.Controls.Add(_thumb);
            _thumb.BringToFront();

            _panel.VisibleChanged += delegate
            {
                if (_panel.Visible)
                {
                    ScrollToTop();
                }
                else
                {
                    _thumb.HideNow();
                }
            };
            _panel.Resize += delegate
            {
                OnPanelResize();
            };
            _panel.Disposed += OnPanelDisposed;

            Active.Add(this);
            ByPanel[panel] = this;

            if (!_filterInstalled)
            {
                Application.AddMessageFilter(new WheelRouter());
                _filterInstalled = true;
            }
        }

        /// <summary>
        /// Панель закрытого диалога больше не должна оставаться в общем
        /// реестре: иначе колесо мыши на главном окне натыкается на неё
        /// в <see cref="WheelRouter"/> и падает с ObjectDisposedException.
        /// </summary>
        private void OnPanelDisposed(object sender, EventArgs e)
        {
            _panel.Disposed -= OnPanelDisposed;
            Active.Remove(this);
            PanelScroller registered;
            if (ByPanel.TryGetValue(_panel, out registered) && ReferenceEquals(registered, this))
            {
                ByPanel.Remove(_panel);
            }
            Locked.Remove(_panel);
        }

        /// <summary>Высота содержимого: самая нижняя строка плюс отступ.</summary>
        public int ContentHeight
        {
            get
            {
                int bottom = 0;
                foreach (Control control in _panel.Controls)
                {
                    if (control == _thumb || !control.Visible) continue;
                    bottom = Math.Max(bottom, control.Bottom);
                }

                // Позиции строк уже сдвинуты прокруткой — возвращаем исходные,
                // иначе предел прокрутки «съезжает» с каждым шагом.
                return bottom + _offset + 8;
            }
        }

        /// <summary>Пересчитать полосу после того, как содержимое панели заменили.</summary>
        public static void Refresh(Panel panel)
        {
            PanelScroller scroller;
            if (panel != null && ByPanel.TryGetValue(panel, out scroller))
            {
                scroller.ScrollToTop();
            }
        }

        /// <summary>
        /// Сбросить прокрутку всех панелей перед сменой масштаба. Важно
        /// сделать это до Control.Scale: иначе смещение строк в старом
        /// масштабе пересчитается в новый с накопленной ошибкой.
        /// </summary>
        public static void ResetAll()
        {
            foreach (Panel panel in new List<Panel>(ByPanel.Keys))
            {
                PanelScroller scroller;
                if (panel != null && ByPanel.TryGetValue(panel, out scroller))
                {
                    scroller.ResetForScale();
                }
            }
        }

        private void ResetForScale()
        {
            if (_offset != 0)
            {
                ApplyOffset(0);
            }
            else
            {
                UpdateThumb();
            }
        }

        /// <summary>
        /// Сбросить прокрутку после замены содержимого. В отличие от
        /// <see cref="Refresh"/>, не сдвигает новые строки на старый offset:
        /// иначе обновлённый список уезжает вниз.
        /// </summary>
        public static void ResetContent(Panel panel)
        {
            PanelScroller scroller;
            if (panel != null && ByPanel.TryGetValue(panel, out scroller))
            {
                scroller.ResetContent();
            }
        }

        private void ResetContent()
        {
            _offset = 0;
            UpdateThumb();
            _panel.Invalidate(true);
        }

        /// <summary>
        /// Запретить прокрутку на время анимации появления: строки в этот
        /// момент рисуются из снимка панели, и сдвиг сбил бы их с кадра.
        /// </summary>
        public static void Lock(Panel panel)
        {
            if (panel != null) Locked.Add(panel);
        }

        public static void Unlock(Panel panel)
        {
            if (panel != null) Locked.Remove(panel);
        }

        public bool IsLocked
        {
            get { return Locked.Contains(_panel); }
        }

        public void ScrollToTop()
        {
            SetOffset(0);
        }

        public void ScrollToBottom()
        {
            if (IsLocked) return;
            SetOffset(int.MaxValue);
        }

        public void ScrollBy(int delta)
        {
            SetOffset(_offset + delta);
        }

        private void SetOffset(int value)
        {
            if (IsLocked) return;

            int maximum = Math.Max(0, ContentHeight - _panel.ClientSize.Height);
            value = Math.Max(0, Math.Min(maximum, value));
            ApplyOffset(value);
        }

        /// <summary>
        /// Окно вытянули или сжали: предел прокрутки изменился, и старый
        /// <see cref="_offset"/> мог стать больше нового максимума. Раньше
        /// здесь только пересчитывалась полоса, поэтому после растягивания
        /// из «прокручено до конца» строки оставались сдвинутыми вверх,
        /// за пределы видимой области, а полоса пряталась.
        /// </summary>
        private void OnPanelResize()
        {
            if (IsLocked)
            {
                return;
            }

            int maximum = Math.Max(0, ContentHeight - _panel.ClientSize.Height);
            if (_offset > maximum)
            {
                ApplyOffset(maximum);
                return;
            }

            UpdateThumb();
        }

        private void ApplyOffset(int value)
        {
            int shift = _offset - value;
            if (shift == 0)
            {
                UpdateThumb();
                return;
            }

            // Пока строки сдвигаются, окно не перерисовываем: иначе видно
            // промежуточные кадры и полосы от прежних позиций.
            _panel.SuspendLayout();
            NativeMethods.SendMessage(_panel.Handle, SetRedrawMessage, IntPtr.Zero, IntPtr.Zero);
            foreach (Control control in _panel.Controls)
            {
                if (control == _thumb) continue;
                control.Top += shift;
            }
            NativeMethods.SendMessage(_panel.Handle, SetRedrawMessage, (IntPtr)1, IntPtr.Zero);
            _panel.ResumeLayout();
            _offset = value;

            UpdateThumb();
            _panel.Invalidate(true);
            _panel.Update();

            if (ContentHeight > _panel.ClientSize.Height)
            {
                _thumb.Flash();
            }
        }

        private void UpdateThumb()
        {
            int content = ContentHeight;
            int height = _panel.ClientSize.Height;

            if (content <= height + 1)
            {
                // Если прокрутка больше не нужна, строки надо вернуть на
                // исходные позиции, а не только сбросить _offset: иначе
                // содержимое остаётся сдвинутым вверх и «пропадает».
                if (_offset != 0)
                {
                    ApplyOffset(0);
                    return;
                }

                _thumb.FadeOut();
                return;
            }

            int track = height - ThumbMargin * 2;
            int thumbHeight = Math.Max(MinThumbHeight, (int)((long)track * height / content));
            int travel = track - thumbHeight;
            int position = travel <= 0 ? 0 : (int)((long)travel * _offset / (content - height));

            _thumb.SetBounds(_panel.ClientSize.Width - ThumbWidth - ThumbMargin, ThumbMargin + position, ThumbWidth, thumbHeight);
            _thumb.Reveal();
            _thumb.BringToFront();
        }

        private void ThumbMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragCursorY = Cursor.Position.Y;
            _dragOffset = _offset;
        }

        private void ThumbMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;

            int content = ContentHeight;
            int height = _panel.ClientSize.Height;
            int track = height - ThumbMargin * 2;
            int thumbHeight = _thumb.Height;
            int travel = track - thumbHeight;
            if (travel <= 0 || content <= height) return;

            int delta = Cursor.Position.Y - _dragCursorY;
            int moved = (int)((long)delta * (content - height) / travel);
            SetOffset(_dragOffset + moved);
        }

        private void ThumbMouseUp(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        /// <summary>
        /// Колесо мыши уходит в контрол под курсором, поэтому ловим его
        /// фильтром сообщений и крутим ту панель, над которой курсор.
        /// </summary>
        private sealed class WheelRouter : IMessageFilter
        {
            public bool PreFilterMessage(ref Message message)
            {
                if (message.Msg != WheelMessage) return false;

                Point point = Cursor.Position;
                int delta = (short)((long)message.WParam >> 16);

                // Копия списка: обработка колеса не должна зависеть от
                // изменений реестра во время обхода.
                var active = new List<PanelScroller>(Active);
                foreach (PanelScroller scroller in active)
                {
                    Panel panel = scroller._panel;
                    if (panel == null
                        || panel.IsDisposed
                        || panel.Disposing
                        || !panel.IsHandleCreated
                        || !panel.Visible
                        || scroller.IsLocked)
                    {
                        continue;
                    }

                    Rectangle bounds = panel.RectangleToScreen(panel.ClientRectangle);
                    if (!bounds.Contains(point)) continue;

                    scroller.ScrollBy(-delta * WheelStep / 120);
                    return true;
                }

                return false;
            }
        }
    }
}
