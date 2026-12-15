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
    public sealed class DefenderProgressForm : Form
    {
        private readonly Label _status;
        private readonly Label _hint;
        private readonly ProgressBar _bar;
        private readonly Timer _timer;
        private bool _running;

        public DefenderProgressForm(string caption)
        {
            Text = caption;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(Dpi.Px(430), Dpi.Px(126));
            BackColor = Color.FromArgb(22, 22, 22);
            ForeColor = Color.White;
            Font = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Regular);
            // Размеры считаем сами: WinForms-автомасштаб в рантайм-формах
            // даёт неверный коэффициент, и текст наезжает друг на друга.
            AutoScaleMode = AutoScaleMode.None;


            var title = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(12), Dpi.Px(402), Dpi.Px(20)),
                Text = "Windows Defender",
                Font = Dpi.CreateFont("Tahoma", 9.75f, FontStyle.Bold),
                ForeColor = Color.White,
            };

            _status = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(38), Dpi.Px(402), Dpi.Px(18)),
                Text = "Подготовка…",
                ForeColor = Color.FromArgb(200, 200, 200),
                AutoEllipsis = true,
            };

            _bar = new ProgressBar
            {
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(62), Dpi.Px(402), Dpi.Px(14)),
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 28,
            };

            _hint = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(86), Dpi.Px(402), Dpi.Px(26)),
                Text = "Не выключайте компьютер и не закрывайте окно.",
                ForeColor = Color.FromArgb(150, 150, 150),
            };

            Controls.Add(title);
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
