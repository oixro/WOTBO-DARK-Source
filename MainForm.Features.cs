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
        #region activation
        void label_activate_Click(object sender, EventArgs e)
        {
            DialogResult answer = WotboMessageBox.Show(
                "Будет выполнен внешний скрипт с сайта get.activated.win " +
                "с правами администратора.\n\n" +
                "WOTBO не проверяет его содержимое и хеш. Продолжить?",
                "Активация Windows",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
            {
                return;
            }

            try
            {
                AppServices.Processes.StartPowerShell("irm https://get.activated.win | iex");
            }
            catch (Exception exception)
            {
                Log.Error("Activation", "не удалось запустить активацию", exception);
                WotboMessageBox.Show(
                    "Не удалось запустить скрипт активации.\n\n" + exception.Message,
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        #endregion
        #region msi mode
        void label_msimode_Click(object sender, EventArgs e)
        {
            string exe = $"{tempfolder}\\MSI_util_v3.exe";
            if (!File.Exists(exe) && Internet.OK())
            {
                try
                {
                    // Скачивание в фоне с прогрессом и отменой.
                    using (var download = new DownloadForm(
                        "Режим MSI — MSI_util_v3.exe",
                        "https://raw.githubusercontent.com/oixro/WOTBO/main/resources/MSI_util_v3.exe",
                        exe))
                    {
                        download.Run();
                        if (download.Canceled) return;
                        if (download.Error != null)
                        {
                            throw download.Error;
                        }
                    }
                }
                catch (Exception exception)
                {
                    Log.Error("MSI", "не удалось скачать MSI_util_v3.exe", exception);
                    WotboMessageBox.Show(
                        "Не удалось скачать MSI_util_v3.exe.\n\n" + exception.Message,
                        "WOTBO",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            if (File.Exists(exe))
            {
                MsiModeForm msimode = new MsiModeForm();
                Process.Start(exe);
                msimode.ShowDialog();
            }
            else
            {
                Log.Warn("MSI", "MSI_util_v3.exe не найден");
            }
        }
        #endregion
        #region site
        void label_site_Click(object sender, EventArgs e)
        {
            OpenUrl("https://wotbo.pro/");
        }
        #endregion
        #region inspector
        void label_inspector_Click(object sender, EventArgs e)
        {
            //inspector
            string exe = path_NVidiaProfileInspectorDmW + "\\nvidiaProfileInspector.exe";
            try
            {
                if (!File.Exists(exe))
                {
                    File.WriteAllBytes(tempfolder + @"\Base_Profile.nip", Resources.Base_Profile);

                    string nviZip = $"{tempfolder}\\NVidiaProfileInspectorDmW.zip";

                    if (!File.Exists(nviZip))
                    {
                        using (var download = new DownloadForm(
                            "NVIDIA Profile Inspector",
                            "https://raw.githubusercontent.com/oixro/WOTBO/main/resources/NVidiaProfileInspectorDmW.zip",
                            nviZip))
                        {
                            download.Run();
                            if (download.Canceled) return;
                            if (download.Error != null)
                            {
                                throw download.Error;
                            }
                        }
                    }

                    using (var busy = new BusyForm("NVIDIA Profile Inspector", "Распаковываем…"))
                    {
                        busy.Run(delegate { ZipFile.ExtractToDirectory(nviZip, tempfolder); });
                        if (busy.Error != null)
                        {
                            throw busy.Error;
                        }
                    }
                }

                if (!File.Exists(exe))
                {
                    throw new FileNotFoundException("nvidiaProfileInspector.exe не найден после распаковки", exe);
                }

                AppServices.Processes.StartCaptured($"{exe} \"{tempfolder}\\Base_Profile.nip\"");
            }
            catch (Exception exception)
            {
                Log.Error("Inspector", "не удалось запустить NVIDIA Profile Inspector", exception);
                WotboMessageBox.Show(
                    "Не удалось запустить NVIDIA Profile Inspector.\n\n" + exception.Message,
                    "WOTBO",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        #endregion
        #region clean
        #endregion
    }
}
