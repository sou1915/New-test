using System;
using System.Runtime.CompilerServices;

namespace Dugout.Core
{
    /// <summary>
    /// Deterministic xorshift128+ generator. Every system that needs randomness takes one of
    /// these rather than reaching for a global, so a match replayed from the same seed produces
    /// the same ninety minutes. Struct-free (class) because streams are long-lived and shared.
    /// </summary>
    public sealed class Rng
    {
        private ulong _s0;
        private ulong _s1;

        public Rng(ulong seed)
        {
            Reseed(seed);
        }

        public void Reseed(ulong seed)
        {
            // SplitMix64 to spread a small seed across both state words.
            _s0 = Mix(ref seed);
            _s1 = Mix(ref seed);
            if (_s0 == 0 && _s1 == 0) _s1 = 0x9E3779B97F4A7C15UL;
        }

        private static ulong Mix(ref ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            ulong z = x;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong NextULong()
        {
            ulong x = _s0;
            ulong y = _s1;
            _s0 = y;
            x ^= x << 23;
            _s1 = x ^ y ^ (x >> 17) ^ (y >> 26);
            return _s1 + y;
        }

        /// <summary>Uniform in [0,1).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float Value()
        {
            // 24 bits of mantissa is plenty and avoids a double round-trip.
            return (NextULong() >> 40) * (1f / 16777216f);
        }

        /// <summary>Uniform integer in [0, exclusiveMax).</summary>
        public int Next(int exclusiveMax)
        {
            if (exclusiveMax <= 1) return 0;
            return (int)(NextULong() % (ulong)exclusiveMax);
        }

        /// <summary>Uniform integer in [min, exclusiveMax).</summary>
        public int Range(int min, int exclusiveMax)
        {
            if (exclusiveMax <= min) return min;
            return min + Next(exclusiveMax - min);
        }

        public float Range(float min, float max)
        {
            return min + (max - min) * Value();
        }

        public bool Chance(float probability)
        {
            return Value() < probability;
        }

        /// <summary>
        /// Approximately normal via the sum of three uniforms. Cheap, bounded to +/-3 sigma,
        /// which is exactly what we want for attribute rolls that must never produce a 200-rated
        /// teenager off one unlucky tail.
        /// </summary>
        public float Gaussian(float mean, float stdDev)
        {
            float sum = Value() + Value() + Value();
            return mean + (sum - 1.5f) * 2f * stdDev;
        }

        public T Pick<T>(T[] items)
        {
            return items[Next(items.Length)];
        }

        public void Shuffle<T>(System.Collections.Generic.IList<T> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = Next(i + 1);
                T tmp = items[i];
                items[i] = items[j];
                items[j] = tmp;
            }
        }

        /// <summary>A derived stream, so subsystems can branch without disturbing the parent.</summary>
        public Rng Fork(ulong salt)
        {
            return new Rng(NextULong() ^ (salt * 0x9E3779B97F4A7C15UL));
        }

        public void SaveState(out ulong s0, out ulong s1)
        {
            s0 = _s0;
            s1 = _s1;
        }

        public void LoadState(ulong s0, ulong s1)
        {
            _s0 = s0;
            _s1 = s1;
            if (_s0 == 0 && _s1 == 0) _s1 = 0x9E3779B97F4A7C15UL;
        }
    }

    /// <summary>
    /// Plain 2D vector for the simulation layer. Deliberately not UnityEngine.Vector2 — the
    /// simulation assembly has no engine reference at all, which is what keeps the match engine
    /// testable off-device and stops presentation concerns leaking into it.
    /// </summary>
    public struct Vec2 : IEquatable<Vec2>
    {
        public float X;
        public float Y;

        public Vec2(float x, float y)
        {
            X = x;
            Y = y;
        }

        public static readonly Vec2 Zero = new Vec2(0f, 0f);

        public float Length
        {
            get { return (float)Math.Sqrt(X * X + Y * Y); }
        }

        public float SqrLength
        {
            get { return X * X + Y * Y; }
        }

        public Vec2 Normalized
        {
            get
            {
                float len = Length;
                if (len < 1e-5f) return Zero;
                return new Vec2(X / len, Y / len);
            }
        }

        public static Vec2 operator +(Vec2 a, Vec2 b) { return new Vec2(a.X + b.X, a.Y + b.Y); }
        public static Vec2 operator -(Vec2 a, Vec2 b) { return new Vec2(a.X - b.X, a.Y - b.Y); }
        public static Vec2 operator *(Vec2 a, float s) { return new Vec2(a.X * s, a.Y * s); }
        public static Vec2 operator *(float s, Vec2 a) { return new Vec2(a.X * s, a.Y * s); }
        public static Vec2 operator /(Vec2 a, float s) { return new Vec2(a.X / s, a.Y / s); }

        public static float Distance(Vec2 a, Vec2 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static float SqrDistance(Vec2 a, Vec2 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        public static float Dot(Vec2 a, Vec2 b)
        {
            return a.X * b.X + a.Y * b.Y;
        }

        public static Vec2 Lerp(Vec2 a, Vec2 b, float t)
        {
            return new Vec2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }

        /// <summary>Clamps the vector's magnitude, used everywhere velocities are integrated.</summary>
        public static Vec2 ClampLength(Vec2 v, float maxLength)
        {
            float sqr = v.SqrLength;
            if (sqr <= maxLength * maxLength || sqr < 1e-8f) return v;
            float len = (float)Math.Sqrt(sqr);
            return new Vec2(v.X / len * maxLength, v.Y / len * maxLength);
        }

        public bool Equals(Vec2 other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y);
        }

        public override bool Equals(object obj)
        {
            return obj is Vec2 && Equals((Vec2)obj);
        }

        public override int GetHashCode()
        {
            return X.GetHashCode() ^ (Y.GetHashCode() << 2);
        }

        public override string ToString()
        {
            return "(" + X.ToString("0.0") + ", " + Y.ToString("0.0") + ")";
        }
    }

    /// <summary>Maths helpers the simulation needs without dragging in UnityEngine.Mathf.</summary>
    public static class MathX
    {
        public const float Pi = 3.14159265f;
        public const float TwoPi = 6.28318531f;
        public const float Deg2Rad = Pi / 180f;
        public const float Rad2Deg = 180f / Pi;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp(float v, float min, float max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Clamp(int v, int min, int max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }

        public static float LerpUnclamped(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        /// <summary>Maps v from [inMin,inMax] onto [outMin,outMax], clamped.</summary>
        public static float Remap(float v, float inMin, float inMax, float outMin, float outMax)
        {
            if (Math.Abs(inMax - inMin) < 1e-6f) return outMin;
            float t = Clamp01((v - inMin) / (inMax - inMin));
            return outMin + (outMax - outMin) * t;
        }

        public static float Min(float a, float b) { return a < b ? a : b; }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static int Min(int a, int b) { return a < b ? a : b; }
        public static int Max(int a, int b) { return a > b ? a : b; }
        public static float Abs(float a) { return a < 0f ? -a : a; }
        public static int Abs(int a) { return a < 0 ? -a : a; }
        public static float Sqrt(float a) { return (float)Math.Sqrt(a); }
        public static float Sin(float a) { return (float)Math.Sin(a); }
        public static float Cos(float a) { return (float)Math.Cos(a); }
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
        public static float Exp(float a) { return (float)Math.Exp(a); }

        public static int RoundToInt(float v)
        {
            return (int)Math.Round(v, MidpointRounding.AwayFromZero);
        }

        /// <summary>Logistic curve. The workhorse for turning an attribute gap into a probability.</summary>
        public static float Logistic(float x, float steepness)
        {
            return 1f / (1f + Exp(-x * steepness));
        }

        /// <summary>
        /// Smooth approach towards a target that is framerate independent.
        /// Used by anything that eases (camera, defensive line height, tempo).
        /// </summary>
        public static float Approach(float current, float target, float rate, float dt)
        {
            float t = 1f - Exp(-rate * dt);
            return current + (target - current) * t;
        }

        public static float ShortestAngle(float from, float to)
        {
            float delta = (to - from) % TwoPi;
            if (delta > Pi) delta -= TwoPi;
            if (delta < -Pi) delta += TwoPi;
            return delta;
        }
    }
}
