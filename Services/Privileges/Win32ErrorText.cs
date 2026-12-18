using System;
using System.ComponentModel;

namespace WOTBO.Services.Privileges
{
    /// <summary>
    /// Единый формат Win32-ошибок в логах: всегда с числовым кодом и текстом,
    /// чтобы в журнале было видно, какая именно ошибка доступа/файла/службы
    /// произошла.
    /// </summary>
    public static class Win32ErrorText
    {
        public static string Format(string action, string target, int code, string message)
        {
            string text = (action ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(target))
            {
                text += (text.Length == 0 ? string.Empty : " ") + target;
            }

            if (code != 0)
            {
                text += " (код " + code + (string.IsNullOrEmpty(message) ? string.Empty : ": " + message) + ")";
            }
            else if (!string.IsNullOrEmpty(message))
            {
                text += ": " + message;
            }

            return text;
        }

        public static string Describe(Exception exception)
        {
            if (exception == null)
            {
                return string.Empty;
            }

            var win32 = exception as Win32Exception;
            if (win32 != null)
            {
                return "код " + win32.NativeErrorCode + ": " + win32.Message;
            }

            return exception.Message;
        }
    }
}
