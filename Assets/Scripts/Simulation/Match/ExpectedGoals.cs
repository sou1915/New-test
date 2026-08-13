using Dugout.Core;

namespace Dugout.Simulation
{
    /// <summary>
    /// The chance-quality model. One place decides how good a shooting opportunity is, and both
    /// the brain (deciding whether to shoot) and the resolver (deciding whether it goes in) use it,
    /// so a player never takes a shot the engine then treats as a different chance.
    /// </summary>
    public static class ExpectedGoals
    {
        /// <summary>
        /// Probability that an average finisher scores from this position, before the shooter's
        /// own finishing and the keeper are applied.
        /// </summary>
        public static float Estimate(MatchEngine engine, MatchPlayer shooter, MatchTeam team,
            MatchTeam opponent, float distance)
        {
            if (distance < 0.5f) distance = 0.5f;

            Vec2 goal = team.AttackingGoal;

            // Angle: how much of the goal mouth the shooter can actually see.
            float lateral = MathX.Abs(shooter.Pos.X - Pitch.HalfWidth);
            float halfGoal = Pitch.GoalWidth * 0.5f;
            float angle = MathX.Atan2(halfGoal + lateral, distance) - MathX.Atan2(lateral - halfGoal, distance);
            float angleFactor = MathX.Clamp01(angle / 0.7f);

            // Distance decay: steep, as it is in reality.
            float distanceFactor = MathX.Exp(-distance * 0.115f);

            float baseValue = 0.85f * distanceFactor * angleFactor;

            // Bodies in the way.
            int blockers = 0;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer o = opponent.OnPitch[slot];
                if (o == null || !o.OnPitch || o.IsGoalkeeper) continue;

                Vec2 toGoal = goal - shooter.Pos;
                float length = toGoal.Length;
                if (length < 0.1f) continue;
                Vec2 direction = toGoal / length;

                Vec2 toOpponent = o.Pos - shooter.Pos;
                float along = Vec2.Dot(toOpponent, direction);
                if (along < 0f || along > length) continue;

                float lateralOffset = Vec2.Distance(o.Pos, shooter.Pos + direction * along);
                if (lateralOffset < 1.3f) blockers++;
            }

            baseValue *= MathX.Pow(0.72f, blockers);

            // Being pressed at the moment of striking the ball.
            float pressure = engine.PressureOn(shooter);
            baseValue *= MathX.Remap(pressure, 0f, 3f, 1f, 0.55f);

            return MathX.Clamp(baseValue, 0.005f, 0.95f);
        }

        /// <summary>
        /// Converts chance quality into an actual outcome probability for a specific shooter,
        /// accounting for finishing, composure and match sharpness.
        /// </summary>
        public static float ConversionChance(MatchPlayer shooter, float chanceQuality, float distance)
        {
            float finishing = distance > 20f
                ? shooter.LongShots * 0.7f + shooter.Technique * 0.3f
                : shooter.Finishing * 0.75f + shooter.Composure * 0.25f;

            float skill = MathX.Remap(finishing, 1f, 20f, 0.55f, 1.55f);
            float sharpness = MathX.Remap(shooter.Sharpness, 0f, 100f, 0.85f, 1.05f);

            return MathX.Clamp01(chanceQuality * skill * sharpness);
        }

        /// <summary>A chance good enough that missing it is notable — used by the match analysis.</summary>
        public static bool IsBigChance(float chanceQuality)
        {
            return chanceQuality >= 0.30f;
        }
    }
}
