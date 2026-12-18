using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using WOTBO.Services.Registry;

namespace WOTBO.Services.Tweaks
{
    /// <summary>Одно значение реестра для простого твика-списка.</summary>
    public sealed class TweakValue
    {
        public TweakValue(RegistryHive hive, string path, string name, object value)
        {
            Hive = hive;
            Path = path;
            Name = name;
            Value = value;
            Kind = value is int
                ? RegistryValueKind.DWord
                : value is byte[]
                    ? RegistryValueKind.Binary
                    : RegistryValueKind.String;
        }

        public RegistryHive Hive { get; private set; }

        public string Path { get; private set; }

        public string Name { get; private set; }

        public object Value { get; private set; }

        public RegistryValueKind Kind { get; private set; }

        /// <summary>
        /// Значение, которое Windows считает дефолтным, если параметра в реестре
        /// нет. Нужно для настроек, включённых «из коробки»: отсутствие ключа
        /// тогда означает «уже применено», а не «не применено».
        /// </summary>
        public object MissingValue { get; private set; }

        public bool HasMissingValue { get; private set; }

        /// <summary>Считать отсутствие значения эквивалентом указанного значения.</summary>
        public TweakValue WithMissing(object value)
        {
            MissingValue = value;
            HasMissingValue = true;
            return this;
        }

        public bool Matches(TweakContext context)
        {
            object current = context.Registry.GetValue(Hive, Path, Name);
            if (current == null)
            {
                if (!HasMissingValue)
                {
                    return false;
                }

                current = MissingValue;
            }

            switch (Kind)
            {
                case RegistryValueKind.DWord:
                    int actual = 0;
                    int expected = 0;
                    return RegistryValueConvert.TryToInt32(current, out actual)
                        && RegistryValueConvert.TryToInt32(Value, out expected)
                        && actual == expected;

                case RegistryValueKind.Binary:
                    var left = current as byte[];
                    var right = Value as byte[];
                    if (left == null || right == null || left.Length != right.Length)
                    {
                        return false;
                    }

                    for (int i = 0; i < left.Length; i++)
                    {
                        if (left[i] != right[i])
                        {
                            return false;
                        }
                    }

                    return true;

                default:
                    return string.Equals(
                        Convert.ToString(current),
                        Convert.ToString(Value),
                        StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// Твик, который целиком описывается набором значений реестра:
    /// «применён», когда совпадают все значения, откат делает бэкап.
    /// </summary>
    public abstract class ValueListTweak : TweakBase
    {
        protected abstract TweakValue[] Values { get; }

        /// <summary>Значения с учётом системы (например, все NVIDIA-адаптеры).</summary>
        protected virtual TweakValue[] ValuesFor(TweakContext context)
        {
            return Values;
        }

        public override TweakState Detect(TweakContext context)
        {
            TweakValue[] values = ValuesFor(context);
            if (values == null || values.Length == 0)
            {
                return TweakState.NotApplied;
            }

            return values.All(value => value.Matches(context))
                ? TweakState.Applied
                : TweakState.NotApplied;
        }

        public override void Apply(TweakContext context)
        {
            TweakValue[] values = ValuesFor(context);
            if (values == null || values.Length == 0)
            {
                throw new TweakApplyException(
                    "Не найден подходящий видеоадаптер NVIDIA (ветки 000N в классе дисплеев).");
            }

            foreach (TweakValue value in values)
            {
                context.Registry.WriteValue(value.Hive, value.Path, value.Name, value.Value, value.Kind);
            }
        }

        public override void Rollback(TweakContext context)
        {
            // Значение уже было в Windows до WOTBO — не удаляем его.
            if (context.Store.IsExternalMatch(Id))
            {
                return;
            }

            // При наличии бэкапа точные прежние значения вернёт TweakScope.
            // Для старых установок без бэкапа удаляем записанные значения —
            // Windows вернётся к своим значениям по умолчанию.
            if (context.Store.HasBackup(Id))
            {
                return;
            }

            TweakValue[] values = ValuesFor(context);
            if (values == null)
            {
                return;
            }

            foreach (TweakValue value in values)
            {
                context.Registry.DeleteValue(value.Hive, value.Path, value.Name);
            }
        }
    }

    /// <summary>Подсказки и общие данные для набора простых твиков.</summary>
    internal static class TweakValues
    {
        public static TweakValue[] List(params TweakValue[] values)
        {
            return values ?? new TweakValue[0];
        }
    }
}
