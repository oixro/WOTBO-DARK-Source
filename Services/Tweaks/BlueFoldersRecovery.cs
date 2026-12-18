using System;
using System.IO;

namespace WOTBO.Services.Tweaks
{
    public enum BlueFoldersTarget
    {
        None,
        Mun,
        SystemDll,
    }

    /// <summary>
    /// Выбор и проверка цели для «Синих папок» без привязки к файловой
    /// системе: пути и проверка существования передаются снаружи.
    /// </summary>
    public static class BlueFoldersRecovery
    {
        public const string BackupSuffix = "_bak";

        public static string BackupPath(string target)
        {
            return (target ?? string.Empty) + BackupSuffix;
        }

        public static bool UsesMun(bool isWindows10, int buildNumber)
        {
            return !isWindows10 || buildNumber >= 18362;
        }

        /// <summary>
        /// Порядок выбора цели:
        /// 1) есть mun или mun_bak -> Mun;
        /// 2) иначе есть dll_bak -> SystemDll (legacy-починка старой версии);
        /// 3) иначе modern (Win11 или Win10 build>=18362) -> Mun;
        /// 4) иначе SystemDll.
        /// </summary>
        public static BlueFoldersTarget ResolveTarget(
            string munPath,
            string dllPath,
            bool isWindows10,
            int buildNumber,
            Func<string, bool> exists)
        {
            Func<string, bool> check = exists ?? (path => false);

            if (check(munPath) || check(BackupPath(munPath)))
            {
                return BlueFoldersTarget.Mun;
            }

            if (check(BackupPath(dllPath)))
            {
                return BlueFoldersTarget.SystemDll;
            }

            return UsesMun(isWindows10, buildNumber)
                ? BlueFoldersTarget.Mun
                : BlueFoldersTarget.SystemDll;
        }

        public static bool HasRecoverableBackup(string target, Func<string, bool> exists)
        {
            return !string.IsNullOrEmpty(target)
                && exists != null
                && exists(BackupPath(target));
        }

        /// <summary>
        /// Одна привилегированная команда для замены: переименование оригинала
        /// в _bak и перенос staged-файла на цель выполняются в одном процессе
        /// cmd.exe, без окна между двумя запусками su.exe.
        /// </summary>
        public static string BuildSwapCommand(string target, string backup, string staged, bool backupExists = false)
        {
            string move = "if exist \"" + staged + "\" move /y \"" + staged + "\" \"" + target + "\"";
            if (backupExists)
            {
                return "cmd.exe /c " + move;
            }

            // Весь составной сценарий в кавычках, чтобы & не перехватил
            // внешний cmd.exe до передачи аргументов su.exe.
            return "cmd.exe /c \"if exist \"" + target + "\" ren \"" + target + "\" \""
                + Path.GetFileName(backup) + "\" & if exist \"" + backup + "\" " + move + "\"";
        }

        /// <summary>
        /// Одна привилегированная команда восстановления: удаление подменённого
        /// файла и возврат _bak на место без второго запуска su.exe.
        /// </summary>
        public static string BuildRestoreCommand(string target, string backup)
        {
            return "cmd.exe /c \"if exist \"" + target + "\" del /f /q \"" + target + "\""
                + " & if not exist \"" + target + "\" if exist \"" + backup + "\" ren \"" + backup + "\" \""
                + Path.GetFileName(target) + "\"\"";
        }
    }
}
