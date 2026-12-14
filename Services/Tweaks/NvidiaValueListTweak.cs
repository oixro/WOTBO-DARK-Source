using System.Collections.Generic;
using Microsoft.Win32;

namespace WOTBO.Services.Tweaks
{
    /// <summary>
    /// Список значений NVIDIA: шаблон пути <c>{adapter}</c> разворачивается
    /// во все найденные NVIDIA-адаптеры (0000, 0001, ...).
    /// </summary>
    public abstract class NvidiaValueListTweak : ValueListTweak
    {
        protected override TweakValue[] ValuesFor(TweakContext context)
        {
            TweakValue[] templates = Values;
            if (templates == null || templates.Length == 0)
            {
                return new TweakValue[0];
            }

            string[] adapters = NvidiaRegistry.AdapterPaths(context);
            if (adapters.Length == 0)
            {
                return new TweakValue[0];
            }

            var expanded = new List<TweakValue>(templates.Length * adapters.Length);
            foreach (string adapter in adapters)
            {
                foreach (TweakValue template in templates)
                {
                    string path = template.Path.IndexOf("{adapter}", System.StringComparison.Ordinal) >= 0
                        ? template.Path.Replace("{adapter}", adapter.Substring(adapter.LastIndexOf('\\') + 1))
                        : template.Path;
                    expanded.Add(new TweakValue(template.Hive, path, template.Name, template.Value));
                }
            }

            return expanded.ToArray();
        }
    }
}
