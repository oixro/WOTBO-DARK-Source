using System.Globalization;

namespace WOTBO.App
{
    /// <summary>Форматирует размер в байтах в человекочитаемый вид: Б, КБ, МБ или ГБ.</summary>
    public static class SizeText
    {
        public static string Format(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L)
            {
                return (bytes / (1024d * 1024d * 1024d)).ToString("0.0", CultureInfo.CurrentCulture) + " ГБ";
            }

            if (bytes >= 1024L * 1024L)
            {
                return (bytes / (1024d * 1024d)).ToString("0", CultureInfo.CurrentCulture) + " МБ";
            }

            if (bytes >= 1024L)
            {
                return (bytes / 1024d).ToString("0", CultureInfo.CurrentCulture) + " КБ";
            }

            return bytes.ToString(CultureInfo.CurrentCulture) + " Б";
        }
    }
}
