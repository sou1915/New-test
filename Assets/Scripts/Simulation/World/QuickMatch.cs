using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    public struct QuickResult
    {
        public int HomeGoals;
        public int AwayGoals;
        public int HomeShots;
        public int AwayShots;
        public float HomePossession;
        public int PenaltyWinner;
    }

    /// <summary>
    /// Statistical match resolution for everything the player is not watching.
    ///
    /// The spec is explicit that 100+ leagues must not all be simulated in full. This is the answer:
    /// the same inputs the tick engine uses — squad strength, tactical identity, home advantage,
    /// fatigue — are fed into a closed-form model whose cost is a few dozen operations rather than
    /// 54,000 ticks. Detail scales with how close the competition is to the player.
    /// </summary>
    public static class QuickMatch
    {
        /// <summary>
        /// Resolves a fixture. <paramref name="tier"/> decides how much per-player attribution is
        /// done: a distant league gets a scoreline, the player's own league gets scorers, assists,
        /// cards, ratings and minutes for everyone involved.
        /// </summary>
        public static QuickResult Play(WorldDatabase db, Rng rng, int homeClub, int awayClub,
            SimulationTier tier, int competition)
        {
            float homeStrength = AttackDefenceStrength(db, homeClub);
            float awayStrength = AttackDefenceStrength(db, awayClub);

            // Home advantage is worth roughly a fifth of a goal, plus a share of crowd effect.
            float crowd = MathX.Remap(db.Clubs.StadiumCapacity[homeClub], 3000f, 80000f, 0.06f, 0.22f);
            homeStrength *= 1f + crowd;

            // Derbies are tighter and more chaotic than the ratings suggest.
            bool derby = db.Clubs.AreRivals(homeClub, awayClub);
            float chaos = derby ? 1.25f : 1f;

            float total = homeStrength + awayStrength;
            float homeShare = total <= 0f ? 0.5f : homeStrength / total;

            // Expected goals for each side: a base rate scaled by relative strength.
            float homeExpected = MathX.Clamp(1.35f * (homeShare / 0.5f), 0.25f, 4.2f);
            float awayExpected = MathX.Clamp(1.05f * ((1f - homeShare) / 0.5f), 0.2f, 3.8f);

            QuickResult result = new QuickResult();
            result.HomeGoals = SamplePoisson(rng, homeExpected * chaos);
            result.AwayGoals = SamplePoisson(rng, awayExpected * chaos);
            result.HomeShots = result.HomeGoals * 3 + rng.Range(3, 12);
            result.AwayShots = result.AwayGoals * 3 + rng.Range(2, 11);
            result.HomePossession = MathX.Clamp(homeShare + rng.Range(-0.08f, 0.08f), 0.25f, 0.75f);
            result.PenaltyWinner = -1;

            if (tier == SimulationTier.Background)
            {
                // Distant leagues get a scoreline and nothing else. Even appearance counts are
                // skipped: nobody will ever look, and 100 leagues of bookkeeping is not free.
                return result;
            }

            bool fullDetail = tier == SimulationTier.Detailed;
            ApplyToSquad(db, rng, homeClub, result.HomeGoals, result.AwayGoals, fullDetail);
            ApplyToSquad(db, rng, awayClub, result.AwayGoals, result.HomeGoals, fullDetail);

            return result;
        }

        /// <summary>Resolves a drawn cup tie on penalties.</summary>
        public static int ShootOut(WorldDatabase db, Rng rng, int homeClub, int awayClub)
        {
            float home = AttackDefenceStrength(db, homeClub);
            float away = AttackDefenceStrength(db, awayClub);
            float homeChance = 0.5f + (home - away) * 0.04f;
            return rng.Chance(MathX.Clamp(homeChance, 0.3f, 0.7f)) ? homeClub : awayClub;
        }

        /// <summary>
        /// A single number for how good a team is right now: best eleven ability, adjusted for
        /// availability, condition and morale. Injuries and fatigue therefore affect background
        /// results exactly as they affect watched ones.
        /// </summary>
        public static float AttackDefenceStrength(WorldDatabase db, int club)
        {
            List<int> squad = db.Clubs.Squad[club];
            if (squad == null || squad.Count == 0) return 40f;

            float total = 0f;
            int counted = 0;

            // The eleven best available, approximated by taking the strongest available players.
            for (int i = 0; i < squad.Count && counted < 11; i++)
            {
                int p = squad[i];
                if (!db.Players.IsAvailable(p)) continue;

                float condition = 0.75f + 0.25f * (db.Players.Condition[p] / 100f);
                float morale = 0.94f + 0.12f * (db.Players.Morale[p] / 100f);
                float form = 0.92f + 0.16f * (db.Players.Form[p] / 100f);

                total += db.Players.CurrentAbility[p] * condition * morale * form;
                counted++;
            }

            if (counted == 0) return 35f;

            float average = total / counted;

            // A depleted squad is genuinely worse, not merely smaller.
            if (counted < 11) average *= 0.82f + 0.018f * counted;

            return average;
        }

        /// <summary>Knuth's method. Rates here are small, so the loop terminates in a few steps.</summary>
        private static int SamplePoisson(Rng rng, float lambda)
        {
            if (lambda <= 0f) return 0;

            float limit = MathX.Exp(-lambda);
            float product = rng.Value();
            int count = 0;

            while (product > limit && count < 12)
            {
                count++;
                product *= rng.Value();
            }

            return count;
        }

        /// <summary>
        /// Writes the result back onto the players: appearances, minutes, scorers, assists, cards,
        /// ratings and condition. This is what makes a background league produce a real top-scorer
        /// chart rather than an empty one.
        /// </summary>
        private static void ApplyToSquad(WorldDatabase db, Rng rng, int club, int goalsFor,
            int goalsAgainst, bool fullDetail)
        {
            List<int> squad = db.Clubs.Squad[club];
            if (squad == null || squad.Count == 0) return;

            // Pick an eleven: available players, best first, one of them a goalkeeper.
            List<int> eleven = new List<int>(11);
            int keeper = -1;

            for (int i = 0; i < squad.Count; i++)
            {
                int p = squad[i];
                if (!db.Players.IsAvailable(p)) continue;
                if (db.Players.BestPosition(p) == Position.GK)
                {
                    if (keeper < 0) keeper = p;
                    continue;
                }
                if (eleven.Count < 10) eleven.Add(p);
            }

            if (keeper >= 0) eleven.Add(keeper);
            if (eleven.Count == 0) return;

            for (int i = 0; i < eleven.Count; i++)
            {
                int p = eleven[i];
                db.Players.SeasonApps[p]++;
                db.Players.SeasonMinutes[p] += 90;
                db.Players.CareerApps[p]++;
                db.Players.CareerMinutes[p] += 90;

                // Condition drains and stamina governs how much.
                float drain = rng.Range(18f, 32f)
                              * MathX.Remap(db.Players.GetAttr(p, Attr.Stamina), 1f, 20f, 1.3f, 0.7f);
                db.Players.Condition[p] = (byte)MathX.Clamp(db.Players.Condition[p] - drain, 0f, 100f);
                db.Players.Sharpness[p] = (byte)MathX.Clamp(db.Players.Sharpness[p] + 6f, 0f, 100f);

                if (p == keeper)
                {
                    db.Players.SeasonConceded[p] += (short)goalsAgainst;
                    if (goalsAgainst == 0) db.Players.SeasonCleanSheets[p]++;
                }

                if (fullDetail)
                {
                    float rating = 6.4f + rng.Gaussian(0f, 0.55f)
                                   + (goalsFor - goalsAgainst) * 0.12f;
                    db.Players.SeasonRatingSum[p] += MathX.Clamp(rating, 3f, 10f);
                }
                else
                {
                    db.Players.SeasonRatingSum[p] += 6.5f;
                }
            }

            // Goalscorers, weighted by finishing and how far forward the player plays.
            for (int g = 0; g < goalsFor; g++)
            {
                int scorer = PickWeighted(db, rng, eleven, true);
                if (scorer < 0) continue;
                db.Players.SeasonGoals[scorer]++;
                db.Players.CareerGoals[scorer]++;
                if (fullDetail) db.Players.SeasonRatingSum[scorer] += 0.8f;

                if (rng.Chance(0.62f))
                {
                    int assister = PickWeighted(db, rng, eleven, false);
                    if (assister >= 0 && assister != scorer)
                    {
                        db.Players.SeasonAssists[assister]++;
                        db.Players.CareerAssists[assister]++;
                    }
                }
            }

            // Cards.
            int bookings = rng.Next(3);
            for (int i = 0; i < bookings; i++)
            {
                int booked = eleven[rng.Next(eleven.Count)];
                db.Players.SeasonYellow[booked]++;
                db.Players.DisciplinaryPoints[booked] =
                    (byte)MathX.Min(db.Players.DisciplinaryPoints[booked] + 1, 250);
            }

            if (rng.Chance(0.045f))
            {
                int dismissed = eleven[rng.Next(eleven.Count)];
                db.Players.SeasonRed[dismissed]++;
                db.Players.Suspension[dismissed] = (byte)rng.Range(1, 4);
            }
        }

        private static int PickWeighted(WorldDatabase db, Rng rng, List<int> eleven, bool scoring)
        {
            float total = 0f;
            for (int i = 0; i < eleven.Count; i++) total += GoalWeight(db, eleven[i], scoring);
            if (total <= 0f) return -1;

            float roll = rng.Value() * total;
            for (int i = 0; i < eleven.Count; i++)
            {
                roll -= GoalWeight(db, eleven[i], scoring);
                if (roll <= 0f) return eleven[i];
            }
            return eleven[eleven.Count - 1];
        }

        private static float GoalWeight(WorldDatabase db, int player, bool scoring)
        {
            Position position = db.Players.BestPosition(player);
            if (position == Position.GK) return 0.01f;

            int band = Positions.BandOf(position);
            float positional = scoring
                ? (band == 3 ? 6f : band == 2 ? 2.2f : 0.7f)
                : (band == 3 ? 3f : band == 2 ? 3.4f : 1.1f);

            float skill = scoring
                ? db.Players.GetAttr(player, Attr.Finishing)
                : db.Players.GetAttr(player, Attr.Passing) * 0.5f
                  + db.Players.GetAttr(player, Attr.Vision) * 0.5f;

            return positional * MathX.Remap(skill, 1f, 20f, 0.35f, 2.2f)
                   * MathX.Remap(db.Players.CurrentAbility[player], 30f, 190f, 0.5f, 1.8f);
        }
    }
}
