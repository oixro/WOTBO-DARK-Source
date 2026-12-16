using System;
using System.Globalization;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Безопасное преобразование значения реестра в int. В реестре DWORD
    /// может оказаться строкой или двоичным мусором; такие значения не должны
    /// ронять Detect и разбор настроек.
    /// </summary>
    public static class RegistryValueConvert
    {
        public static bool TryToInt32(object value, out int result)
        {
            result = 0;

            if (value == null)
            {
                return false;
            }

            if (value is int)
            {
                result = (int)value;
                return true;
            }

            if (value is uint)
            {
                uint unsigned = (uint)value;
                if (unsigned > int.MaxValue)
                {
                    return false;
                }

                result = (int)unsigned;
                return true;
            }

            if (value is short)
            {
                result = (short)value;
                return true;
            }

            if (value is ushort)
            {
                result = (ushort)value;
                return true;
            }

            if (value is byte)
            {
                result = (byte)value;
                return true;
            }

            if (value is long)
            {
                long signed = (long)value;
                if (signed < int.MinValue || signed > int.MaxValue)
                {
                    return false;
                }

                result = (int)signed;
                return true;
            }

            string text = value as string;
            if (text != null)
            {
                return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
            }

            return false;
        }
    }
}
