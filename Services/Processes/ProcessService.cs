using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using WOTBO.App.Logging;

namespace WOTBO.Services.Processes
{
    /// <summary>
    /// Реализация <see cref="IProcessService"/>.
    ///
    /// Семантика запуска сохранена: <c>hcmd</c> по-прежнему не блокирует
    /// вызывающий поток, <c>supercmd</c> по-прежнему ждёт завершения и
    /// складывает stdout+stderr в лог.
    /// </summary>
    public sealed class ProcessService : IProcessService
    {
        private const string Category = "Process";

        private readonly IAppLogger _log;

        /// <summary>
        /// Держим ссылки на запущенные процессы, иначе GC может собрать
        /// объект до Exited и потерять stdout/stderr.
        /// </summary>
        private readonly object _sync = new object();
        private readonly System.Collections.Generic.HashSet<Process> _running =
            new System.Collections.Generic.HashSet<Process>();

        public ProcessService(IAppLogger log)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public void StartCaptured(string command)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(command))
                {
                    throw new ArgumentException("пустая команда", nameof(command));
                }

                _log.Info(Category, "[CMD] Command: " + command);

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c chcp 65001 & {command}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };

                var watch = Stopwatch.StartNew();
                var process = new Process
                {
                    StartInfo = psi,
                    EnableRaisingEvents = true,
                };

                process.OutputDataReceived += (sender, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        _log.Debug(Category, "[CMD] Output: " + e.Data);
                    }
                };

                process.ErrorDataReceived += (sender, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        _log.Warn(Category, "[CMD] Error: " + e.Data);
                    }
                };

                process.Exited += (sender, e) =>
                {
                    try
                    {
                        // Дожидаемся окончания асинхронного чтения, чтобы
                        // последние строки попали в лог.
                        process.WaitForExit();
                        _log.Info(
                            Category,
                            "[CMD] exited pid=" + process.Id
                            + " code=" + process.ExitCode
                            + " за " + watch.ElapsedMilliseconds + " мс");
                    }
                    catch
                    {
                    }
                    finally
                    {
                        lock (_sync)
                        {
                            _running.Remove(process);
                        }

                        process.Dispose();
                    }
                };

                lock (_sync)
                {
                    _running.Add(process);
                }

                try
                {
                    process.Start();
                    _log.Info(
                        Category,
                        "[CMD] started pid=" + process.Id + ": " + command);

                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                }
                catch
                {
                    lock (_sync)
                    {
                        _running.Remove(process);
                    }

                    try
                    {
                        process.Dispose();
                    }
                    catch
                    {
                    }

                    throw;
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "[CMD] Error: " + ex.Message, ex);
                throw new InvalidOperationException("Не удалось запустить команду: " + command, ex);
            }
        }

        public Task StartCapturedAsync(string command)
        {
            return Task.Run(() => StartCaptured(command));
        }

        public void StartDetached(string command, bool hidden = false)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c {command}",
                };

                if (hidden)
                {
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                }

                Process process = Process.Start(psi);
                _log.Info(
                    Category,
                    "[CMD] detached pid=" + (process == null ? "?" : process.Id.ToString())
                    + " hidden=" + hidden + ": " + command);
                if (process != null)
                {
                    process.Dispose();
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "[CMD] Не удалось запустить: " + command, ex);
                throw new InvalidOperationException("Не удалось запустить команду: " + command, ex);
            }
        }

        public void StartPowerShell(string command)
        {
            try
            {
                Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell",
                    Arguments = $"/command {command}",
                    WindowStyle = ProcessWindowStyle.Hidden,
                });

                _log.Info(
                    Category,
                    "[PowerShell] started pid=" + (process == null ? "?" : process.Id.ToString())
                    + ": " + command);
                if (process != null)
                {
                    process.Dispose();
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "[PowerShell] Не удалось запустить: " + command, ex);
                throw new InvalidOperationException("Не удалось запустить PowerShell: " + command, ex);
            }
        }

        public void RunSuper(string command, string suPath)
        {
            ProcessOutput result = RunSuperResult(command, suPath);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "Команда с правами администратора завершилась с кодом " + result.ExitCode + ": " + command
                    + (string.IsNullOrWhiteSpace(result.Text) ? string.Empty : "\n" + result.Text.Trim()));
            }
        }

        /// <summary>Как <see cref="RunSuper"/>, но возвращает код возврата и вывод.</summary>
        public ProcessOutput RunSuperResult(string command, string suPath)
        {
            try
            {
                _log.Info(Category, "[SUPER] Command: " + command);
                var watch = Stopwatch.StartNew();

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $@"/c {suPath} /wrs cmd.exe /c {command}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };

                using (var process = new Process())
                {
                    process.StartInfo = psi;
                    process.Start();
                    _log.Info(Category, "[SUPER] started pid=" + process.Id);

                    // Читаем оба потока одновременно, иначе большой stderr
                    // переполнит канал и процесс встанет намертво.
                    Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                    Task<string> errorTask = process.StandardError.ReadToEndAsync();

                    bool exited = process.WaitForExit(10 * 60 * 1000);
                    if (!exited)
                    {
                        _log.Warn(Category, "[SUPER] таймаут, завершаем процесс: " + command);
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                    }

                    Task.WaitAll(new Task[] { outputTask, errorTask }, 10000);
                    string output = outputTask.IsCompleted ? outputTask.Result : string.Empty;
                    string error = errorTask.IsCompleted ? errorTask.Result : string.Empty;

                    string result = output + error;
                    if (!string.IsNullOrEmpty(result))
                    {
                        _log.Debug(Category, "[SUPER] " + result);
                    }

                    int code = exited ? process.ExitCode : -1;
                    if (code == 0)
                    {
                        _log.Info(
                            Category,
                            "[SUPER] exit=0 за " + watch.ElapsedMilliseconds + " мс");
                    }
                    else
                    {
                        _log.Error(
                            Category,
                            "[SUPER] exit=" + code
                            + " за " + watch.ElapsedMilliseconds + " мс: " + command,
                            null);
                    }

                    return new ProcessOutput(result, code);
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "[SUPER] Произошла ошибка: " + ex.Message, ex);
                return new ProcessOutput(ex.Message, -1);
            }
        }

        public bool OpenUrl(string url)
        {
            try
            {
                _log.Debug(Category, "[URL] открываю " + url);
                Process.Start(new ProcessStartInfo(url));
                return true;
            }
            catch (Exception ex)
            {
                _log.Warn(Category, "не удалось открыть ссылку " + url + ": " + ex.Message);
                return false;
            }
        }

        public Task<string> ReadOutputAsync(string fileName, string arguments)
        {
            return ReadOutputAsync(fileName, arguments, 0, null);
        }

        /// <summary>
        /// То же самое, но с ограничением времени: чужой exe может зависнуть
        /// (например, NvCameraEnable.exe ждёт ввода), и без таймаута вызов
        /// висел бы вечно.
        /// </summary>
        public Task<string> ReadOutputAsync(string fileName, string arguments, int timeoutMs)
        {
            return ReadOutputAsync(fileName, arguments, timeoutMs, null);
        }

        /// <param name="encoding">
        /// Кодировка вывода, если процесс пишет не в системной ANSI
        /// (например, PowerShell с <c>[Console]::OutputEncoding = UTF8</c>).
        /// </param>
        public Task<string> ReadOutputAsync(string fileName, string arguments, int timeoutMs, System.Text.Encoding encoding)
        {
            return Task.Run(() => RunProcess(fileName, arguments, timeoutMs, encoding, true).Text);
        }

        public Task<ProcessOutput> RunAsync(string fileName, string arguments, int timeoutMs, System.Text.Encoding encoding)
        {
            return Task.Run(() => RunProcess(fileName, arguments, timeoutMs, encoding, true));
        }

        public Task<ProcessOutput> RunAsyncQuiet(string fileName, string arguments, int timeoutMs, System.Text.Encoding encoding)
        {
            return Task.Run(() => RunProcess(fileName, arguments, timeoutMs, encoding, false));
        }

        public Task<string> ReadOutputQuietAsync(string fileName, string arguments, int timeoutMs)
        {
            return Task.Run(() => RunProcess(fileName, arguments, timeoutMs, null, false).Text);
        }

        /// <summary>
        /// Запуск процесса с чтением stdout/stderr через события. Старый
        /// ReadToEndAsync иногда не получал вывод bcdedit/netsh: процесс уже
        /// завершился, а задача чтения ждала закрытия потока. События
        /// дочитывают хвост после второго WaitForExit.
        /// </summary>
        private ProcessOutput RunProcess(
            string fileName,
            string arguments,
            int timeoutMs,
            Encoding encoding,
            bool warnOnNonZero = true)
        {
            var watch = Stopwatch.StartNew();
            _log.Debug(
                Category,
                "[RUN] start: " + fileName + " " + arguments
                + " (timeout=" + timeoutMs + " мс)");

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments ?? string.Empty,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                if (encoding != null)
                {
                    psi.StandardOutputEncoding = encoding;
                    psi.StandardErrorEncoding = encoding;
                }

                var stdout = new StringBuilder();
                var stderr = new StringBuilder();

                using (var process = new Process())
                {
                    process.StartInfo = psi;
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) stdout.AppendLine(e.Data);
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) stderr.AppendLine(e.Data);
                    };

                    process.Start();
                    _log.Debug(Category, "[RUN] started pid=" + process.Id + ": " + fileName);

                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    bool exited = true;
                    if (timeoutMs > 0 && !process.WaitForExit(timeoutMs))
                    {
                        exited = false;
                        _log.Warn(Category, "не ответил за " + timeoutMs + " мс, завершаем: " + fileName);

                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                            // процесс мог успеть выйти сам
                        }
                    }

                    // Второй WaitForExit нужен, чтобы события чтения успели
                    // получить последние строки. Для убитого процесса ждём
                    // ограниченно: Kill мог не сработать.
                    try
                    {
                        if (exited)
                        {
                            process.WaitForExit();
                        }
                        else
                        {
                            process.WaitForExit(2000);
                        }
                    }
                    catch
                    {
                    }

                    string text = stdout.ToString();
                    string err = stderr.ToString();

                    if (!string.IsNullOrEmpty(err))
                    {
                        _log.Debug(Category, "[OUTPUT] " + err.Trim());
                    }

                    int code = -1;
                    try
                    {
                        code = process.ExitCode;
                    }
                    catch
                    {
                    }

                    if (code == 0 && exited)
                    {
                        _log.Debug(
                            Category,
                            "[RUN] exit=0 за " + watch.ElapsedMilliseconds + " мс, "
                            + (text.Length + err.Length) + " символов: " + fileName);
                    }
                    else if (warnOnNonZero || !exited)
                    {
                        _log.Warn(
                            Category,
                            "[RUN] exit=" + code + " за " + watch.ElapsedMilliseconds + " мс, "
                            + (text.Length + err.Length) + " символов: " + fileName
                            + " " + arguments + (exited ? string.Empty : " (таймаут)"));
                    }
                    else
                    {
                        _log.Debug(
                            Category,
                            "[RUN] exit=" + code + " за " + watch.ElapsedMilliseconds + " мс, "
                            + (text.Length + err.Length) + " символов: " + fileName
                            + " " + arguments);
                    }

                    return new ProcessOutput(text + err, code);
                }
            }
            catch (Exception ex)
            {
                _log.Error(Category, "не удалось выполнить: " + fileName + " " + arguments, ex);
                return new ProcessOutput(string.Empty, -1);
            }
        }
    }
}
