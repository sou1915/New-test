using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>
    /// How players grow into, and fall away from, their potential.
    ///
    /// Every player carries a curve index, which is why two 17-year-olds with identical potential
    /// can have completely different careers: one peaks at 23 and fades, the other is still
    /// improving at 29. The spec's requirement that "not every young player should become a
    /// superstar" lives here — the curve caps how much of potential is ever actually reached.
    /// </summary>
    public static class DevelopmentCurves
    {
        public const int EarlyBloomer = 0;
        public const int Standard = 1;
        public const int LateBloomer = 2;
        public const int Prodigy = 3;
        public const int SlowBurner = 4;
        public const int Journeyman = 5;

        public const int Count = 6;

        public static readonly string[] Names =
        {
            "Early Bloomer", "Standard", "Late Bloomer", "Prodigy", "Slow Burner", "Journeyman"
        };

        /// <summary>Age at which each curve reaches its ceiling.</summary>
        private static readonly float[] PeakAge = { 24f, 27f, 30f, 23f, 29f, 26f };

        /// <summary>Age at which decline starts to bite.</summary>
        private static readonly float[] DeclineAge = { 28f, 30f, 32f, 29f, 32f, 29f };

        /// <summary>
        /// The fraction of potential this curve ever actually delivers. A Journeyman tops out at
        /// around three quarters of what he might have been — that is the "wasted talent" case, and
        /// it is deliberately the most common outcome after Standard.
        /// </summary>
        private static readonly float[] Ceiling = { 0.94f, 0.97f, 1.00f, 1.00f, 0.92f, 0.78f };

        /// <summary>Rate multiplier while still growing.</summary>
        private static readonly float[] GrowthRate = { 1.30f, 1.00f, 0.78f, 1.55f, 0.70f, 0.85f };

        /// <summary>Rate multiplier once past the decline age.</summary>
        private static readonly float[] DeclineRate = { 1.15f, 1.00f, 0.85f, 1.10f, 0.80f, 1.20f };

        public static float PeakAgeOf(int curve) { return PeakAge[curve % Count]; }
        public static float DeclineAgeOf(int curve) { return DeclineAge[curve % Count]; }
        public static float CeilingOf(int curve) { return Ceiling[curve % Count]; }
        public static float GrowthRateOf(int curve) { return GrowthRate[curve % Count]; }
        public static float DeclineRateOf(int curve) { return DeclineRate[curve % Count]; }

        /// <summary>
        /// Roughly what fraction of his potential a player of this age would typically have
        /// realised. Used at world generation to give existing players a believable starting
        /// ability without simulating twenty years of their past.
        /// </summary>
        public static float MaturityAt(int age)
        {
            if (age <= 16) return 0.42f;
            if (age <= 17) return 0.50f;
            if (age <= 18) return 0.58f;
            if (age <= 19) return 0.66f;
            if (age <= 20) return 0.73f;
            if (age <= 21) return 0.79f;
            if (age <= 22) return 0.85f;
            if (age <= 23) return 0.90f;
            if (age <= 24) return 0.94f;
            if (age <= 25) return 0.97f;
            if (age <= 28) return 1.00f;
            if (age <= 30) return 0.98f;
            if (age <= 32) return 0.93f;
            if (age <= 34) return 0.86f;
            if (age <= 36) return 0.78f;
            return 0.68f;
        }

        /// <summary>
        /// Ability change for one development step (a month of in-game time), before training,
        /// playing time, facilities and personality are applied on top.
        /// </summary>
        public static float MonthlyDrift(int curve, int age, int currentAbility, int potentialAbility)
        {
            curve = curve % Count;
            float ceiling = potentialAbility * Ceiling[curve];
            float peak = PeakAge[curve];
            float decline = DeclineAge[curve];

            if (age < peak)
            {
                float headroom = ceiling - currentAbility;
                if (headroom <= 0f) return 0f;

                // Growth is fastest when a long way short of the ceiling and slows as it closes,
                // which stops every prospect converging on his potential at exactly the same age.
                float closeness = MathX.Clamp01(headroom / MathX.Max(1f, ceiling * 0.45f));
                float youthBoost = MathX.Remap(age, 15f, peak, 1.4f, 0.6f);
                return 0.55f * GrowthRate[curve] * closeness * youthBoost;
            }

            if (age < decline)
            {
                // Plateau: small drift either way keeps ratings alive without meaningful change.
                return 0.04f;
            }

            float yearsPast = age - decline;
            return -0.18f * DeclineRate[curve] * (1f + yearsPast * 0.42f);
        }

        /// <summary>Probability that a player of this age and ability decides to retire this summer.</summary>
        public static float RetirementChance(int age, int currentAbility)
        {
            if (age < 31) return 0f;

            // Better players hang on longer, and everyone goes by 42.
            float ageWeight = MathX.Remap(age, 31f, 41f, 0.03f, 0.95f);
            float abilityWeight = MathX.Remap(currentAbility, 40f, 170f, 1.35f, 0.55f);
            return MathX.Clamp01(ageWeight * abilityWeight);
        }
    }
}
