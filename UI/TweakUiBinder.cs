using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Services.Tweaks;

namespace WOTBO.UI
{
    /// <summary>
    /// Связка «чекбокс + стрелка отката + ITweak»: detect при старте,
    /// apply и rollback. Специфичные для UI шаги передаются колбэками,
    /// поэтому поведение остаётся прежним.
    /// </summary>
    public sealed class TweakUiBinder
    {
        private readonly string _id;
        private readonly CheckBox _checkBox;
        private readonly PictureBox _rollback;
        private readonly string _detectMessage;
        private readonly Action _onDetected;
        private readonly Action _beforeApply;
        private readonly Action _inApply;
        private readonly Action _afterApply;
        private readonly Action _inRollback;
        private readonly Action _afterRollback;
        private readonly Func<bool> _confirmApply;
        private readonly Func<bool> _confirmRollback;
        private readonly Func<Action, bool> _wrap;
        private readonly bool _disableOnApply;
        private readonly bool _showRollbackOnApply;
        private readonly bool _showRollbackOnDetect;
        private readonly bool _uncheckOnDetect;

        /// <summary>UI-контекст: detect идёт в фоне, а ShowApplied — в UI-потоке.</summary>
        private readonly SynchronizationContext _ui;

        public TweakUiBinder(
            string id,
            CheckBox checkBox,
            PictureBox rollback,
            string detectMessage = null,
            Action onDetected = null,
            Action beforeApply = null,
            Action inApply = null,
            Action afterApply = null,
            Action inRollback = null,
            Action afterRollback = null,
            Func<bool> confirmApply = null,
            Func<bool> confirmRollback = null,
            Func<Action, bool> wrap = null,
            bool disableOnApply = true,
            bool showRollbackOnApply = true,
            bool showRollbackOnDetect = true,
            bool uncheckOnDetect = false)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("id пуст", nameof(id));
            if (checkBox == null) throw new ArgumentNullException(nameof(checkBox));

            _id = id;
            _checkBox = checkBox;
            _checkBox.ForeColor = System.Drawing.Color.White;
            _checkBox.BackColor = System.Drawing.Color.Transparent;
            _rollback = rollback;
            _ui = SynchronizationContext.Current;
            _detectMessage = detectMessage;
            _onDetected = onDetected;
            _beforeApply = beforeApply;
            _inApply = inApply;
            _afterApply = afterApply;
            _inRollback = inRollback;
            _afterRollback = afterRollback;
            _confirmApply = confirmApply;
            _confirmRollback = confirmRollback;
            _wrap = wrap;
            _disableOnApply = disableOnApply;
            _showRollbackOnApply = showRollbackOnApply;
            _showRollbackOnDetect = showRollbackOnDetect;
            _uncheckOnDetect = uncheckOnDetect;
        }

        public string Id
        {
            get { return _id; }
        }

        /// <summary>
        /// Detect при старте. Возвращает true, если твик применён.
        /// Можно вызывать из фонового потока: UI обновляется через Post.
        /// </summary>
        public bool Detect()
        {
            var watch = Stopwatch.StartNew();
            TweakState state = Tweak().Detect(AppServices.TweakContext);
            watch.Stop();
            return CompleteDetect(state, watch);
        }

        private bool CompleteDetect(TweakState state, Stopwatch watch)
        {
            Log.Debug(
                "Tweak:" + _id,
                "detect=" + state + " за " + watch.ElapsedMilliseconds + " мс");

            if (state == TweakState.Unavailable)
            {
                ShowUnavailable();
                return false;
            }

            try
            {
                AppServices.Tweaks.Reconcile(_id, state == TweakState.Applied);
            }
            catch (Exception exception)
            {
                Log.Error("Tweak:" + _id, "reconcile: " + exception.Message, exception);
            }

            if (state != TweakState.Applied)
            {
                return false;
            }

            ShowApplied();
            return true;
        }

        /// <summary>
        /// Тяжёлый Detect (WMI, netsh, PowerShell) в фоне: окно не замирает,
        /// а состояние применяется уже в UI-потоке.
        /// </summary>
        public void DetectInBackground()
        {
            Task.Run(delegate
            {
                TweakState state;
                var watch = Stopwatch.StartNew();

                try
                {
                    state = Tweak().Detect(AppServices.TweakContext);
                }
                catch (Exception exception)
                {
                    Log.Error("Tweak:" + _id, "detect: " + exception.Message, exception);
                    return;
                }

                watch.Stop();

                Log.Debug(
                    "Tweak:" + _id,
                    "detect=" + state + " за " + watch.ElapsedMilliseconds + " мс");

                if (state == TweakState.Unavailable)
                {
                    if (_ui != null)
                    {
                        _ui.Post(delegate { ShowUnavailable(); }, null);
                    }
                    else if (_checkBox.IsHandleCreated)
                    {
                        _checkBox.BeginInvoke(new Action(ShowUnavailable));
                    }

                    return;
                }

                try
                {
                    AppServices.Tweaks.Reconcile(_id, state == TweakState.Applied);
                }
                catch (Exception exception)
                {
                    Log.Error("Tweak:" + _id, "reconcile: " + exception.Message, exception);
                }

                if (state != TweakState.Applied)
                {
                    return;
                }

                // Вкладка могла ещё ни разу не открываться: у контролов на
                // скрытой панели нет хендла, старый BeginInvoke молча не
                // выполнялся — и твик выглядел доступным, хотя уже применён.
                if (_ui != null)
                {
                    _ui.Post(delegate { ShowApplied(); }, null);
                    return;
                }

                if (_checkBox.IsHandleCreated)
                {
                    _checkBox.BeginInvoke(new Action(ShowApplied));
                }
            });
        }

        private bool IsDisposed()
        {
            return _checkBox == null || _checkBox.IsDisposed || _checkBox.Disposing;
        }

        private bool IsOnUiThread()
        {
            if (_ui != null)
            {
                return ReferenceEquals(SynchronizationContext.Current, _ui);
            }

            return !_checkBox.InvokeRequired;
        }

        private void PostToUi(Action action)
        {
            if (_ui != null)
            {
                _ui.Post(delegate { action(); }, null);
                return;
            }

            Control root = _checkBox.FindForm();
            if (root != null && root.IsHandleCreated)
            {
                try
                {
                    root.BeginInvoke(action);
                }
                catch
                {
                }
            }
        }

        /// <summary>Твик не применим на этой системе: строку оставляем, но выключаем.</summary>
        private void ShowUnavailable()
        {
            if (IsDisposed())
            {
                return;
            }

            if (!IsOnUiThread())
            {
                PostToUi(new Action(ShowUnavailable));
                return;
            }

            _checkBox.Enabled = false;
            _checkBox.Checked = false;
            if (_rollback != null)
            {
                _rollback.Visible = false;
            }
        }

        /// <summary>Пометки «применён» в интерфейсе (всегда в UI-потоке).</summary>
        private void ShowApplied()
        {
            if (IsDisposed())
            {
                return;
            }

            if (!IsOnUiThread())
            {
                PostToUi(new Action(ShowApplied));
                return;
            }

            if (!string.IsNullOrEmpty(_detectMessage))
            {
                Log.Info("Tweak:" + _id, _detectMessage);
            }

            _checkBox.Enabled = false;
            if (_uncheckOnDetect)
            {
                _checkBox.Checked = false;
            }

            if (_showRollbackOnDetect)
            {
                if (_rollback != null) _rollback.Visible = true;
            }

            if (_onDetected != null)
            {
                _onDetected();
            }
        }

        /// <summary>Отметить твик для INSANE MODE, если он доступен.</summary>
        public bool CheckIfAvailable()
        {
            if (_checkBox == null || _checkBox.IsDisposed || !_checkBox.Enabled)
            {
                return false;
            }

            _checkBox.Checked = true;
            return true;
        }

        /// <summary>Применить, если чекбокс отмечен.</summary>
        public void Apply()
        {
            if (!_checkBox.Checked || !_checkBox.Enabled)
            {
                return;
            }

            if (_confirmApply != null && !_confirmApply())
            {
                _checkBox.Checked = false;
                return;
            }

            if (_beforeApply != null)
            {
                _beforeApply();
            }

            try
            {
                RunWrapped(delegate
                {
                    using (TweakScope scope = TweakScope.Apply(_id))
                    {
                        try
                        {
                            Tweak().Apply(AppServices.TweakContext);

                            if (_inApply != null)
                            {
                                _inApply();
                            }
                        }
                        catch
                        {
                            scope.Abort();
                            throw;
                        }
                    }
                });
            }
            catch (Exception exception)
            {
                _checkBox.Checked = false;
                _checkBox.Enabled = true;
                _checkBox.Invalidate();

                Log.Error("Tweak:" + _id, "применение не удалось", exception);

                string message = exception is TweakApplyException
                    ? exception.Message
                    : "Не удалось применить твик.\n\n" + exception.Message;

                MessageBox.Show(message, "WOTBO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _checkBox.Checked = false;
            if (_disableOnApply)
            {
                _checkBox.Enabled = false;
            }

            if (_showRollbackOnApply)
            {
                if (_rollback != null) _rollback.Visible = true;
            }

            if (_afterApply != null)
            {
                _afterApply();
            }
        }

        /// <summary>Штатный откат из обработчика стрелки.</summary>
        public void Rollback()
        {
            if (_confirmRollback != null && !_confirmRollback())
            {
                return;
            }

            try
            {
                RunWrapped(delegate
                {
                    using (TweakScope scope = TweakScope.Rollback(_id))
                    {
                        Tweak().Rollback(AppServices.TweakContext);
                        scope.DeferStateRestore = Tweak().DeferStateRestoreAfterRollback;
                        if (_inRollback != null)
                        {
                            _inRollback();
                        }
                    }
                });
            }
            catch (Exception exception)
            {
                Log.Error("Tweak:" + _id, "откат не удался", exception);
                if (!IsDisposed())
                {
                    MessageBox.Show(
                        "Не удалось полностью выполнить откат.\n\n" + exception.Message +
                        "\n\nБэкап сохранён — исправьте причину и повторите откат.",
                        "WOTBO",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }

                return;
            }

            _checkBox.Checked = false;
            _checkBox.Enabled = true;
            if (_rollback != null) _rollback.Visible = false;

            if (_afterRollback != null)
            {
                _afterRollback();
            }
        }

        /// <summary>
        /// Выполнить блок в обёртке (например, в окне прогресса). Ошибку
        /// обёртки не глотаем: обёртка обязана вернуть false или бросить
        /// исключение, иначе успех твика был бы ложным.
        /// </summary>
        private void RunWrapped(Action action)
        {
            if (_wrap == null)
            {
                action();
                return;
            }

            if (!_wrap(action))
            {
                throw new InvalidOperationException(
                    "Операция не завершилась успешно (окно прогресса сообщило об ошибке). См. лог.");
            }
        }

        private ITweak Tweak()
        {
            return AppServices.TweakCatalog.Get(_id);
        }
    }
}
