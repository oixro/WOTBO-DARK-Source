using System;
using System.Diagnostics;
using System.IO;
using WOTBO.App.Logging;

namespace WOTBO.Services.Privileges
{
    /// <summary>
    /// Проверка и восстановление <c>su.exe</c> без зависимостей от WinForms,
    /// <c>AppServices</c> и встроенных ресурсов.
    /// </summary>
    public static class SuperUserFile
    {
        public const string FileName = "su.exe";

        private const string Category = "Temp";

        /// <summary>PE-заголовок (MZ) и минимальный ненулевой размер.</summary>
        public static bool IsValidExecutable(byte[] bytes)
        {
            return bytes != null
                && bytes.Length >= 4
                && bytes[0] == 0x4D
                && bytes[1] == 0x5A;
        }

        /// <summary>
        /// Проверяет файл <paramref name="path"/>; если он отсутствует,
        /// повреждён или не совпадает со встроенным, перезаписывает через
        /// временный файл и проверяет результат.
        /// </summary>
        public static bool EnsureFile(string path, byte[] embedded, IAppLogger log, out string error)
        {
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "путь к su.exe пуст";
                return false;
            }

            if (!IsValidExecutable(embedded))
            {
                error = "встроенный su.exe повреждён";
                if (log != null)
                {
                    log.Error(Category, "не удалось восстановить su.exe: " + error, null);
                }

                return false;
            }

            byte[] current = null;
            try
            {
                if (File.Exists(path))
                {
                    current = File.ReadAllBytes(path);
                }
            }
            catch
            {
                current = null;
            }

            if (current != null && BytesEqual(current, embedded))
            {
                return true;
            }

            string temp = null;
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                temp = path + ".tmp." + Process.GetCurrentProcess().Id + "." + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(temp, embedded);

                byte[] written = File.ReadAllBytes(temp);
                if (!IsValidExecutable(written) || !BytesEqual(written, embedded))
                {
                    error = "временный su.exe записался некорректно";
                    if (log != null)
                    {
                        log.Error(Category, "не удалось восстановить su.exe: " + error, null);
                    }

                    return false;
                }

                File.Copy(temp, path, true);

                byte[] target = File.ReadAllBytes(path);
                if (!IsValidExecutable(target) || !BytesEqual(target, embedded))
                {
                    error = "su.exe после записи не совпадает со встроенным";
                    if (log != null)
                    {
                        log.Error(Category, "не удалось восстановить su.exe: " + error, null);
                    }

                    return false;
                }

                if (log != null)
                {
                    log.Info(Category, "su.exe отсутствует/повреждён — перераспакован (" + embedded.Length + " байт)");
                }

                return true;
            }
            catch (Exception exception)
            {
                error = "не удалось восстановить su.exe (" + exception.Message
                    + "); возможно, файл заблокирован антивирусом или не хватает прав";
                if (log != null)
                {
                    log.Error(Category, "не удалось восстановить su.exe: " + error, exception);
                }

                return false;
            }
            finally
            {
                if (!string.IsNullOrEmpty(temp))
                {
                    try
                    {
                        if (File.Exists(temp))
                        {
                            File.Delete(temp);
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
