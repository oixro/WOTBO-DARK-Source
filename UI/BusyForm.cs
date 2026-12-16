using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WOTBO.UI
{
    /// <summary>
    /// Модальное окно «идёт работа»: показывает бегущую полоску и текст,
    /// а само действие выполняет в фоне. Нужно для загрузок: раньше
    /// <c>WebClient.DownloadFile</c> вызывался прямо в UI-потоке и окно
    /// замирало на всё время скачивания (или до таймаута).
    /// </summary>
    public sealed class BusyForm : LogDialogForm
    {
        private readonly Label _status;
        private readonly Label _hint;
        private bool _running;
        private bool _done;

        public BusyForm(string caption, string message)
            : base(caption, 420, 150)
        {
            CloseButtonEnabled = false;

            _status = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(50), Dpi.Px(392), Dpi.Px(20)),
                Text = message,
                ForeColor = LogTheme.TextColor,
                Font = LogTheme.BodyFont(),
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            var bar = new LogProgressBar
            {
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(78), Dpi.Px(392), Dpi.Px(14)),
                Style = ProgressBarStyle.Marquee,
            };

            _hint = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(102), Dpi.Px(392), Dpi.Px(22)),
                Text = "Не закрывайте окно.",
                ForeColor = LogTheme.MutedColor,
                Font = LogTheme.SmallFont(),
                BackColor = Color.Transparent,
            };

            Controls.Add(_status);
            Controls.Add(bar);
            Controls.Add(_hint);

            FormClosing += OnFormClosing;
        }

        /// <summary>Ошибка фонового действия (если была).</summary>
        public Exception Error { get; private set; }

        /// <summary>Выполнить действие в фоне и закрыть окно по завершении.</summary>
        public void Run(Action work)
        {
            Shown += delegate
            {
                _running = true;
                CloseButtonEnabled = false;

                Task.Run(delegate
                {
                    try
                    {
                        work();
                    }
                    catch (Exception exception)
                    {
                        Error = exception;
                    }
                    finally
                    {
                        CloseFromWorker();
                    }
                });
            };

            ShowDialog();
        }

        public void SetStatus(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(SetStatus), text);
                }
                catch
                {
                }

                return;
            }

            _status.Text = text;
        }

        private void CloseFromWorker()
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    _running = false;
                    _done = true;
                    CloseButtonEnabled = true;
                    Close();
                }));
            }
            catch
            {
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_running && !_done)
            {
                e.Cancel = true;
            }
        }
    }
}
