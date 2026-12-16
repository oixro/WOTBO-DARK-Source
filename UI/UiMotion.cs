using System;
using System.Diagnostics;
using System.Drawing;
using WOTBO.App;

namespace WOTBO.UI
{
    /// <summary>
    /// Короткие анимации элементов WOTBO (галочки, стрелки отката).
    /// Управляются той же настройкой, что и анимации переключения разделов:
    /// при выключенной настройке состояние меняется мгновенно.
    /// </summary>
    internal static class UiMotion
    {
        private static bool? _enabled;

        public static bool Enabled
        {
            get
            {
                if (_enabled == null)
                {
                    try
                    {
                        _enabled = AppSettings.AnimationsEnabled;
                    }
                    catch
                    {
                        _enabled = true;
                    }
                }

                return _enabled.Value;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            _enabled = enabled;
        }

        public static float Clamp01(float value)
        {
            if (value < 0f)
            {
                return 0f;
            }

            if (value > 1f)
            {
                return 1f;
            }

            return value;
        }

        public static float Linear(float t)
        {
            return Clamp01(t);
        }

        public static float EaseOut(float t)
        {
            t = Clamp01(t);
            float inverse = 1f - t;
            return 1f - inverse * inverse * inverse;
        }

        public static float EaseOutBack(float t)
        {
            t = Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float shifted = t - 1f;
            return 1f + c3 * shifted * shifted * shifted + c1 * shifted * shifted;
        }

        public static Color Mix(Color from, Color to, float t)
        {
            t = Clamp01(t);
            return Color.FromArgb(
                (int)Math.Round(from.A + (to.A - from.A) * t),
                (int)Math.Round(from.R + (to.R - from.R) * t),
                (int)Math.Round(from.G + (to.G - from.G) * t),
                (int)Math.Round(from.B + (to.B - from.B) * t));
        }
    }

    /// <summary>Число, плавно переходящее к цели за заданное время.</summary>
    internal sealed class AnimatedValue
    {
        private readonly Stopwatch _clock = new Stopwatch();
        private float _from;
        private float _to;
        private float _durationMs;
        private Func<float, float> _ease = UiMotion.Linear;
        private bool _animating;

        public AnimatedValue(float initial)
        {
            Value = initial;
        }

        public float Value { get; private set; }

        public bool IsAnimating
        {
            get { return _animating; }
        }

        public void Set(float target, float durationMs, Func<float, float> ease)
        {
            if (Math.Abs(Value - target) < 0.0001f && !_animating)
            {
                Value = target;
                return;
            }

            if (durationMs <= 0f || !UiMotion.Enabled)
            {
                Snap(target);
                return;
            }

            _from = Value;
            _to = target;
            _durationMs = durationMs;
            _ease = ease ?? UiMotion.Linear;
            _clock.Restart();
            _animating = true;
        }

        public void Snap(float target)
        {
            Value = target;
            _animating = false;
            _clock.Reset();
        }

        /// <summary>Обновить значение; true, пока анимация ещё идёт.</summary>
        public bool Tick()
        {
            if (!_animating)
            {
                return false;
            }

            if (!UiMotion.Enabled)
            {
                Snap(_to);
                return false;
            }

            float elapsed = (float)_clock.Elapsed.TotalMilliseconds;
            float t = _durationMs <= 0f ? 1f : elapsed / _durationMs;
            if (t >= 1f)
            {
                Value = _to;
                _animating = false;
                return false;
            }

            Value = _from + (_to - _from) * _ease(UiMotion.Clamp01(t));
            return true;
        }
    }
}
