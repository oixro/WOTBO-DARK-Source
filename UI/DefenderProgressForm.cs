using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO.Services.Defender;

namespace WOTBO.UI
{
    /// <summary>
    /// Модальное окно прогресса на время длинных операций с Defender
    /// (переименование платформы, задачи, экспорт реестра).
    /// Показывает последнюю строку лога движка.
    /// </summary>
    public sealed class DefenderProgressForm : LogDialogForm
    {
        private readonly Label _status;
        private readonly Label _hint;
        private readonly LogProgressBar _bar;
        private readonly Timer _timer;
        private bool _running;

        public DefenderProgressForm(string caption)
            : base(caption, 430, 150)
        {
            CloseButtonEnabled = false;

            _status = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(50), Dpi.Px(402), Dpi.Px(20)),
                Text = "Подготовка…",
                ForeColor = LogTheme.TextColor,
                Font = LogTheme.BodyFont(),
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            _bar = new LogProgressBar
            {
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(78), Dpi.Px(402), Dpi.Px(14)),
                Style = ProgressBarStyle.Marquee,
            };

            _hint = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(102), Dpi.Px(402), Dpi.Px(22)),
                Text = "Не выключайте компьютер и не закрывайте окно.",
                ForeColor = LogTheme.MutedColor,
                Font = LogTheme.SmallFont(),
                BackColor = Color.Transparent,
            };

            Controls.Add(_status);
            Controls.Add(_bar);
            Controls.Add(_hint);

            _timer = new Timer { Interval = 700 };
            _timer.Tick += OnTick;

            FormClosing += OnFormClosing;
        }

        /// <summary>Ошибка фоновой работы, если она была.</summary>
        public Exception Error { get; private set; }

        /// <summary>Выполнить работу в фоне и закрыть окно по завершении.</summary>
        public void Run(Action work)
        {
            Shown += delegate
            {
                _running = true;
                CloseButtonEnabled = false;
                _timer.Start();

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
        }

        public void SetStatus(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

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

        private void OnTick(object sender, EventArgs e)
        {
            string line = DefenderEngine.ReadLastLog(1);
            if (!string.IsNullOrEmpty(line))
            {
                SetStatus(line.Trim());
            }
        }

        private void CloseFromWorker()
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    _running = false;
                    _timer.Stop();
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
            if (_running)
            {
                e.Cancel = true;
            }
        }
    }
}
