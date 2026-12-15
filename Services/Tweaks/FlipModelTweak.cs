using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;
using WOTBO.Services.Registry;
using WOTBO.Services.Windows;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// «Оптимизации для оконных игр» Windows 11 22H2+.
    ///
    /// Система переводит DX10/DX11 игры в окне и без рамки с blt-модели
    /// на flip-модель. Это снижает задержку вывода кадра и включает
    /// Auto HDR/VRR. DX12 уже работает через flip, эксклюзивный полный
    /// экран настройка не затрагивает.
    ///
    /// Значение живёт в HKCU\Software\Microsoft\DirectX\UserGpuPreferences
    /// строкой из токенов вида `Name=Value;`. Меняем только
    /// `SwapEffectUpgradeEnable`, остальные токены сохраняем.
    /// </summary>
    public sealed class FlipModelTweak : TweakBase
    {
        private const string LogName = "Tweak:gpu.flipmodel";
        private const string FlipToken = "SwapEffectUpgradeEnable";
        private const string AutoHdrToken = "AutoHDREnable";
        private const int MinimumBuild = 22621;

        public override string Id
        {
            get { return "gpu.flipmodel"; }
        }

        public override string Category
        {
            get { return "GPU"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            if (!IsSupported(context.WindowsVersion.Detect()))
            {
                return TweakState.Unavailable;
            }

            string settings = CurrentSettings(context);
            if (IsEnabled(settings, AutoHdrToken) || IsEnabled(settings, FlipToken))
            {
                return TweakState.Applied;
            }

            return TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            if (!IsSupported(context.WindowsVersion.Detect()))
            {
                throw new TweakApplyException(
                    "Оптимизации для оконных игр появились в Windows 11 22H2 (build 22621).\n" +
                    "На этой системе твик не применяется.");
            }

            string updated = SetToken(CurrentSettings(context), FlipToken, "1");
            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.DirectXUserGpuPreferences,
                RegistryPaths.DirectXUserGlobalSettings,
                updated,
                RegistryValueKind.String);

            context.Log.Info(LogName, "flip-model для оконных игр включён");
        }

        public override void Rollback(TweakContext context)
        {
            if (context.Store.HasBackup(Id))
            {
                // Прежнюю строку вернёт бэкап TweakScope.
                return;
            }

            // Старая установка без бэкапа: выключаем только наш токен,
            // остальные настройки DirectX не трогаем.
            string updated = SetToken(CurrentSettings(context), FlipToken, "0");
            context.Registry.WriteValue(
                RegistryHive.CurrentUser,
                RegistryPaths.DirectXUserGpuPreferences,
                RegistryPaths.DirectXUserGlobalSettings,
                updated,
                RegistryValueKind.String);
        }

        private static string CurrentSettings(TweakContext context)
        {
            object value = context.Registry.GetValue(
                RegistryHive.CurrentUser,
                RegistryPaths.DirectXUserGpuPreferences,
                RegistryPaths.DirectXUserGlobalSettings);

            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private static bool IsSupported(WindowsVersionInfo version)
        {
            int build;
            return version != null
                && version.IsWindows11
                && int.TryParse(
                    version.Build,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out build)
                && build >= MinimumBuild;
        }

        private static bool IsEnabled(string settings, string name)
        {
            return string.Equals(GetToken(settings, name), "1", StringComparison.Ordinal);
        }

        private static string GetToken(string settings, string name)
        {
            foreach (string token in Split(settings))
            {
                int separator = token.IndexOf('=');
                string key = separator >= 0
                    ? token.Substring(0, separator).Trim()
                    : token.Trim();

                if (!string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return separator >= 0 ? token.Substring(separator + 1).Trim() : string.Empty;
            }

            return null;
        }

        private static string SetToken(string settings, string name, string value)
        {
            var tokens = new List<string>();
            bool replaced = false;

            foreach (string token in Split(settings))
            {
                int separator = token.IndexOf('=');
                string key = separator >= 0
                    ? token.Substring(0, separator).Trim()
                    : token.Trim();

                if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                {
                    // Повторяющиеся токены схлопываем в один.
                    if (!replaced)
                    {
                        tokens.Add(name + "=" + value);
                        replaced = true;
                    }

                    continue;
                }

                tokens.Add(token);
            }

            if (!replaced)
            {
                tokens.Add(name + "=" + value);
            }

            return string.Join(";", tokens.ToArray()) + ";";
        }

        private static IEnumerable<string> Split(string settings)
        {
            foreach (string token in (settings ?? string.Empty).Split(';'))
            {
                string trimmed = token.Trim();
                if (trimmed.Length > 0)
                {
                    yield return trimmed;
                }
            }
        }
    }
}
