using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using WOTBO.App.Logging;

namespace WOTBO.Services.Privileges
{
    public sealed class TrustedInstallerException : Exception
    {
        public TrustedInstallerException(string step, string message, int win32Error, Exception inner = null)
            : base(BuildMessage(step, message, win32Error), inner)
        {
            Step = step ?? string.Empty;
            Win32Error = win32Error;
        }

        public string Step { get; }

        public int Win32Error { get; }

        private static string BuildMessage(string step, string message, int win32Error)
        {
            string text = "TrustedInstaller";
            if (!string.IsNullOrEmpty(step))
            {
                text += " (" + step + ")";
            }

            text += ": " + (message ?? "ошибка");
            if (win32Error != 0)
            {
                text += " (код " + win32Error + ": " + new Win32Exception(win32Error).Message + ")";
            }

            return text;
        }
    }

    /// <summary>
    /// Потоковая имперсонация под токеном TrustedInstaller. Все прямые
    /// Win32-операции с реестром/файлами выполняются внутри using-блока.
    /// </summary>
    public sealed class TrustedInstallerScope : IDisposable
    {
        private readonly IAppLogger _log;
        private readonly string _category;
        private readonly string _operation;
        private readonly Stopwatch _watch;
        private bool _disposed;

        internal TrustedInstallerScope(IAppLogger log, string category, string operation, Stopwatch watch)
        {
            _log = log;
            _category = category;
            _operation = operation;
            _watch = watch;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (!TrustedInstaller.RevertToSelfNative())
            {
                int error = Marshal.GetLastWin32Error();
                if (_log != null)
                {
                    _log.Error(
                        _category,
                        "[TI] не удалось завершить имперсонацию: код " + error + ": "
                        + new Win32Exception(error).Message,
                        null);
                }
            }
            else if (_log != null)
            {
                _log.Debug(
                    _category,
                    "[TI] " + _operation + ": имперсонация завершена за " + _watch.ElapsedMilliseconds + " мс");
            }
        }
    }

    /// <summary>
    /// Нативный доступ к токену службы TrustedInstaller: включение
    /// SeDebugPrivilege, запуск службы при необходимости, дублирование токена
    /// и имперсонация текущего потока. Внешний su.exe больше не нужен.
    /// </summary>
    public static class TrustedInstaller
    {
        private const string Category = "Privileges";
        private const string ServiceName = "TrustedInstaller";
        private const int ServiceStartTimeoutMs = 20000;
        private const int ServicePollMs = 200;

        private const uint TOKEN_QUERY = 0x0008;
        private const uint TOKEN_DUPLICATE = 0x0002;
        private const uint TOKEN_IMPERSONATE = 0x0004;
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_ADJUST_DEFAULT = 0x0080;
        private const uint TOKEN_ADJUST_SESSIONID = 0x0100;
        private const uint TOKEN_ALL_ACCESS = 0x000F01FF;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;
        private const int ERROR_SUCCESS = 0;
        private const int ERROR_NOT_ALL_ASSIGNED = 1300;
        private const int ERROR_SERVICE_ALREADY_RUNNING = 1056;

        private const uint SC_MANAGER_CONNECT = 0x0001;
        private const uint SERVICE_QUERY_STATUS = 0x0004;
        private const uint SERVICE_START = 0x0010;
        private const uint SERVICE_STOPPED = 1;
        private const uint SERVICE_START_PENDING = 2;
        private const uint SERVICE_STOP_PENDING = 3;
        private const uint SERVICE_RUNNING = 4;
        private const int SC_STATUS_PROCESS_INFO = 0;

        private const int SecurityImpersonation = 2;
        private const int TokenImpersonation = 2;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        private static readonly string[] AllPrivileges =
        {
            "SeAssignPrimaryTokenPrivilege",
            "SeAuditPrivilege",
            "SeBackupPrivilege",
            "SeChangeNotifyPrivilege",
            "SeCreateGlobalPrivilege",
            "SeCreatePagefilePrivilege",
            "SeCreatePermanentPrivilege",
            "SeCreateSymbolicLinkPrivilege",
            "SeCreateTokenPrivilege",
            "SeDebugPrivilege",
            "SeDelegateSessionUserImpersonatePrivilege",
            "SeEnableDelegationPrivilege",
            "SeImpersonatePrivilege",
            "SeIncreaseBasePriorityPrivilege",
            "SeIncreaseWorkingSetPrivilege",
            "SeIncreaseQuotaPrivilege",
            "SeLoadDriverPrivilege",
            "SeLockMemoryPrivilege",
            "SeMachineAccountPrivilege",
            "SeManageVolumePrivilege",
            "SeProfileSingleProcessPrivilege",
            "SeRelabelPrivilege",
            "SeRemoteShutdownPrivilege",
            "SeRestorePrivilege",
            "SeSecurityPrivilege",
            "SeShutdownPrivilege",
            "SeSyncAgentPrivilege",
            "SeSystemEnvironmentPrivilege",
            "SeSystemProfilePrivilege",
            "SeSystemtimePrivilege",
            "SeTakeOwnershipPrivilege",
            "SeTcbPrivilege",
            "SeTimeZonePrivilege",
            "SeTrustedCredManAccessPrivilege",
            "SeUndockPrivilege",
            "SeUnsolicitedInputPrivilege",
        };

        private static readonly object Sync = new object();
        private static IntPtr _cachedToken = IntPtr.Zero;

        public static TrustedInstallerScope Enter(IAppLogger log, string category, string operation)
        {
            IAppLogger logger = log ?? NullAppLoggerInstance();
            string cat = string.IsNullOrEmpty(category) ? Category : category;
            string op = operation ?? "привилегированная операция";
            var watch = Stopwatch.StartNew();

            IntPtr token = GetToken(logger);
            if (!SetThreadToken(IntPtr.Zero, token))
            {
                int error = Marshal.GetLastWin32Error();
                logger.Warn(
                    cat,
                    "[TI] не удалось войти в токен TrustedInstaller (" + error + ": "
                    + new Win32Exception(error).Message + "), получаю токен заново");
                InvalidateCache();
                token = GetToken(logger);
                if (!SetThreadToken(IntPtr.Zero, token))
                {
                    error = Marshal.GetLastWin32Error();
                    throw new TrustedInstallerException("имперсонация", "SetThreadToken не выполнен", error);
                }
            }

            logger.Debug(cat, "[TI] " + op + ": имперсонация TrustedInstaller");
            return new TrustedInstallerScope(logger, cat, op, watch);
        }

        /// <summary>Проверка, что токен можно получить и имперсонация работает.</summary>
        public static bool EnsureAvailable(IAppLogger log)
        {
            IAppLogger logger = log ?? NullAppLoggerInstance();
            try
            {
                using (Enter(logger, Category, "проверка токена"))
                {
                }

                return true;
            }
            catch (Exception exception)
            {
                logger.Error(Category, "TrustedInstaller недоступен: " + exception.Message, exception);
                return false;
            }
        }

        internal static bool RevertToSelfNative()
        {
            return RevertToSelf();
        }

        private static IAppLogger NullAppLoggerInstance()
        {
            return new NullAppLogger();
        }

        private static IntPtr GetToken(IAppLogger log)
        {
            lock (Sync)
            {
                if (_cachedToken != IntPtr.Zero)
                {
                    return _cachedToken;
                }

                _cachedToken = AcquireToken(log);
                return _cachedToken;
            }
        }

        private static void InvalidateCache()
        {
            lock (Sync)
            {
                if (_cachedToken != IntPtr.Zero)
                {
                    CloseHandle(_cachedToken);
                    _cachedToken = IntPtr.Zero;
                }
            }
        }

        private static IntPtr AcquireToken(IAppLogger log)
        {
            var watch = Stopwatch.StartNew();

            EnsureOwnPrivilege(log, "SeDebugPrivilege", true);
            EnsureOwnPrivilege(log, "SeImpersonatePrivilege", false);

            IntPtr scm = IntPtr.Zero;
            IntPtr service = IntPtr.Zero;
            IntPtr process = IntPtr.Zero;
            IntPtr processToken = IntPtr.Zero;
            IntPtr duplicate = IntPtr.Zero;

            try
            {
                scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
                if (scm == IntPtr.Zero)
                {
                    throw new TrustedInstallerException(
                        "менеджер служб", "OpenSCManager не выполнен", Marshal.GetLastWin32Error());
                }

                service = OpenServiceW(scm, ServiceName, SERVICE_QUERY_STATUS | SERVICE_START);
                if (service == IntPtr.Zero)
                {
                    throw new TrustedInstallerException(
                        "служба TrustedInstaller", "OpenService не выполнен", Marshal.GetLastWin32Error());
                }

                uint processId = EnsureServiceRunning(service, log, watch);
                process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, unchecked((int)processId));
                if (process == IntPtr.Zero)
                {
                    throw new TrustedInstallerException(
                        "процесс TrustedInstaller (PID " + processId + ")",
                        "OpenProcess не выполнен",
                        Marshal.GetLastWin32Error());
                }

                if (!OpenProcessToken(process, TOKEN_DUPLICATE, out processToken))
                {
                    throw new TrustedInstallerException(
                        "токен процесса TrustedInstaller", "OpenProcessToken не выполнен", Marshal.GetLastWin32Error());
                }

                if (!DuplicateTokenEx(
                    processToken,
                    TOKEN_ALL_ACCESS,
                    IntPtr.Zero,
                    SecurityImpersonation,
                    TokenImpersonation,
                    out duplicate))
                {
                    throw new TrustedInstallerException(
                        "дублирование токена TrustedInstaller",
                        "DuplicateTokenEx не выполнен",
                        Marshal.GetLastWin32Error());
                }

                int enabled = EnableAllPrivileges(duplicate, log);
                log.Info(
                    Category,
                    "токен TrustedInstaller получен (PID " + processId + ", привилегий "
                    + enabled + "/" + AllPrivileges.Length + ", за " + watch.ElapsedMilliseconds + " мс)");

                IntPtr result = duplicate;
                duplicate = IntPtr.Zero;
                return result;
            }
            finally
            {
                if (duplicate != IntPtr.Zero) CloseHandle(duplicate);
                if (processToken != IntPtr.Zero) CloseHandle(processToken);
                if (process != IntPtr.Zero) CloseHandle(process);
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                if (scm != IntPtr.Zero) CloseServiceHandle(scm);
            }
        }

        private static uint EnsureServiceRunning(IntPtr service, IAppLogger log, Stopwatch watch)
        {
            SERVICE_STATUS_PROCESS status;
            uint bytesNeeded;
            if (!QueryServiceStatusEx(
                service,
                SC_STATUS_PROCESS_INFO,
                out status,
                (uint)Marshal.SizeOf(typeof(SERVICE_STATUS_PROCESS)),
                out bytesNeeded))
            {
                throw new TrustedInstallerException(
                    "состояние службы TrustedInstaller",
                    "QueryServiceStatusEx не выполнен",
                    Marshal.GetLastWin32Error());
            }

            if (status.dwCurrentState != SERVICE_RUNNING)
            {
                if (status.dwCurrentState == SERVICE_STOPPED || status.dwCurrentState == SERVICE_STOP_PENDING)
                {
                    if (!StartServiceW(service, 0, IntPtr.Zero))
                    {
                        int startError = Marshal.GetLastWin32Error();
                        if (startError != ERROR_SERVICE_ALREADY_RUNNING)
                        {
                            throw new TrustedInstallerException(
                                "запуск службы TrustedInstaller", "StartService не выполнен", startError);
                        }
                    }
                }

                uint lastState = status.dwCurrentState;
                bool running = false;
                while (watch.ElapsedMilliseconds < ServiceStartTimeoutMs)
                {
                    Thread.Sleep(ServicePollMs);
                    if (!QueryServiceStatusEx(
                        service,
                        SC_STATUS_PROCESS_INFO,
                        out status,
                        (uint)Marshal.SizeOf(typeof(SERVICE_STATUS_PROCESS)),
                        out bytesNeeded))
                    {
                        throw new TrustedInstallerException(
                            "ожидание службы TrustedInstaller",
                            "QueryServiceStatusEx не выполнен",
                            Marshal.GetLastWin32Error());
                    }

                    if (status.dwCurrentState != lastState)
                    {
                        log.Debug(
                            Category,
                            "служба TrustedInstaller: состояние " + lastState + " -> " + status.dwCurrentState);
                        lastState = status.dwCurrentState;
                    }

                    if (status.dwCurrentState == SERVICE_RUNNING)
                    {
                        running = true;
                        break;
                    }

                    if (status.dwCurrentState == SERVICE_STOPPED)
                    {
                        throw new TrustedInstallerException(
                            "запуск службы TrustedInstaller", "служба остановилась во время запуска", 0);
                    }
                }

                if (!running)
                {
                    throw new TrustedInstallerException(
                        "запуск службы TrustedInstaller",
                        "служба не перешла в RUNNING за " + ServiceStartTimeoutMs + " мс",
                        0);
                }

                log.Info(
                    Category,
                    "служба TrustedInstaller запущена (PID " + status.dwProcessId + ", за "
                    + watch.ElapsedMilliseconds + " мс)");
            }
            else
            {
                log.Debug(
                    Category,
                    "служба TrustedInstaller уже запущена (PID " + status.dwProcessId + ")");
            }

            if (status.dwProcessId == 0)
            {
                throw new TrustedInstallerException(
                    "процесс TrustedInstaller", "служба не вернула PID процесса", 0);
            }

            return status.dwProcessId;
        }

        private static void EnsureOwnPrivilege(IAppLogger log, string privilegeName, bool required)
        {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token))
            {
                int error = Marshal.GetLastWin32Error();
                if (required)
                {
                    throw new TrustedInstallerException(
                        "собственный токен", "OpenProcessToken не выполнен", error);
                }

                log.Debug(Category, "не удалось открыть свой токен для " + privilegeName + ": код " + error);
                return;
            }

            try
            {
                int error;
                bool ok = EnablePrivilege(token, privilegeName, out error);
                if (!ok)
                {
                    if (required)
                    {
                        throw new TrustedInstallerException(
                            "SeDebugPrivilege", "не удалось включить " + privilegeName, error);
                    }

                    log.Debug(
                        Category,
                        "привилегия " + privilegeName + " недоступна" + (error != 0
                            ? " (код " + error + ": " + new Win32Exception(error).Message + ")" : string.Empty));
                }
            }
            finally
            {
                CloseHandle(token);
            }
        }

        private static int EnableAllPrivileges(IntPtr token, IAppLogger log)
        {
            int enabled = 0;
            var missing = new List<string>();
            foreach (string privilege in AllPrivileges)
            {
                int error;
                if (EnablePrivilege(token, privilege, out error))
                {
                    enabled++;
                }
                else
                {
                    missing.Add(privilege + (error != 0 ? " (" + error + ")" : string.Empty));
                }
            }

            if (missing.Count > 0)
            {
                log.Debug(Category, "недоступные привилегии TI: " + string.Join(", ", missing.ToArray()));
            }

            return enabled;
        }

        private static bool EnablePrivilege(IntPtr token, string privilegeName, out int error)
        {
            error = 0;
            LUID luid;
            if (!LookupPrivilegeValueW(null, privilegeName, out luid))
            {
                error = Marshal.GetLastWin32Error();
                return false;
            }

            var privileges = new TOKEN_PRIVILEGES
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SE_PRIVILEGE_ENABLED,
            };

            SetLastError(ERROR_SUCCESS);
            if (!AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero))
            {
                error = Marshal.GetLastWin32Error();
                return false;
            }

            error = Marshal.GetLastWin32Error();
            return error == ERROR_SUCCESS;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public uint PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_STATUS_PROCESS
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
            public uint dwProcessId;
            public uint dwServiceFlags;
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern void SetLastError(int errorCode);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValueW(string systemName, string privilegeName, out LUID luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(
            IntPtr tokenHandle,
            bool disableAllPrivileges,
            ref TOKEN_PRIVILEGES newState,
            uint bufferLength,
            IntPtr previousState,
            IntPtr returnLength);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(
            IntPtr existingTokenHandle,
            uint desiredAccess,
            IntPtr tokenAttributes,
            int impersonationLevel,
            int tokenType,
            out IntPtr duplicateTokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SetThreadToken(IntPtr thread, IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool RevertToSelf();

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenSCManagerW(string machineName, string databaseName, uint desiredAccess);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint desiredAccess);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool StartServiceW(IntPtr service, uint argCount, IntPtr argVectors);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatusEx(
            IntPtr service,
            int infoLevel,
            out SERVICE_STATUS_PROCESS status,
            uint bufferSize,
            out uint bytesNeeded);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr handle);
    }
}
