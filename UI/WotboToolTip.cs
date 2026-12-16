using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Замена стандартному WinForms ToolTip: хранит тексты описаний и
    /// показывает их через общее анимированное окно <see cref="AnimatedTip"/>
    /// с задержкой и плавным появлением. Поддерживает те же вызовы
    /// SetToolTip/Active, что и Designer, поэтому подсказки во всех списках
    /// работают единообразно.
    /// </summary>
    public sealed class WotboToolTip : Component
    {
        private readonly Dictionary<Control, string> _texts =
            new Dictionary<Control, string>();
        private readonly HashSet<Control> _hooked = new HashSet<Control>();
        private readonly object _owner = new object();

        private Form _form;
        private Timer _showTimer;
        private Control _target;
        private string _pendingText;
        private bool _active = true;

        public WotboToolTip()
        {
        }

        public WotboToolTip(IContainer container)
        {
            if (container != null)
            {
                container.Add(this);
            }
        }

        public int AutoPopDelay { get; set; } = 20000;
        public int InitialDelay { get; set; } = 650;
        public int ReshowDelay { get; set; } = 250;
        public bool ShowAlways { get; set; } = true;
        public ToolTipIcon ToolTipIcon { get; set; }
        public string ToolTipTitle { get; set; }

        /// <summary>Если вернул true, описание для этого контрола не показывается.</summary>
        public Func<Control, bool> Suppress { get; set; }

        public bool Active
        {
            get { return _active; }
            set
            {
                _active = value;
                if (!value)
                {
                    HideCurrent();
                }
            }
        }

        public string GetToolTip(Control control)
        {
            if (control == null)
            {
                return string.Empty;
            }

            string text;
            return _texts.TryGetValue(control, out text) ? text : string.Empty;
        }

        public void SetToolTip(Control control, string caption)
        {
            if (control == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(caption))
            {
                _texts.Remove(control);
                if (_target == control)
                {
                    HideCurrent();
                }

                return;
            }

            _texts[control] = caption;
            Hook(control);
            HookRecursive(control);
        }

        /// <summary>Подключить компонент к форме после создания её контролов.</summary>
        public void Attach(Form form)
        {
            if (form == null)
            {
                return;
            }

            _form = form;
            EnsureTimer();
            HookRecursive(form);
        }

        public void HideAll()
        {
            HideCurrent();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_showTimer != null)
                {
                    _showTimer.Stop();
                    _showTimer.Dispose();
                    _showTimer = null;
                }

                AnimatedTip.Hide(_owner);
            }

            base.Dispose(disposing);
        }

        private void EnsureTimer()
        {
            if (_showTimer != null)
            {
                return;
            }

            _showTimer = new Timer();
            _showTimer.Tick += OnShowTick;
        }

        private void HookRecursive(Control control)
        {
            if (control == null)
            {
                return;
            }

            Hook(control);
            foreach (Control child in control.Controls)
            {
                HookRecursive(child);
            }
        }

        private void Hook(Control control)
        {
            if (control == null || _hooked.Contains(control))
            {
                return;
            }

            _hooked.Add(control);
            control.MouseMove += OnMouseMove;
            control.MouseLeave += OnMouseLeave;
            control.MouseDown += OnMouseDown;
            control.MouseWheel += OnMouseWheel;
            control.ControlAdded += OnControlAdded;
            control.Disposed += OnControlDisposed;
        }

        private void OnControlAdded(object sender, ControlEventArgs e)
        {
            if (e.Control != null)
            {
                HookRecursive(e.Control);
            }
        }

        private void OnControlDisposed(object sender, EventArgs e)
        {
            var control = sender as Control;
            if (control == null)
            {
                return;
            }

            _hooked.Remove(control);
            _texts.Remove(control);
            if (_target == control)
            {
                HideCurrent();
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            Form form = _form;
            if (form == null || form.IsDisposed)
            {
                return;
            }

            if (!_active)
            {
                HideCurrent();
                return;
            }

            Point client = form.PointToClient(Cursor.Position);
            if (!form.ClientRectangle.Contains(client))
            {
                HideCurrent();
                return;
            }

            Control hit = HitTest(form, client);
            Control target = FindTipControl(hit);
            if (ReferenceEquals(target, _target))
            {
                return;
            }

            HideCurrent();
            _target = target;
            if (target == null)
            {
                return;
            }

            if (Suppress != null && Suppress(target))
            {
                return;
            }

            string text;
            if (!_texts.TryGetValue(target, out text) || string.IsNullOrEmpty(text))
            {
                return;
            }

            _pendingText = text;
            EnsureTimer();
            _showTimer.Interval = Math.Max(0, InitialDelay);
            _showTimer.Start();
        }

        private void OnShowTick(object sender, EventArgs e)
        {
            _showTimer.Stop();
            Control target = _target;
            Form form = _form;
            if (!_active || target == null || form == null || form.IsDisposed
                || !form.ClientRectangle.Contains(form.PointToClient(Cursor.Position)))
            {
                return;
            }

            if (Suppress != null && Suppress(target))
            {
                return;
            }

            if (string.IsNullOrEmpty(_pendingText))
            {
                return;
            }

            AnimatedTip.Show(_owner, _pendingText, Cursor.Position, Math.Max(1000, AutoPopDelay));
        }

        private void OnMouseLeave(object sender, EventArgs e)
        {
            Form form = _form;
            if (form == null || form.IsDisposed)
            {
                return;
            }

            Point client = form.PointToClient(Cursor.Position);
            if (!form.ClientRectangle.Contains(client))
            {
                HideCurrent();
            }
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            HideCurrent();
        }

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            HideCurrent();
        }

        private void HideCurrent()
        {
            if (_showTimer != null)
            {
                _showTimer.Stop();
            }

            _target = null;
            _pendingText = null;
            AnimatedTip.Hide(_owner);
        }

        private Control FindTipControl(Control control)
        {
            Control current = control;
            while (current != null)
            {
                if (_texts.ContainsKey(current))
                {
                    return current;
                }

                current = current.Parent;
            }

            return null;
        }

        private static Control HitTest(Control parent, Point pointInParent)
        {
            Control child = parent.GetChildAtPoint(pointInParent, GetChildAtPointSkip.Invisible);
            if (child == null || child == parent)
            {
                return parent;
            }

            Point childPoint = child.PointToClient(parent.PointToScreen(pointInParent));
            return HitTest(child, childPoint);
        }
    }
}
