using System;
using System.Threading;

namespace WOTBO.App
{
    /// <summary>
    /// Один экземпляр приложения. Глобальный именованный мьютекс: два
    /// процесса от разных сессий (UAC/обычный пользователь) тоже видят друг
    /// друга. AbandonedMutexException означает, что прошлый процесс упал —
    /// мьютекс при этом считается захваченным.
    /// </summary>
    public static class InstanceGuard
    {
        private static readonly Mutex Mutex =
            new Mutex(false, @"Global\WOTBO_SingleInstance_" + AppDomain.CurrentDomain.FriendlyName.ToLowerInvariant());

        private static bool _taken;

        public static bool TryAcquire()
        {
            try
            {
                _taken = Mutex.WaitOne(0, false);
            }
            catch (AbandonedMutexException)
            {
                _taken = true;
            }
            catch (UnauthorizedAccessException)
            {
                // Мьютекс создан другим пользователем/сессией — экземпляр уже есть.
                _taken = false;
            }

            return _taken;
        }

        public static void Release()
        {
            if (!_taken)
            {
                return;
            }

            try
            {
                Mutex.ReleaseMutex();
            }
            catch
            {
                // Повторное освобождение не должно ронять приложение.
            }
            finally
            {
                _taken = false;
            }
        }
    }
}
