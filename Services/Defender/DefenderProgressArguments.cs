using System;

namespace WOTBO.Services.Defender
{
    internal static class DefenderProgressArguments
    {
        public const string SafeProgressSwitch = "--defender-safe-progress";

        public static bool TryGetPhase(string[] args, out string phase)
        {
            phase = null;
            if (args == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], SafeProgressSwitch, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (i + 1 < args.Length)
                {
                    phase = NormalizePhase(args[i + 1]);
                }

                return true;
            }

            return false;
        }

        public static string NormalizePhase(string phase)
        {
            if (string.Equals(phase, DefenderEngine.PhaseRestore, StringComparison.OrdinalIgnoreCase))
            {
                return DefenderEngine.PhaseRestore;
            }

            if (string.Equals(phase, DefenderEngine.PhaseApply, StringComparison.OrdinalIgnoreCase))
            {
                return DefenderEngine.PhaseApply;
            }

            return null;
        }
    }
}
