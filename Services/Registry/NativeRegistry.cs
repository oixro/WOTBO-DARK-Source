using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WOTBO.Services.Registry
{
    /// <summary>
    /// Прямые Win32-вызовы реестра (advapi32) для операций, которые могут
    /// выполняться под токеном TrustedInstaller. Аналог прежних временных
    /// .reg + reg.exe import.
    /// </summary>
    public static class NativeRegistry
    {
        public const int ErrorFileNotFound = 2;
        public const int ErrorPathNotFound = 3;
        public const int ErrorAccessDenied = 5;

        private const uint KEY_QUERY_VALUE = 0x0001;
        private const uint KEY_SET_VALUE = 0x0002;
        private const uint KEY_CREATE_SUB_KEY = 0x0004;
        private const uint KEY_WOW64_64KEY = 0x0100;

        private static readonly IntPtr HKEY_CLASSES_ROOT = new IntPtr(unchecked((int)0x80000000));
        private static readonly IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));
        private static readonly IntPtr HKEY_LOCAL_MACHINE = new IntPtr(unchecked((int)0x80000002));
        private static readonly IntPtr HKEY_USERS = new IntPtr(unchecked((int)0x80000003));
        private static readonly IntPtr HKEY_CURRENT_CONFIG = new IntPtr(unchecked((int)0x80000005));

        public static bool TryParseFullPath(string keyPath, out RegistryHive hive, out string subKey)
        {
            hive = RegistryHive.LocalMachine;
            subKey = string.Empty;

            string normalized = RegFileParser.NormalizeRoot(keyPath);
            int slash = normalized.IndexOf('\\');
            if (slash <= 0)
            {
                return false;
            }

            string root = normalized.Substring(0, slash);
            string rest = normalized.Substring(slash + 1).Trim('\\');
            if (rest.Length == 0)
            {
                return false;
            }

            switch (root.ToUpperInvariant())
            {
                case "HKEY_LOCAL_MACHINE":
                    hive = RegistryHive.LocalMachine;
                    break;
                case "HKEY_CURRENT_USER":
                    hive = RegistryHive.CurrentUser;
                    break;
                case "HKEY_CLASSES_ROOT":
                    hive = RegistryHive.ClassesRoot;
                    break;
                case "HKEY_USERS":
                    hive = RegistryHive.Users;
                    break;
                case "HKEY_CURRENT_CONFIG":
                    hive = RegistryHive.CurrentConfig;
                    break;
                default:
                    return false;
            }

            subKey = rest;
            return true;
        }

        public static void CreateKey(RegistryHive hive, string subKey)
        {
            string path = NormalizeSubKey(subKey);
            if (path.Length == 0)
            {
                return;
            }

            IntPtr key;
            uint disposition;
            int error = RegCreateKeyExW(
                HiveRoot(hive),
                path,
                0,
                null,
                0,
                KEY_CREATE_SUB_KEY | KEY_SET_VALUE | KEY_QUERY_VALUE | KEY_WOW64_64KEY,
                IntPtr.Zero,
                out key,
                out disposition);
            if (error != 0)
            {
                throw new Win32Exception(error);
            }

            RegCloseKey(key);
        }

        public static void SetValue(
            RegistryHive hive,
            string subKey,
            string name,
            object value,
            RegistryValueKind kind)
        {
            SetRawValue(
                hive,
                subKey,
                name,
                RegistryValueCodec.TypeFromKind(kind),
                RegistryValueCodec.Encode(kind, value));
        }

        public static void SetRawValue(
            RegistryHive hive,
            string subKey,
            string name,
            uint type,
            byte[] data)
        {
            string path = NormalizeSubKey(subKey);
            IntPtr key;
            uint disposition;
            int error = RegCreateKeyExW(
                HiveRoot(hive),
                path,
                0,
                null,
                0,
                KEY_CREATE_SUB_KEY | KEY_SET_VALUE | KEY_QUERY_VALUE | KEY_WOW64_64KEY,
                IntPtr.Zero,
                out key,
                out disposition);
            if (error != 0)
            {
                throw new Win32Exception(error);
            }

            try
            {
                byte[] payload = data ?? new byte[0];
                error = RegSetValueExW(
                    key,
                    name ?? string.Empty,
                    0,
                    type,
                    payload.Length == 0 ? null : payload,
                    (uint)payload.Length);
                if (error != 0)
                {
                    throw new Win32Exception(error);
                }
            }
            finally
            {
                RegCloseKey(key);
            }
        }

        public static void DeleteValue(RegistryHive hive, string subKey, string name)
        {
            string path = NormalizeSubKey(subKey);
            IntPtr key;
            int error = RegOpenKeyExW(
                HiveRoot(hive),
                path,
                0,
                KEY_SET_VALUE | KEY_QUERY_VALUE | KEY_WOW64_64KEY,
                out key);
            if (error == ErrorFileNotFound || error == ErrorPathNotFound)
            {
                return;
            }

            if (error != 0)
            {
                throw new Win32Exception(error);
            }

            try
            {
                error = RegDeleteValueW(key, name ?? string.Empty);
                if (error != 0 && error != ErrorFileNotFound)
                {
                    throw new Win32Exception(error);
                }
            }
            finally
            {
                RegCloseKey(key);
            }
        }

        public static void DeleteKeyTree(RegistryHive hive, string subKey)
        {
            string path = NormalizeSubKey(subKey);
            if (path.Length == 0)
            {
                throw new ArgumentException("Нельзя удалить корень реестра.", nameof(subKey));
            }

            int error = RegDeleteTreeW(HiveRoot(hive), path);
            if (error != 0 && error != ErrorFileNotFound && error != ErrorPathNotFound)
            {
                throw new Win32Exception(error);
            }
        }

        public static IntPtr HiveRoot(RegistryHive hive)
        {
            switch (hive)
            {
                case RegistryHive.ClassesRoot: return HKEY_CLASSES_ROOT;
                case RegistryHive.CurrentUser: return HKEY_CURRENT_USER;
                case RegistryHive.Users: return HKEY_USERS;
                case RegistryHive.CurrentConfig: return HKEY_CURRENT_CONFIG;
                default: return HKEY_LOCAL_MACHINE;
            }
        }

        private static string NormalizeSubKey(string subKey)
        {
            return (subKey ?? string.Empty).Trim('\\');
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegCreateKeyExW(
            IntPtr hKey,
            string lpSubKey,
            uint reserved,
            string lpClass,
            uint dwOptions,
            uint samDesired,
            IntPtr lpSecurityAttributes,
            out IntPtr phkResult,
            out uint lpdwDisposition);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegOpenKeyExW(
            IntPtr hKey,
            string lpSubKey,
            uint ulOptions,
            uint samDesired,
            out IntPtr phkResult);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegSetValueExW(
            IntPtr hKey,
            string lpValueName,
            uint reserved,
            uint type,
            byte[] lpData,
            uint cbData);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegDeleteValueW(IntPtr hKey, string lpValueName);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegDeleteTreeW(IntPtr hKey, string lpSubKey);

        [DllImport("advapi32.dll")]
        private static extern int RegCloseKey(IntPtr hKey);
    }
}
