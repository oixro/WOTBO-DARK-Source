using System;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Properties;

namespace WOTBO.Services.Privileges
{
    /// <summary>
    /// Единая точка проверки и восстановления <c>su.exe</c> перед любой
    /// привилегированной операцией.
    /// </summary>
    public static class SuperUserProvider
    {
        public static string ExecutablePath
        {
            get { return AppServices.Workspace.SuExecutable; }
        }

        public static bool EnsureAvailable(IAppLogger log)
        {
            IAppLogger logger = log ?? Log.Instance;
            try
            {
                string error;
                if (SuperUserFile.EnsureFile(ExecutablePath, Resources.su, logger, out error))
                {
                    return true;
                }

                logger.Error("Registry", "su.exe недоступен: " + error, null);
                return false;
            }
            catch (Exception exception)
            {
                logger.Error("Registry", "su.exe недоступен: " + exception.Message, exception);
                return false;
            }
        }
    }
}
