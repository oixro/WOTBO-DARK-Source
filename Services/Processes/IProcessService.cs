using System.Threading.Tasks;

namespace WOTBO.Services.Processes
{
    /// <summary>
    /// Запуск внешних процессов с прежней семантикой WOTBO.
    ///
    /// Важно: <see cref="StartCaptured"/> и <see cref="StartCapturedAsync"/>
    /// не ждут завершения — это бывшие <c>hcmd</c>/<c>hcmdAsync</c>.
    /// <see cref="RunSuper"/> ждёт и читает вывод, как бывший <c>supercmd</c>,
    /// потому что через него работают операции Defender.
    /// </summary>
    public interface IProcessService
    {
        /// <summary>
        /// Бывший <c>hcmd</c>: <c>cmd /c chcp 65001 &amp; command</c>,
        /// скрытое окно, stdout/stderr в лог, без ожидания.
        /// </summary>
        void StartCaptured(string command);

        /// <summary>Бывший <c>hcmdAsync</c>: то же самое через Task.Run.</summary>
        Task StartCapturedAsync(string command);

        /// <summary>
        /// Бывший <c>scmd</c>: <c>cmd /c command</c>. Если <paramref name="hidden"/>,
        /// окно скрывается (так делали EulaForm/MsiModeForm).
        /// </summary>
        void StartDetached(string command, bool hidden = false);

        /// <summary>Бывший <c>powershell</c>: <c>powershell /command command</c>, скрыто.</summary>
        void StartPowerShell(string command);

        /// <summary>
        /// Бывший <c>supercmd</c>: <c>{suPath} /wrs cmd.exe /c command</c>.
        /// Отдельный метод, не сливается с обычным запуском.
        /// </summary>
        void RunSuper(string command, string suPath);

        /// <summary>
        /// То же, что <see cref="RunSuper"/>, но возвращает код возврата и
        /// вывод, не бросая исключение. Нужно для точной проверки результата.
        /// </summary>
        ProcessOutput RunSuperResult(string command, string suPath);

        /// <summary>Открыть URL. Возвращает <c>false</c>, если браузер не открылся.</summary>
        bool OpenUrl(string url);

        /// <summary>
        /// Запустить процесс, дождаться завершения и вернуть stdout+stderr.
        /// Нужно для DISM и NvCameraEnable.exe.
        /// </summary>
        Task<string> ReadOutputAsync(string fileName, string arguments);

        /// <summary>
        /// То же, но с таймаутом: по истечении процесс завершается, а метод
        /// возвращает то, что успел прочитать. <paramref name="timeoutMs"/> = 0 —
        /// ждать бесконечно (как раньше).
        /// </summary>
        Task<string> ReadOutputAsync(string fileName, string arguments, int timeoutMs);

        /// <summary>То же, но с явной кодировкой вывода процесса.</summary>
        Task<string> ReadOutputAsync(string fileName, string arguments, int timeoutMs, System.Text.Encoding encoding);

        /// <summary>
        /// То же, но возвращает и код возврата: нужен, чтобы отличить
        /// «команда отработала» от «команда молча отказалась».
        /// </summary>
        Task<ProcessOutput> RunAsync(string fileName, string arguments, int timeoutMs, System.Text.Encoding encoding);

        /// <summary>
        /// Как <see cref="RunAsync"/>, но ожидаемые ненулевые коды выхода
        /// (например, compact /CompactOS:query = 102) пишутся только в DEBUG.
        /// </summary>
        Task<ProcessOutput> RunAsyncQuiet(string fileName, string arguments, int timeoutMs, System.Text.Encoding encoding);

        /// <summary>Как <see cref="ReadOutputAsync"/>, но без WARN на ненулевой выход.</summary>
        Task<string> ReadOutputQuietAsync(string fileName, string arguments, int timeoutMs);
    }
}
