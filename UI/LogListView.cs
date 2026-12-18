using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WOTBO.App.Logging;
using WOTBO.Services.Logging;

namespace WOTBO.UI
{
    /// <summary>
    /// Виртуальный список журнала: рисует только видимые строки, сам
    /// переносит длинные сообщения и рисует тёмную полосу прокрутки.
    /// Новые строки при включённом AutoFollow остаются внизу; если
    /// пользователь прокрутил вверх, позиция не сбивается.
    /// </summary>
    public sealed class LogListView : Control
    {
        private static Color BackgroundColor { get { return LogTheme.Palette.LogBackgroundColor; } }
        private static Color HeaderTextColor { get { return LogTheme.Palette.LogHeaderTextColor; } }
        private static Color HeaderLineColor { get { return LogTheme.Palette.LogHeaderLineColor; } }
        private static Color TimeColor { get { return LogTheme.Palette.LogTimeColor; } }
        private static Color CategoryColor { get { return LogTheme.Palette.LogCategoryColor; } }
        private static Color SelectedColor { get { return LogTheme.Palette.LogSelectedColor; } }
        private static Color HoverColor { get { return LogTheme.Palette.LogHoverColor; } }
        private static Color ScrollThumbColor { get { return LogTheme.Palette.ScrollThumbColor; } }
        private static Color ScrollThumbHoverColor { get { return LogTheme.Palette.ScrollThumbHoverColor; } }
        private static Color ScrollTrackColor { get { return LogTheme.Palette.ScrollTrackColor; } }

        private readonly Font _font;
        private readonly Font _boldFont;
        private readonly Font _uiFont;
        private readonly Font _dateFont;
        private readonly List<LayoutRow> _rows = new List<LayoutRow>();

        private float _charWidth;
        private int _lineHeight;
        private int _rowPadTop;
        private int _rowPadBottom;
        private int _leftPad;
        private int _rightPad;
        private int _colGap;
        private int _timeWidth;
        private int _levelWidth;
        private int _categoryWidth;
        private int _messageX;
        private int _messageWidth;
        private int _maxMessageChars;
        private int _scrollbarWidth;
        private int _contentHeight;
        private int _scrollOffset;
        private int _selectedIndex = -1;
        private int _hoverIndex = -1;
        private bool _draggingThumb;
        private bool _scrollbarHover;
        private int _dragGrabOffset;
        private int _laidOutWidth = -1;
        private string _emptyText = "Журнал пока пуст";

        public LogListView()
        {
            SetStyle(
                ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.Selectable
                | ControlStyles.ResizeRedraw,
                true);

            BackColor = BackgroundColor;
            TabStop = true;
            AutoFollow = true;

            _font = Dpi.CreateFont("Consolas", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _boldFont = new Font(_font, FontStyle.Bold);
            _uiFont = Dpi.CreateFont("Tahoma", 9.25f, FontStyle.Regular, GraphicsUnit.Point);
            _dateFont = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Bold, GraphicsUnit.Point);

            _scrollbarWidth = Dpi.Px(14);
            _leftPad = Dpi.Px(11);
            _rightPad = Dpi.Px(8);
            _colGap = Dpi.Px(10);
            _rowPadTop = Dpi.Px(5);
            _rowPadBottom = Dpi.Px(6);

            using (Graphics graphics = CreateGraphics())
            {
                _charWidth = TextRenderer.MeasureText(
                    graphics,
                    "0000000000000000",
                    _font,
                    new Size(10000, 1000),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width / 16f;
                _lineHeight = TextRenderer.MeasureText(
                    graphics,
                    "Ag",
                    _font,
                    new Size(1000, 1000),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Height + Dpi.Px(1);
            }

            if (_charWidth < 1f)
            {
                _charWidth = 7f;
            }

            UpdateMetrics();
        }

        public bool AutoFollow { get; private set; }

        public event EventHandler FollowChanged;

        public event EventHandler CopyFailed;

        public LogEntry SelectedEntry
        {
            get
            {
                LayoutRow row = SelectedRow;
                return row == null ? null : row.Row.Entry;
            }
        }

        public bool HasRows
        {
            get { return _rows.Count > 0; }
        }

        private LayoutRow SelectedRow
        {
            get
            {
                return _selectedIndex >= 0 && _selectedIndex < _rows.Count
                    ? _rows[_selectedIndex]
                    : null;
            }
        }

        public void SetEmptyText(string text)
        {
            _emptyText = string.IsNullOrEmpty(text) ? "Журнал пока пуст" : text;
            if (_rows.Count == 0) Invalidate();
        }

        /// <summary>Заменить все строки (смена фильтра/поиска или reset файла).</summary>
        public void SetRows(IList<LogRow> rows, bool resetFollow, bool preserveSelection = false)
        {
            bool followChanged = false;
            if (resetFollow)
            {
                followChanged = !AutoFollow;
                AutoFollow = true;
            }

            LayoutRow selected = preserveSelection ? SelectedRow : null;
            long selectedSequence = selected != null ? selected.Row.Entry.Sequence : 0;

            _rows.Clear();
            _selectedIndex = -1;
            _hoverIndex = -1;
            _contentHeight = 0;

            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    AddLayout(rows[i]);
                }
            }

            if (selected != null)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (!_rows[i].IsHeader && _rows[i].Row.Entry.Sequence == selectedSequence)
                    {
                        _selectedIndex = i;
                        break;
                    }
                }
            }

            if (AutoFollow)
            {
                _scrollOffset = MaxScroll;
            }
            else
            {
                _scrollOffset = Clamp(_scrollOffset, 0, MaxScroll);
            }

            Invalidate();
            if (followChanged) OnFollowChanged();
        }

        /// <summary>Добавить строки в конец без пересборки всего списка.</summary>
        public void AppendRows(IList<LogRow> rows)
        {
            if (rows == null || rows.Count == 0)
            {
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                AddLayout(rows[i]);
            }

            if (AutoFollow)
            {
                _scrollOffset = MaxScroll;
            }
            else
            {
                _scrollOffset = Clamp(_scrollOffset, 0, MaxScroll);
            }

            Invalidate();
        }

        /// <summary>Прокрутить к концу и снова следить за новыми записями.</summary>
        public void GoToLatest()
        {
            SetScrollOffset(MaxScroll, true);
        }

        public bool CopySelected()
        {
            LogEntry entry = SelectedEntry;
            if (entry == null)
            {
                return false;
            }

            try
            {
                Clipboard.SetText(entry.RawText);
                return true;
            }
            catch
            {
                EventHandler handler = CopyFailed;
                if (handler != null) handler(this, EventArgs.Empty);
                return false;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            if (Width != _laidOutWidth)
            {
                Relayout();
            }
            else
            {
                _scrollOffset = AutoFollow ? MaxScroll : Clamp(_scrollOffset, 0, MaxScroll);
                Invalidate();
            }
        }

        private void UpdateMetrics()
        {
            int width = Math.Max(320, Width);
            int usable = Math.Max(180, width - _scrollbarWidth);

            _timeWidth = (int)Math.Ceiling(_charWidth * 12f) + _colGap;
            _levelWidth = (int)Math.Ceiling(_charWidth * 5f) + _colGap;
            _categoryWidth = (int)Math.Ceiling(_charWidth * 25f) + _colGap;
            _messageX = _leftPad + _timeWidth + _levelWidth + _categoryWidth;
            _messageWidth = Math.Max(60, usable - _rightPad - _messageX);
            _maxMessageChars = Math.Max(8, (int)Math.Floor(_messageWidth / _charWidth) - 1);
        }

        private void Relayout()
        {
            _laidOutWidth = Width;
            UpdateMetrics();

            if (_rows.Count == 0)
            {
                _contentHeight = 0;
                _scrollOffset = 0;
                Invalidate();
                return;
            }

            var sourceRows = new List<LogRow>(_rows.Count);
            for (int i = 0; i < _rows.Count; i++)
            {
                sourceRows.Add(_rows[i].Row);
            }

            int oldIndex = _selectedIndex;
            long selectedSequence = SelectedRow != null ? SelectedRow.Row.Entry.Sequence : -1;
            bool hadSelection = SelectedRow != null;

            _rows.Clear();
            _contentHeight = 0;
            for (int i = 0; i < sourceRows.Count; i++)
            {
                AddLayout(sourceRows[i]);
            }

            _selectedIndex = -1;
            if (hadSelection)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (!_rows[i].IsHeader && _rows[i].Row.Entry.Sequence == selectedSequence)
                    {
                        _selectedIndex = i;
                        break;
                    }
                }

                if (_selectedIndex < 0 && oldIndex >= 0)
                {
                    _selectedIndex = Math.Min(oldIndex, _rows.Count - 1);
                }
            }

            _hoverIndex = -1;
            _scrollOffset = AutoFollow ? MaxScroll : Clamp(_scrollOffset, 0, MaxScroll);
            Invalidate();
        }

        private void AddLayout(LogRow row)
        {
            if (row == null)
            {
                return;
            }

            var layout = new LayoutRow { Row = row, Top = _contentHeight };

            if (row.IsHeader)
            {
                layout.IsHeader = true;
                layout.Height = Dpi.Px(30);
                layout.DateText = row.Date.ToString("dd.MM.yyyy");
            }
            else
            {
                LogEntry entry = row.Entry;
                layout.Heading = entry.Level.HasValue
                    ? LevelName(entry.Level.Value)
                    : "LOG";
                layout.TimeText = entry.Timestamp.HasValue
                    ? entry.Timestamp.Value.ToString("HH:mm:ss.fff")
                    : string.Empty;

                string category = entry.Category ?? string.Empty;
                if (category.Length == 0)
                {
                    category = "—";
                }
                else if (category.Length > 25)
                {
                    category = category.Substring(0, 24) + "…";
                }

                layout.CategoryText = category;
                layout.MessageLines = LogMessageWrapper.Wrap(entry.Message, _maxMessageChars);
                layout.Height = _rowPadTop + _rowPadBottom + layout.MessageLines.Length * _lineHeight;
            }

            _rows.Add(layout);
            _contentHeight += layout.Height;
        }

        private int MaxScroll
        {
            get { return Math.Max(0, _contentHeight - ClientSize.Height); }
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private void SetScrollOffset(int value, bool fromUser)
        {
            int clamped = Clamp(value, 0, MaxScroll);
            bool changed = clamped != _scrollOffset;
            _scrollOffset = clamped;

            if (fromUser)
            {
                bool atBottom = _scrollOffset >= MaxScroll - Dpi.Px(2);
                if (atBottom != AutoFollow)
                {
                    AutoFollow = atBottom;
                    OnFollowChanged();
                }
            }

            if (changed)
            {
                Invalidate();
            }
        }

        private void OnFollowChanged()
        {
            EventHandler handler = FollowChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private Rectangle ThumbRect()
        {
            int trackTop = Dpi.Px(4);
            int trackHeight = Math.Max(1, Height - Dpi.Px(8));
            int thumbHeight = (int)((long)trackHeight * ClientSize.Height / Math.Max(1, _contentHeight));
            thumbHeight = Math.Max(Dpi.Px(34), Math.Min(trackHeight, thumbHeight));

            int max = MaxScroll;
            int thumbTop = trackTop;
            if (max > 0)
            {
                thumbTop += (int)((long)(trackHeight - thumbHeight) * _scrollOffset / max);
            }

            return new Rectangle(
                Width - _scrollbarWidth + Dpi.Px(3),
                thumbTop,
                Math.Max(4, _scrollbarWidth - Dpi.Px(6)),
                thumbHeight);
        }

        private bool HasScrollbar
        {
            get { return _contentHeight > ClientSize.Height; }
        }

        private bool InScrollbarX(int x)
        {
            return x >= Width - _scrollbarWidth;
        }

        private void ScrollBy(int delta)
        {
            if (!HasScrollbar) return;
            SetScrollOffset(_scrollOffset + delta, true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!HasScrollbar)
            {
                base.OnMouseWheel(e);
                return;
            }

            HandleWheel(e.Delta);
        }

        /// <summary>Прокрутка колесом, когда фокус остался в поиске или на кнопке.</summary>
        public void HandleWheel(int delta)
        {
            if (!HasScrollbar || delta == 0)
            {
                return;
            }

            int notches = delta / 120;
            if (notches == 0) notches = delta > 0 ? 1 : -1;
            ScrollBy(-notches * _lineHeight * 3);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            if (e.Button == MouseButtons.Right)
            {
                int hitIndex = FindRowAt(e.Y);
                _selectedIndex = hitIndex >= 0 && !_rows[hitIndex].IsHeader ? hitIndex : -1;
                Invalidate();
                return;
            }

            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (InScrollbarX(e.X) && HasScrollbar)
            {
                Rectangle thumb = ThumbRect();
                var hitThumb = Rectangle.Inflate(thumb, Dpi.Px(4), Dpi.Px(2));
                if (hitThumb.Contains(e.X, e.Y))
                {
                    _draggingThumb = true;
                    _dragGrabOffset = e.Y - thumb.Top;
                    Capture = true;
                }
                else
                {
                    ScrollBy(e.Y < thumb.Top ? -(Height - _lineHeight) : (Height - _lineHeight));
                }

                return;
            }

            int index = FindRowAt(e.Y);
            if (index >= 0 && !_rows[index].IsHeader)
            {
                _selectedIndex = index;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_draggingThumb)
            {
                int trackTop = Dpi.Px(4);
                int trackHeight = Math.Max(1, Height - Dpi.Px(8));
                Rectangle thumb = ThumbRect();
                int travel = Math.Max(1, trackHeight - thumb.Height);
                float ratio = (e.Y - _dragGrabOffset - trackTop) / (float)travel;
                ratio = Math.Max(0f, Math.Min(1f, ratio));
                SetScrollOffset((int)Math.Round(ratio * MaxScroll), true);
                return;
            }

            bool overScrollbar = InScrollbarX(e.X) && HasScrollbar;
            int index = overScrollbar ? -1 : FindRowAt(e.Y);
            if (index >= 0 && _rows[index].IsHeader) index = -1;

            if (index != _hoverIndex || overScrollbar != _scrollbarHover)
            {
                _hoverIndex = index;
                _scrollbarHover = overScrollbar;
                Cursor = overScrollbar ? SystemCursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingThumb)
            {
                _draggingThumb = false;
                Capture = false;
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1 || _scrollbarHover)
            {
                _hoverIndex = -1;
                _scrollbarHover = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        private int FindRowAt(int y)
        {
            int contentY = y + _scrollOffset;
            int low = 0;
            int high = _rows.Count - 1;
            int found = -1;

            while (low <= high)
            {
                int middle = (low + high) / 2;
                LayoutRow row = _rows[middle];
                if (contentY < row.Top)
                {
                    high = middle - 1;
                }
                else if (contentY >= row.Top + row.Height)
                {
                    low = middle + 1;
                }
                else
                {
                    found = middle;
                    break;
                }
            }

            return found;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Up || code == Keys.Down || code == Keys.PageUp
                || code == Keys.PageDown || code == Keys.Home || code == Keys.End)
            {
                return true;
            }

            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.Control && e.KeyCode == Keys.C)
            {
                CopySelected();
                e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Up)
            {
                MoveSelection(-1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Down)
            {
                MoveSelection(1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.PageUp)
            {
                ScrollBy(-Math.Max(_lineHeight, Height - _lineHeight * 2));
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.PageDown)
            {
                ScrollBy(Math.Max(_lineHeight, Height - _lineHeight * 2));
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Home)
            {
                SetScrollOffset(0, true);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.End)
            {
                SetScrollOffset(MaxScroll, true);
                e.Handled = true;
            }
        }

        private void MoveSelection(int direction)
        {
            if (_rows.Count == 0) return;

            int index = _selectedIndex;
            if (index < 0)
            {
                index = direction > 0 ? FirstEntryIndex() : LastEntryIndex();
            }
            else
            {
                do
                {
                    index += direction;
                }
                while (index >= 0 && index < _rows.Count && _rows[index].IsHeader);
            }

            if (index < 0 || index >= _rows.Count) return;
            _selectedIndex = index;
            EnsureVisible(index);
            Invalidate();
        }

        private int FirstEntryIndex()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (!_rows[i].IsHeader) return i;
            }

            return -1;
        }

        private int LastEntryIndex()
        {
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                if (!_rows[i].IsHeader) return i;
            }

            return -1;
        }

        private void EnsureVisible(int index)
        {
            LayoutRow row = _rows[index];
            if (row.Top < _scrollOffset)
            {
                SetScrollOffset(row.Top, true);
            }
            else if (row.Top + row.Height > _scrollOffset + ClientSize.Height)
            {
                SetScrollOffset(row.Top + row.Height - ClientSize.Height, true);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(BackgroundColor);

            if (_rows.Count == 0)
            {
                DrawEmpty(graphics);
                return;
            }

            int first = FindFirstVisibleRow();
            int bottom = _scrollOffset + ClientSize.Height;

            for (int i = first; i < _rows.Count; i++)
            {
                LayoutRow row = _rows[i];
                if (row.Top >= bottom) break;

                int y = row.Top - _scrollOffset;
                DrawRow(graphics, row, i, y);
            }

            if (HasScrollbar)
            {
                DrawScrollbar(graphics);
            }
        }

        private int FindFirstVisibleRow()
        {
            int low = 0;
            int high = _rows.Count - 1;
            int result = _rows.Count - 1;

            while (low <= high)
            {
                int middle = (low + high) / 2;
                LayoutRow row = _rows[middle];
                if (row.Top + row.Height <= _scrollOffset)
                {
                    low = middle + 1;
                }
                else
                {
                    result = middle;
                    high = middle - 1;
                }
            }

            return result;
        }

        private void DrawEmpty(Graphics graphics)
        {
            const TextFormatFlags flags =
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            Rectangle bounds = new Rectangle(Dpi.Px(20), 0, Math.Max(20, Width - Dpi.Px(40)), Height);
            TextRenderer.DrawText(graphics, _emptyText, _uiFont, bounds, CategoryColor, flags);
        }

        private void DrawRow(Graphics graphics, LayoutRow row, int index, int y)
        {
            var bounds = new Rectangle(0, y, Width, row.Height);
            if (!bounds.IntersectsWith(ClientRectangle)) return;

            if (row.IsHeader)
            {
                DrawDateHeader(graphics, row, bounds);
                return;
            }

            LogEntry entry = row.Row.Entry;
            Color levelColor = LevelColor(entry.Level);
            Color messageColor = MessageColor(entry.Level);

            if (index == _selectedIndex)
            {
                using (var brush = new SolidBrush(SelectedColor))
                {
                    graphics.FillRectangle(brush, bounds);
                }
                using (var accent = new SolidBrush(levelColor))
                {
                    graphics.FillRectangle(accent, bounds.X, bounds.Y, Dpi.Px(3), bounds.Height);
                }
            }
            else
            {
                if (index == _hoverIndex)
                {
                    using (var brush = new SolidBrush(HoverColor))
                    {
                        graphics.FillRectangle(brush, bounds);
                    }
                }

                using (var accent = new SolidBrush(Color.FromArgb(150, levelColor)))
                {
                    graphics.FillRectangle(accent, bounds.X, bounds.Y, Dpi.Px(2), bounds.Height);
                }
            }

            int clipWidth = Math.Max(1, Width - (HasScrollbar ? _scrollbarWidth : 0));
            Region oldClip = graphics.Clip;
            graphics.SetClip(
                new Rectangle(bounds.X, bounds.Y, clipWidth, bounds.Height),
                CombineMode.Intersect);
            try
            {
                int textY = y + _rowPadTop;
                const TextFormatFlags flags =
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix | TextFormatFlags.Left;

                if (row.TimeText.Length > 0)
                {
                    TextRenderer.DrawText(
                        graphics, row.TimeText, _font,
                        new Point(_leftPad, textY), TimeColor, flags);
                }

                TextRenderer.DrawText(
                    graphics, row.Heading, _boldFont,
                    new Point(_leftPad + _timeWidth, textY), levelColor, flags);

                TextRenderer.DrawText(
                    graphics, row.CategoryText, _font,
                    new Point(_leftPad + _timeWidth + _levelWidth, textY), CategoryColor, flags);

                for (int i = 0; i < row.MessageLines.Length; i++)
                {
                    TextRenderer.DrawText(
                        graphics, row.MessageLines[i], _font,
                        new Point(_messageX, textY + i * _lineHeight), messageColor, flags);
                }
            }
            finally
            {
                graphics.Clip = oldClip;
                oldClip.Dispose();
            }
        }

        private void DrawDateHeader(Graphics graphics, LayoutRow row, Rectangle bounds)
        {
            int y = bounds.Y + bounds.Height / 2 - Dpi.Px(9);
            TextRenderer.DrawText(
                graphics, row.DateText, _dateFont,
                new Point(_leftPad, y), HeaderTextColor,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            Size textSize = TextRenderer.MeasureText(
                graphics, row.DateText, _dateFont,
                new Size(1000, 1000),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            int lineX = _leftPad + textSize.Width + Dpi.Px(10);
            int lineRight = Width - _scrollbarWidth - Dpi.Px(8);
            int lineY = bounds.Y + bounds.Height / 2;
            if (lineRight > lineX)
            {
                using (var pen = new Pen(HeaderLineColor))
                {
                    graphics.DrawLine(pen, lineX, lineY, lineRight, lineY);
                }
            }
        }

        private void DrawScrollbar(Graphics graphics)
        {
            int trackLeft = Width - _scrollbarWidth + Dpi.Px(3);
            int trackTop = Dpi.Px(4);
            int trackWidth = Math.Max(4, _scrollbarWidth - Dpi.Px(6));
            int trackHeight = Math.Max(1, Height - Dpi.Px(8));

            using (var trackBrush = new SolidBrush(ScrollTrackColor))
            using (GraphicsPath trackPath = RoundedRect(
                new Rectangle(trackLeft, trackTop, trackWidth, trackHeight), trackWidth / 2f))
            {
                graphics.FillPath(trackBrush, trackPath);
            }

            Rectangle thumb = ThumbRect();
            Color color = (_draggingThumb || _scrollbarHover) ? ScrollThumbHoverColor : ScrollThumbColor;
            using (var thumbBrush = new SolidBrush(color))
            using (GraphicsPath thumbPath = RoundedRect(thumb, thumb.Width / 2f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillPath(thumbBrush, thumbPath);
            }
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, float radius)
        {
            var path = new GraphicsPath();
            float diameter = radius * 2f;
            if (diameter <= 0f || bounds.Width <= diameter || bounds.Height <= diameter)
            {
                path.AddRectangle(bounds);
                return path;
            }

            var arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.X;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static string LevelName(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Error: return "ERROR";
                case LogLevel.Warn: return "WARN";
                case LogLevel.Info: return "INFO";
                case LogLevel.Debug: return "DEBUG";
                case LogLevel.Trace: return "TRACE";
                default: return "INFO";
            }
        }

        private static Color LevelColor(LogLevel? level)
        {
            ThemePalette palette = LogTheme.Palette;
            if (!level.HasValue) return palette.LogPlainLevelColor;
            switch (level.Value)
            {
                case LogLevel.Error: return palette.LogLevelErrorColor;
                case LogLevel.Warn: return palette.LogLevelWarnColor;
                case LogLevel.Info: return palette.LogLevelInfoColor;
                case LogLevel.Debug: return palette.LogLevelDebugColor;
                case LogLevel.Trace: return palette.LogLevelTraceColor;
                default: return palette.LogLevelDebugColor;
            }
        }

        private static Color MessageColor(LogLevel? level)
        {
            ThemePalette palette = LogTheme.Palette;
            if (!level.HasValue) return palette.LogMessagePlainColor;
            switch (level.Value)
            {
                case LogLevel.Error: return palette.LogMessageErrorColor;
                case LogLevel.Warn: return palette.LogMessageWarnColor;
                case LogLevel.Info: return palette.LogMessageInfoColor;
                case LogLevel.Debug: return palette.LogMessageDebugColor;
                case LogLevel.Trace: return palette.LogMessageTraceColor;
                default: return palette.LogMessageDebugColor;
            }
        }

        /// <summary>Перечитать цвета темы после переключения.</summary>
        public void ApplyTheme()
        {
            BackColor = BackgroundColor;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
                _boldFont.Dispose();
                _uiFont.Dispose();
                _dateFont.Dispose();
            }

            base.Dispose(disposing);
        }

        private sealed class LayoutRow
        {
            public LogRow Row;
            public bool IsHeader;
            public int Top;
            public int Height;
            public string DateText;
            public string TimeText;
            public string Heading;
            public string CategoryText;
            public string[] MessageLines;
        }
    }
}
