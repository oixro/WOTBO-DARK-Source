using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>HDCP: RMHdcpKeyglobZero на всех NVIDIA-адаптерах.</summary>
    public sealed class HdcpTweak : TweakBase
    {
        public override string Id
        {
            get { return "gpu.hdcp"; }
        }

        public override string Category
        {
            get { return "GPU"; }
        }

        public override TweakState Detect(TweakContext context)
        {
            string[] adapters = NvidiaRegistry.AdapterPaths(context);
            foreach (string path in adapters)
            {
                if (!context.Registry.ValueExists(
                    RegistryHive.LocalMachine,
                    path,
                    "RMHdcpKeyglobZero"))
                {
                    return TweakState.NotApplied;
                }
            }

            // Если NVIDIA-адаптеров нет, твик применять некуда.
            return adapters.Length == 0 ? TweakState.NotApplied : TweakState.Applied;
        }

        public override void Apply(TweakContext context)
        {
            string[] adapters = NvidiaRegistry.AdapterPaths(context);
            if (adapters.Length == 0)
            {
                throw new TweakApplyException(
                    "Не найден видеоадаптер NVIDIA (ветки 000N в классе дисплеев).");
            }

            foreach (string path in adapters)
            {
                context.Registry.WriteValue(
                    RegistryHive.LocalMachine,
                    path,
                    "RMHdcpKeyglobZero",
                    1,
                    RegistryValueKind.DWord);
            }
        }

        public override void Rollback(TweakContext context)
        {
            if (context.Store.IsExternalMatch(Id))
            {
                context.Log.Debug("Tweak:gpu.hdcp", "значение уже совпадало с Windows — откат пропущен");
                return;
            }

            string[] adapters = NvidiaRegistry.AdapterPaths(context);
            foreach (string path in adapters)
            {
                context.Registry.DeleteValue(
                    RegistryHive.LocalMachine,
                    path,
                    "RMHdcpKeyglobZero");
            }
        }
    }
}
