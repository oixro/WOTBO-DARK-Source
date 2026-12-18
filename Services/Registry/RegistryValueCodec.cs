using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Преобразует значения .NET в байты и Win32-типы реестра для прямых
    /// вызовов <c>RegSetValueExW</c>. Чистый класс без Win32-зависимостей.
    /// </summary>
    public static class RegistryValueCodec
    {
        public const uint RegNone = 0;
        public const uint RegSz = 1;
        public const uint RegExpandSz = 2;
        public const uint RegBinary = 3;
        public const uint RegDword = 4;
        public const uint RegDwordBigEndian = 5;
        public const uint RegLink = 6;
        public const uint RegMultiSz = 7;
        public const uint RegQword = 11;

        public static uint TypeFromKind(RegistryValueKind kind)
        {
            switch (kind)
            {
                case RegistryValueKind.String: return RegSz;
                case RegistryValueKind.ExpandString: return RegExpandSz;
                case RegistryValueKind.Binary: return RegBinary;
                case RegistryValueKind.DWord: return RegDword;
                case RegistryValueKind.MultiString: return RegMultiSz;
                case RegistryValueKind.QWord: return RegQword;
                default: return RegNone;
            }
        }

        public static byte[] Encode(RegistryValueKind kind, object value)
        {
            switch (kind)
            {
                case RegistryValueKind.String:
                case RegistryValueKind.ExpandString:
                    return EncodeString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);

                case RegistryValueKind.MultiString:
                    return EncodeMultiString(value as string[] ?? new string[0]);

                case RegistryValueKind.DWord:
                    uint dword = unchecked((uint)Convert.ToInt32(value ?? 0, CultureInfo.InvariantCulture));
                    return new byte[]
                    {
                        (byte)(dword & 0xff),
                        (byte)((dword >> 8) & 0xff),
                        (byte)((dword >> 16) & 0xff),
                        (byte)((dword >> 24) & 0xff),
                    };

                case RegistryValueKind.QWord:
                    long qword = Convert.ToInt64(value ?? 0L, CultureInfo.InvariantCulture);
                    byte[] qbytes = new byte[8];
                    for (int i = 0; i < 8; i++)
                    {
                        qbytes[i] = (byte)((qword >> (8 * i)) & 0xff);
                    }

                    return qbytes;

                case RegistryValueKind.Binary:
                case RegistryValueKind.Unknown:
                    byte[] binary = value as byte[];
                    if (binary == null)
                    {
                        return new byte[0];
                    }

                    byte[] copy = new byte[binary.Length];
                    Buffer.BlockCopy(binary, 0, copy, 0, binary.Length);
                    return copy;

                default:
                    return new byte[0];
            }
        }

        public static byte[] EncodeString(string value)
        {
            byte[] text = Encoding.Unicode.GetBytes(value ?? string.Empty);
            byte[] result = new byte[text.Length + 2];
            Buffer.BlockCopy(text, 0, result, 0, text.Length);
            return result;
        }

        public static byte[] EncodeMultiString(string[] values)
        {
            var bytes = new List<byte>();
            if (values != null)
            {
                foreach (string value in values)
                {
                    byte[] text = Encoding.Unicode.GetBytes(value ?? string.Empty);
                    for (int i = 0; i < text.Length; i++)
                    {
                        bytes.Add(text[i]);
                    }

                    bytes.Add(0);
                    bytes.Add(0);
                }
            }

            bytes.Add(0);
            bytes.Add(0);
            return bytes.ToArray();
        }
    }
}
