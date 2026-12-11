using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WOTBO.App.Logging;

namespace WOTBO.Services.Apps
{
    /// <summary>
    /// Иконки UWP-приложений через оболочку Windows.
    ///
    /// Читать C:\Program Files\WindowsApps напрямую нельзя, поэтому берём
    /// иконку элемента shell:AppsFolder\&lt;AUMID&gt; через
    /// IShellItemImageFactory. Метод работает и для UWP, и для обычных
    /// приложений, и не зависит от прав на папку пакета.
    /// </summary>
    public sealed class AppIconService : IDisposable
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, Bitmap> _cache =
            new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly IAppLogger _log;
        private bool _disposed;

        public AppIconService(IAppLogger log)
        {
            _log = log ?? throw new ArgumentNullException(nameof(log));
        }

        /// <summary>Загружает иконки пакетов. Вызывать на STA-потоке.</summary>
        public Dictionary<string, Bitmap> Load(IEnumerable<AppPackage> packages, int size)
        {
            var result = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

            foreach (AppPackage package in packages)
            {
                if (_disposed)
                {
                    break;
                }

                string key = string.IsNullOrEmpty(package.Aumid)
                    ? package.FullName
                    : package.Aumid;

                Bitmap icon;
                lock (_sync)
                {
                    _cache.TryGetValue(key, out icon);
                }

                if (icon == null)
                {
                    icon = Extract(package.Aumid, size);
                    if (icon == null)
                    {
                        icon = GetGeneric(size);
                    }

                    if (icon != null)
                    {
                        lock (_sync)
                        {
                            if (!_disposed)
                            {
                                _cache[key] = icon;
                            }
                        }
                    }
                }

                if (icon != null)
                {
                    result[package.FullName] = icon;
                }
            }

            return result;
        }

        /// <summary>Запасная иконка для пакета без записи в меню «Пуск».</summary>
        public Bitmap GetGeneric(int size)
        {
            string key = "__generic_" + size;

            lock (_sync)
            {
                Bitmap cached;
                if (_cache.TryGetValue(key, out cached))
                {
                    return cached;
                }
            }

            Bitmap bitmap;
            using (Bitmap source = SystemIcons.Application.ToBitmap())
            {
                bitmap = Scale(source, size);
            }

            lock (_sync)
            {
                if (_disposed)
                {
                    bitmap.Dispose();
                    return null;
                }

                _cache[key] = bitmap;
            }

            return bitmap;
        }

        private Bitmap Extract(string aumid, int size)
        {
            if (string.IsNullOrEmpty(aumid))
            {
                return null;
            }

            IShellItemImageFactory factory = null;
            IntPtr hbitmap = IntPtr.Zero;

            try
            {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                SHCreateItemFromParsingName(
                    @"shell:AppsFolder\" + aumid,
                    IntPtr.Zero,
                    ref iid,
                    out factory);

                var requested = new SIZE { cx = size, cy = size };
                int hr = factory.GetImage(
                    requested,
                    SIIGBF.ICONONLY | SIIGBF.BIGGERSIZEOK,
                    out hbitmap);

                if (hr != 0 || hbitmap == IntPtr.Zero)
                {
                    return null;
                }

                using (Bitmap source = Image.FromHbitmap(hbitmap))
                {
                    return Scale(source, size);
                }
            }
            catch (Exception exception)
            {
                _log.Debug("AppIcon", aumid + ": " + exception.Message);
                return null;
            }
            finally
            {
                if (hbitmap != IntPtr.Zero)
                {
                    DeleteObject(hbitmap);
                }

                if (factory != null)
                {
                    Marshal.ReleaseComObject(factory);
                }
            }
        }

        private static Bitmap Scale(Bitmap source, int size)
        {
            if (source.Width == size && source.Height == size)
            {
                return new Bitmap(source);
            }

            var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(source, 0, 0, size, size);
            }

            return result;
        }

        public void Dispose()
        {
            List<Bitmap> images;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                images = new List<Bitmap>(_cache.Values);
                _cache.Clear();
            }

            foreach (Bitmap image in images)
            {
                image.Dispose();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
        }

        [Flags]
        private enum SIIGBF : uint
        {
            RESIZETOFIT = 0x00,
            BIGGERSIZEOK = 0x01,
            MEMORYONLY = 0x02,
            ICONONLY = 0x04,
            THUMBNAILONLY = 0x08,
            INCACHEONLY = 0x10,
            CROPTOSQUARE = 0x20,
            WIDETHUMBNAILS = 0x40,
            ICONBACKGROUND = 0x80,
            SCALEUP = 0x100,
        }

        [ComImport]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
    }
}
