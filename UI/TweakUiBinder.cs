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
        private readonly Func<bool> _inApply;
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
        private readonly Action<string> _onDetectError;
        private readonly Action _onOperationStarted;
        private readonly Action _onOperationEnded;

        /// <summary>UI-контекст: detect идёт в фоне, а ShowApplied — в UI-потоке.</summary>
        private readonly SynchronizationContext _ui;

        public TweakUiBinder(
            string id,
            CheckBox checkBox,
            PictureBox rollback,
            string detectMessage = null,
            Action onDetected = null,
            Action beforeApply = null,
            Func<bool> inApply = null,
            Action afterApply = null,
            Action inRollback = null,
            Action afterRollback = null,
            Func<bool> confirmApply = null,
            Func<bool> confirmRollback = null,
            Func<Action, bool> wrap = null,
            bool disableOnApply = true,
            bool showRollbackOnApply = true,
            bool showRollbackOnDetect = true,
            bool uncheckOnDetect = false,
            Action<string> onDetectError = null,
            Action onOperationStarted = null,
            Action onOperationEnded = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("id пуст", nameof(id));
            if (checkBox == null) throw new ArgumentNullException(nameof(checkBox));

            _id = id;
            _checkBox = checkBox;
            _checkBox.ForeColor = LogTheme.TextColor;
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
            _onDetectError = onDetectError;
            _onOperationStarted = onOperationStarted;
            _onOperationEnded = onOperationEnded;

            // Стрелка отката не должна быть видна до завершения стартового Detect.
            if (_rollback != null)
            {
                _rollback.Visible = false;
            }
        }

        public string Id
        {
            get { return _id; }
        }

        /// <summary>Чекбокс твика в интерфейсе.</summary>
        public CheckBox CheckBox
        {
            get { return _checkBox; }
        }

        /// <summary>Стрелка отката твика (может отсутствовать).</summary>
        public PictureBox RollbackArrow
        {
            get { return _rollback; }
        }

        /// <summary>Detect завершён (успешно или с ошибкой).</summary>
        public bool IsDetected { get; private set; }

        /// <summary>Detect завершился ошибкой; состояние твика неизвестно.</summary>
        public bool DetectFailed { get; private set; }

        /// <summary>Текст последней ошибки Detect.</summary>
        public string DetectError { get; private set; }

        /// <summary>Вызывается один раз после завершения Detect в UI-потоке.</summary>
        public event Action<TweakUiBinder> DetectCompleted;

        /// <summary>
        /// Detect при старте. Возвращает true, если твик применён.
        /// Можно вызывать из фонового потока: UI обновляется через Post.
        /// </summary>
        public bool Detect()
        {
            var watch = Stopwatch.StartNew();
            try
            {
                try
                {
                    TweakState state = Tweak().Detect(AppServices.TweakContext);
                    watch.Stop();
                    return CompleteDetect(state, watch);
                }
                catch (Exception exception)
                {
                    HandleDetectFailure(exception);
                    return false;
                }
            }
            finally
            {
                RaiseDetectCompleted();
            }
        }

        private bool CompleteDetect(TweakState state, Stopwatch watch)
        {
            IsDetected = true;
            Log.Debug(
                "Tweak:" + _id,
                "detect=" + state + " за " + watch.ElapsedMilliseconds + " мс");

            if (state == TweakState.Unavailable)
            {
                RunOnUi(ShowUnavailable);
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

            RunOnUi(ShowApplied);
            return true;
        }

        /// <summary>
        /// Тяжёлый Detect (WMI, netsh, PowerShell) в фоне: окно не замирает,
        /// а состояние применяется уже в UI-потоке.
        /// </summary>
        public Task DetectInBackground()
        {
            return Task.Run(delegate
            {
                var watch = Stopwatch.StartNew();
                try
                {
                    try
                    {
                        TweakState state = Tweak().Detect(AppServices.TweakContext);
                        watch.Stop();

                        Log.Debug(
                            "Tweak:" + _id,
                            "detect=" + state + " за " + watch.ElapsedMilliseconds + " мс");

                        if (state == TweakState.Unavailable)
                        {
                            RunOnUi(ShowUnavailable);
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
                        // скрытой панели нет хендла, поэтому обновляем UI через
                        // сохранённый SynchronizationContext, а не BeginInvoke.
                        RunOnUi(ShowApplied);
                    }
                    catch (Exception exception)
                    {
                        HandleDetectFailure(exception);
                    }
                }
                finally
                {
                    RaiseDetectCompleted();
                }
            });
        }

        private void HandleDetectFailure(Exception exception)
        {
            DetectFailed = true;
            DetectError = exception == null ? "Ошибка проверки" : exception.Message;
            IsDetected = true;
            Log.Error("Tweak:" + _id, "detect: " + DetectError, exception);
            RunOnUi(ShowDetectFailure);
        }

        private void RaiseDetectCompleted()
        {
            RunOnUi(delegate
            {
                Action<TweakUiBinder> handler = DetectCompleted;
                if (handler != null)
                {
                    handler(this);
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

            return _checkBox != null && !_checkBox.IsDisposed && !_checkBox.InvokeRequired;
        }

        /// <summary>Выполнить действие в UI-потоке: сразу или через Post.</summary>
        private void RunOnUi(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (IsOnUiThread())
            {
                action();
                return;
            }

            PostToUi(action);
        }

        private void PostToUi(Action action)
        {
            if (_ui != null)
            {
                try
                {
                    _ui.Post(delegate { action(); }, null);
                }
                catch
                {
                }

                return;
            }

            Control root = _checkBox == null || IsDisposed() ? null : _checkBox.FindForm();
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

            _checkBox.Enabled = false;
            _checkBox.Checked = false;
            if (_rollback != null)
            {
                _rollback.Visible = false;
            }
        }

        /// <summary>Ошибка Detect: не роняем старт, выключаем строку и скрываем откат.</summary>
        private void ShowDetectFailure()
        {
            if (IsDisposed())
            {
                return;
            }

            _checkBox.Enabled = false;
            _checkBox.Checked = false;
            if (_rollback != null)
            {
                _rollback.Visible = false;
            }

            if (_onDetectError != null)
            {
                try
                {
                    _onDetectError(DetectError);
                }
                catch (Exception exception)
                {
                    Log.Error("Tweak:" + _id, "onDetectError: " + exception.Message, exception);
                }
            }
        }

        /// <summary>Пометки «применён» в интерфейсе (всегда в UI-потоке).</summary>
        private void ShowApplied()
        {
            if (IsDisposed())
            {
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

            bool external = AppServices.Tweaks.IsExternalMatch(_id);
            if (external)
            {
                Log.Debug("Tweak:" + _id, "значение уже совпадает с Windows — откат не показывается");
                if (_rollback != null) _rollback.Visible = false;
            }
            else if (_showRollbackOnDetect)
            {
                if (_rollback != null) _rollback.Visible = true;
            }

            if (_onDetected != null)
            {
                _onDetected();
            }
        }

        /// <summary>Применить, если чекбокс отмечен.</summary>
        public void Apply()
        {
            if (!_checkBox.Checked || !_checkBox.Enabled)
            {
                return;
            }

            if (_onOperationStarted != null)
            {
                _onOperationStarted();
            }

            try
            {
                if (_confirmApply != null && !_confirmApply())
                {
                    _checkBox.Checked = false;
                    return;
                }

                if (_beforeApply != null)
                {
                    _beforeApply();
                }

                bool cancelledByUser = false;
                try
                {
                    RunWrapped(delegate
                    {
                        using (TweakScope scope = TweakScope.Apply(_id))
                        {
                            try
                            {
                                Tweak().Apply(AppServices.TweakContext);

                                if (_inApply != null && !_inApply())
                                {
                                    cancelledByUser = true;
                                    scope.Abort();
                                    return;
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

                    WotboMessageBox.Show(message, "WOTBO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (cancelledByUser)
                {
                    Log.Info("Tweak:" + _id, "применение отменено пользователем");
                    _checkBox.Checked = false;
                    _checkBox.Enabled = true;
                    _checkBox.Invalidate();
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
            finally
            {
                if (_onOperationEnded != null)
                {
                    _onOperationEnded();
                }
            }
        }

        /// <summary>Штатный откат из обработчика стрелки.</summary>
        public void Rollback()
        {
            if (AppServices.Tweaks.IsExternalMatch(_id))
            {
                Log.Warn("Tweak:" + _id, "значение уже совпадало с Windows — откат пропущен");
                return;
            }

            if (_onOperationStarted != null)
            {
                _onOperationStarted();
            }

            try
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
                            try
                            {
                                Tweak().Rollback(AppServices.TweakContext);
                                scope.DeferStateRestore = Tweak().DeferStateRestoreAfterRollback;
                                if (_inRollback != null)
                                {
                                    _inRollback();
                                }
                            }
                            catch
                            {
                                scope.AbortRollback();
                                throw;
                            }
                        }
                    });
                }
                catch (Exception exception)
                {
                    Log.Error("Tweak:" + _id, "откат не удался", exception);
                    if (!IsDisposed())
                    {
                        bool hasBackup = AppServices.Tweaks.HasBackup(_id);
                        WotboMessageBox.Show(
                            "Не удалось полностью выполнить откат.\n\n" + exception.Message +
                            "\n\n" + (hasBackup
                                ? "Бэкап сохранён — исправьте причину и повторите откат."
                                : "Состояние сохранено — исправьте причину и повторите откат."),
                            "WOTBO",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }

                    Log.Warn("Tweak:" + _id, "откат не выполнен — действие после отката пропущено");
                    return;
                }

                _checkBox.Checked = false;
                _checkBox.Enabled = true;
                if (_rollback != null)
                {
                    WotboRollbackArrow arrow = _rollback as WotboRollbackArrow;
                    if (arrow != null)
                    {
                        arrow.HideAfterRollback();
                    }
                    else
                    {
                        _rollback.Visible = false;
                    }
                }

                InvokeAfterRollbackSafely();
            }
            finally
            {
                if (_onOperationEnded != null)
                {
                    _onOperationEnded();
                }
            }
        }

        private void InvokeAfterRollbackSafely()
        {
            if (_afterRollback == null)
            {
                return;
            }

            try
            {
                _afterRollback();
            }
            catch (Exception exception)
            {
                Log.Error("Tweak:" + _id, "действие после отката не удалось", exception);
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
