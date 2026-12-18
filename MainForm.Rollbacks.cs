using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using WOTBO;
using WOTBO.App;
using WOTBO.App.Logging;
using WOTBO.Properties;
using WOTBO.Services.Hardware;
using WOTBO.Services.Network;
using WOTBO.Services.Registry;
using WOTBO.Services.Tweaks;
using WOTBO.Services.Windows;
using WOTBO.UI;
namespace WOTBO
{
    public partial class MainForm
    {
        #region откаты






        void back_gpu_4_Click(object sender, EventArgs e)
        {
            BeginMutation();
            try
            {
                using (TweakScope scope = TweakScope.Rollback("gpu.ansel"))
                {
                    try
                    {
                        AnselTweak ansel = (AnselTweak)AppServices.TweakCatalog.Get("gpu.ansel");
                        if (ansel.Detect(AppServices.TweakContext) == TweakState.Unavailable)
                        {
                            WotboMessageBox.Show("Файл NvCameraEnable.exe не найден");
                        }
                        ansel.Rollback(AppServices.TweakContext);
                        checkBox_ansel.Checked = false;
                        checkBox_ansel.Enabled = true;
                        back_gpu_4.Visible = false;
                    }
                    catch
                    {
                        scope.AbortRollback();
                        throw;
                    }
                }
            }
            catch (Exception exception)
            {
                Log.Error("Tweak:gpu.ansel", "откат не удался", exception);
                WotboMessageBox.Show(
                    "Не удалось выполнить откат NVIDIA Ansel.\n\n" + exception.Message,
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            finally
            {
                EndMutation();
            }
        }//ansel
        #endregion
    }
}
