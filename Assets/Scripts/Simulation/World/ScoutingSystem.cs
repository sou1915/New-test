using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// What a scout believes about a player. Deliberately vague: the manager sees ranges and words,
    /// never the underlying numbers, and how tight the range is depends on the scout and how long
    /// he has watched.
    /// </summary>
    public struct ScoutReport
    {
        public int Player;
        public int Scout;
        public int Club;
        public int DaysObserved;
        /// <summary>0..1. Below about 0.35 the report barely commits to anything.</summary>
        public float Confidence;

        public int AbilityLow;
        public int AbilityHigh;
        public int PotentialLow;
        public int PotentialHigh;

        public string Summary;
        public string Strengths;
        public string Weaknesses;
        public string Verdict;
    }

    /// <summary>
    /// Scouting. A report is the truth blurred by the scout's judgement, his knowledge of the
    /// player's country, and how long he has been watching — so an unknown teenager in a league
    /// your network does not cover really is a gamble.
    /// </summary>
    public static class ScoutingSystem
    {
        /// <summary>Assignments in progress, keyed by player.</summary>
        public sealed class Assignment
        {
            public int Player;
            public int Scout;
            public int StartDate;
            public int DaysObserved;
        }

        public static ScoutReport Produce(WorldDatabase db, Rng rng, int scout, int player, int daysObserved)
        {
            ScoutReport report = new ScoutReport();
            report.Player = player;
            report.Scout = scout;
            report.Club = db.Staff.Club[scout];
            report.DaysObserved = daysObserved;

            int judgeAbility = db.Staff.GetAttr(scout, StaffAttr.JudgingAbility);
            int judgePotential = db.Staff.GetAttr(scout, StaffAttr.JudgingPotential);
            int knowledge = db.Staff.KnowledgeOf(scout, db.Players.Nation[player]);

            // Confidence is the product of three things the manager can actually influence: who he
            // hired, where that scout knows, and how long he left him there.
            float skill = MathX.Remap(judgeAbility * 0.6f + judgePotential * 0.4f, 1f, 20f, 0.2f, 0.95f);
            float local = MathX.Remap(knowledge, 0f, 20f, 0.35f, 1f);
            float time = MathX.Remap(daysObserved, 0f, 60f, 0.3f, 1f);

            report.Confidence = MathX.Clamp01(skill * local * time);

            int trueAbility = db.Players.CurrentAbility[player];
            int truePotential = db.Players.PotentialAbility[player];

            // The band narrows as confidence rises; the centre is also nudged off-truth, because a
            // poor scout is not merely uncertain, he is wrong.
            float abilitySpread = MathX.Lerp(45f, 5f, report.Confidence);
            float potentialSpread = MathX.Lerp(70f, 12f, report.Confidence);

            float abilityBias = rng.Gaussian(0f, abilitySpread * 0.35f);
            float potentialBias = rng.Gaussian(0f, potentialSpread * 0.35f);

            report.AbilityLow = MathX.Clamp(MathX.RoundToInt(trueAbility + abilityBias - abilitySpread * 0.5f), 1, 200);
            report.AbilityHigh = MathX.Clamp(MathX.RoundToInt(trueAbility + abilityBias + abilitySpread * 0.5f), 1, 200);
            report.PotentialLow = MathX.Clamp(MathX.RoundToInt(truePotential + potentialBias - potentialSpread * 0.5f), 1, 200);
            report.PotentialHigh = MathX.Clamp(MathX.RoundToInt(truePotential + potentialBias + potentialSpread * 0.5f), 1, 200);

            if (report.PotentialLow < report.AbilityLow) report.PotentialLow = report.AbilityLow;
            if (report.PotentialHigh < report.AbilityHigh) report.PotentialHigh = report.AbilityHigh;

            BuildText(db, rng, ref report, player);
            return report;
        }

        private static void BuildText(WorldDatabase db, Rng rng, ref ScoutReport report, int player)
        {
            if (report.Confidence < 0.3f)
            {
                report.Summary = "Limited information available.";
                report.Strengths = "Our scout has not seen enough of him to be specific.";
                report.Weaknesses = "Unknown.";
                report.Verdict = "We would be taking a chance on him.";
                return;
            }

            // Strengths and weaknesses come from the player's actual attribute spread, described
            // in words rather than numbers.
            int bestAttr = -1;
            int worstAttr = -1;
            int bestValue = -1;
            int worstValue = 99;

            for (int a = 0; a < Attr.GoalkeepingStart; a++)
            {
                int value = db.Players.GetAttr(player, a);

                // The scout misjudges individual attributes in proportion to his uncertainty.
                value += MathX.RoundToInt(rng.Gaussian(0f, (1f - report.Confidence) * 4f));

                if (value > bestValue) { bestValue = value; bestAttr = a; }
                if (value < worstValue) { worstValue = value; worstAttr = a; }
            }

            report.Strengths = bestAttr >= 0
                ? Describe(bestValue) + " " + Attr.Name(bestAttr).ToLowerInvariant()
                : "Nothing stands out.";

            report.Weaknesses = worstAttr >= 0
                ? Attr.Name(worstAttr) + " needs work"
                : "No obvious weakness.";

            int age = db.Players.Age(player, db.Today);
            int midPotential = (report.PotentialLow + report.PotentialHigh) / 2;
            int midAbility = (report.AbilityLow + report.AbilityHigh) / 2;

            if (age <= 20 && midPotential - midAbility > 30)
            {
                report.Summary = "Technically promising with real room to grow.";
                report.Verdict = report.Confidence > 0.7f
                    ? "Worth signing now — he could become a key player."
                    : "Interesting, though we would want to watch him longer.";
            }
            else if (midAbility > 150)
            {
                report.Summary = "An established player of genuine quality.";
                report.Verdict = "He would improve our first eleven immediately.";
            }
            else if (midAbility > 110)
            {
                report.Summary = "A dependable squad option.";
                report.Verdict = "Potential future starter, depending on the fee.";
            }
            else
            {
                report.Summary = "Below the level we are looking for.";
                report.Verdict = "Not one to pursue.";
            }
        }

        private static string Describe(int value)
        {
            if (value >= 18) return "Exceptional";
            if (value >= 15) return "Excellent";
            if (value >= 13) return "Good";
            if (value >= 10) return "Reasonable";
            return "Modest";
        }

        /// <summary>
        /// Finds players worth reporting on, given a scout's knowledge. The search is bounded by
        /// where the scout actually knows, which is what makes assigning scouts a real decision.
        /// </summary>
        public static void Shortlist(WorldDatabase db, Rng rng, int scout, Position position,
            int maxAge, int limit, List<int> into)
        {
            into.Clear();
            if (scout < 0 || scout >= db.Staff.Count) return;

            Dictionary<int, byte> knowledge = db.Staff.NationKnowledge[scout];

            // Sampling rather than a full scan: 40,000 players scanned per search would be
            // wasteful, and a scout does not see everyone anyway.
            int attempts = 3000;
            for (int i = 0; i < attempts && into.Count < limit; i++)
            {
                int p = rng.Next(db.Players.Count);
                if (db.Players.State[p] != (byte)PlayerStatus.Active) continue;
                if (db.Players.Age(p, db.Today) > maxAge) continue;
                if (db.Players.GetPositionRating(p, position) < 14) continue;

                if (knowledge != null)
                {
                    byte known;
                    if (!knowledge.TryGetValue(db.Players.Nation[p], out known) || known < 4) continue;
                }

                into.Add(p);
            }

            into.Sort((a, b) => db.Players.PotentialAbility[b].CompareTo(db.Players.PotentialAbility[a]));
        }

        /// <summary>A scout stationed in a country slowly learns it.</summary>
        public static void ImproveKnowledge(WorldDatabase db, int scout, int nation, float weeks)
        {
            int current = db.Staff.KnowledgeOf(scout, nation);
            float adaptability = db.Staff.GetAttr(scout, StaffAttr.Adaptability) / 20f;
            float gain = weeks * 0.12f * (0.5f + adaptability);

            db.Staff.SetKnowledge(scout, nation, MathX.RoundToInt(current + gain));
        }
    }
}
