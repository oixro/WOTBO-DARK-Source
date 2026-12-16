using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using WOTBO.Services.Defender;

namespace WOTBO.UI
{
    /// <summary>
    /// Окно прогресса в безопасном режиме: поясняет, что сейчас отключается
    /// или восстанавливается, показывает текущий этап и последние действия
    /// движка. Закрыть окно вручную нельзя, чтобы не мешать операции.
    /// </summary>
    public sealed class DefenderSafeModeProgressForm : LogDialogForm
    {
        private readonly string _phase;
        private readonly Label _heading;
        private readonly Label _status;
        private readonly LogProgressBar _bar;
        private readonly Label _hint;
        private readonly TextBox _details;
        private readonly Timer _timer;
        private readonly List<string> _steps = new List<string>();
        private readonly DateTime _baselineUtc;
        private bool _terminal;
        private DateTime _terminalUtc;
        private bool _closeAllowed;

        public DefenderSafeModeProgressForm(string phase)
            : base(DefenderProgressText.WindowTitle(NormalizePhase(phase)), 550, 316)
        {
            _phase = NormalizePhase(phase);
            _baselineUtc = ReadBaselineUtc();

            TopMost = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            CloseButtonEnabled = false;

            _heading = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(50), Dpi.Px(522), Dpi.Px(24)),
                Text = DefenderProgressText.Heading(_phase),
                Font = LogTheme.HeadingFont(),
                ForeColor = LogTheme.InfoColor,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            _status = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(78), Dpi.Px(522), Dpi.Px(22)),
                Text = DefenderProgressText.Waiting(_phase),
                Font = LogTheme.BodyFont(),
                ForeColor = LogTheme.TextColor,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            _bar = new LogProgressBar
            {
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(104), Dpi.Px(522), Dpi.Px(16)),
                Style = ProgressBarStyle.Marquee,
            };

            _hint = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(126), Dpi.Px(522), Dpi.Px(20)),
                Text = "Не выключайте компьютер и не запускайте другие действия.",
                ForeColor = LogTheme.MutedColor,
                Font = LogTheme.SmallFont(),
                BackColor = Color.Transparent,
                AutoEllipsis = true,
            };

            var detailsLabel = new Label
            {
                AutoSize = false,
                Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(150), Dpi.Px(522), Dpi.Px(16)),
                Text = "Ход операции:",
                ForeColor = LogTheme.MutedColor,
                Font = LogTheme.SmallBoldFont(),
                BackColor = Color.Transparent,
            };

            _details = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                TabStop = false,
                Font = Dpi.CreateFont("Tahoma", 8.25f, FontStyle.Regular),
            };
            Panel detailsPanel = LogTheme.CreateInputPanel(_details, Dpi.Px(8));
            detailsPanel.Bounds = new Rectangle(Dpi.Px(14), Dpi.Px(168), Dpi.Px(522), Dpi.Px(126));

            Controls.Add(_heading);
            Controls.Add(_status);
            Controls.Add(_bar);
            Controls.Add(_hint);
            Controls.Add(detailsLabel);
            Controls.Add(detailsPanel);

            RenderDetails();

            _timer = new Timer { Interval = 450 };
            _timer.Tick += OnTick;
            Shown += delegate
            {
                UpdateProgress();
                _timer.Start();
            };
            FormClosing += OnFormClosing;
        }

        private static string NormalizePhase(string phase)
        {
            return string.Equals(phase, DefenderEngine.PhaseRestore, StringComparison.OrdinalIgnoreCase)
                ? DefenderEngine.PhaseRestore
                : DefenderEngine.PhaseApply;
        }

        private static DateTime ReadBaselineUtc()
        {
            try
            {
                if (File.Exists(DefenderPaths.StateFile))
                {
                    DateTime write = File.GetLastWriteTimeUtc(DefenderPaths.StateFile);
                    if (write > DateTime.UtcNow.AddHours(-6))
                    {
                        return write.AddSeconds(-5);
                    }
                }
            }
            catch
            {
            }

            return DateTime.UtcNow.AddMinutes(-1);
        }

        private void OnTick(object sender, EventArgs e)
        {
            UpdateProgress();
        }

        private void UpdateProgress()
        {
            if (IsDisposed)
            {
                return;
            }

            try
            {
                DefenderRunResult state = DefenderEngine.ReadState();
                bool stateMatches = state != null
                    && (string.IsNullOrEmpty(state.Phase)
                        || string.Equals(state.Phase, _phase, StringComparison.OrdinalIgnoreCase));
                string stage = stateMatches && state.Stage != null
                    ? state.Stage.ToLowerInvariant()
                    : string.Empty;

                string[] lines = DefenderEngine.ReadLogTailForPhase(_phase, 40, _baselineUtc);
                string latest = null;
                bool detailsChanged = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string translated = DefenderProgressText.TranslateLine(lines[i], _phase);
                    if (string.IsNullOrEmpty(translated))
                    {
                        continue;
                    }

                    latest = translated;
                    if (AddStep(translated))
                    {
                        detailsChanged = true;
                    }
                }

                if (_terminal)
                {
                    if ((DateTime.UtcNow - _terminalUtc).TotalSeconds >= 10 && !_closeAllowed)
                    {
                        _closeAllowed = true;
                        CloseButtonEnabled = true;
                    }

                    return;
                }

                if (detailsChanged)
                {
                    RenderDetails();
                }

                if (stage == "applied" || stage == "restored" || stage == "failed"
                    || stage == "blocked" || stage == "aborted")
                {
                    _terminal = true;
                    _terminalUtc = DateTime.UtcNow;
                    _bar.Style = ProgressBarStyle.Continuous;
                    _bar.Value = _bar.Maximum;

                    bool failed = stage == "failed" || stage == "blocked" || stage == "aborted";
                    _status.ForeColor = failed ? LogTheme.ErrorColor : LogTheme.SuccessColor;
                    _status.Text = failed
                        ? DefenderProgressText.Failed(_phase)
                        : DefenderProgressText.Completed(_phase);

                    string finalLine = _status.Text;
                    if (failed && state != null && !string.IsNullOrWhiteSpace(state.Message))
                    {
                        finalLine += " (" + state.Message.Trim() + ")";
                    }

                    AddStep(finalLine);
                    RenderDetails();
                    return;
                }

                if (!string.IsNullOrEmpty(latest))
                {
                    _status.Text = latest;
                }
                else if (stage == "applying" || stage == "restoring")
                {
                    _status.Text = DefenderProgressText.Running(_phase);
                }
                else
                {
                    _status.Text = DefenderProgressText.Waiting(_phase);
                }
            }
            catch
            {
                // Файл состояния или журнал могут обновляться прямо сейчас.
            }
        }

        private bool AddStep(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            if (_steps.Count > 0
                && string.Equals(_steps[_steps.Count - 1], text, StringComparison.Ordinal))
            {
                return false;
            }

            _steps.Add(text);
            if (_steps.Count > 8)
            {
                _steps.RemoveAt(0);
            }

            return true;
        }

        private void RenderDetails()
        {
            string text = _steps.Count == 0
                ? DefenderProgressText.Waiting(_phase)
                : string.Join("\r\n", _steps);
            if (string.Equals(_details.Text, text, StringComparison.Ordinal))
            {
                return;
            }

            _details.Text = text;
            if (_details.IsHandleCreated)
            {
                _details.SelectionStart = _details.TextLength;
                _details.ScrollToCaret();
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_closeAllowed && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
