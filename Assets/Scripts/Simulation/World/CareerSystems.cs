using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>Training focuses a club can set. Each biases which attributes improve.</summary>
    public static class TrainingFocuses
    {
        public const int Balanced = 0;
        public const int Fitness = 1;
        public const int Tactical = 2;
        public const int Technical = 3;
        public const int Attacking = 4;
        public const int Defending = 5;
        public const int Passing = 6;
        public const int SetPieces = 7;
        public const int Recovery = 8;
        public const int YouthDevelopment = 9;

        public const int Count = 10;

        public static readonly string[] Names =
        {
            "Balanced", "Fitness", "Tactical", "Technical", "Attacking", "Defending",
            "Passing", "Set Pieces", "Recovery", "Youth Development"
        };

        /// <summary>Attributes each focus pushes hardest.</summary>
        public static int[] AttributesFor(int focus)
        {
            switch (focus)
            {
                case Fitness: return new[] { Attr.Stamina, Attr.Strength, Attr.NaturalFitness, Attr.Pace };
                case Tactical: return new[] { Attr.Positioning, Attr.Teamwork, Attr.Decisions, Attr.Concentration };
                case Technical: return new[] { Attr.Technique, Attr.FirstTouch, Attr.Dribbling, Attr.Flair };
                case Attacking: return new[] { Attr.Finishing, Attr.OffTheBall, Attr.LongShots, Attr.Composure };
                case Defending: return new[] { Attr.Marking, Attr.Tackling, Attr.Positioning, Attr.Anticipation };
                case Passing: return new[] { Attr.Passing, Attr.Vision, Attr.FirstTouch, Attr.Decisions };
                case SetPieces: return new[] { Attr.Corners, Attr.FreeKicks, Attr.Penalties, Attr.Crossing };
                default: return new[] { Attr.Technique, Attr.Passing, Attr.Positioning, Attr.Stamina };
            }
        }
    }

    /// <summary>
    /// Weekly training.
    ///
    /// Intensity is the trade the manager is actually making, and it is a real one: harder training
    /// develops players measurably faster, but it drains condition, and condition is the largest
    /// term in the injury model. A squad kept on Very Hard all season will improve and then spend
    /// February in the treatment room.
    /// </summary>
    public static class TrainingSystem
    {
        /// <summary>Development multiplier by intensity, 0 (very light) to 4 (very hard).</summary>
        private static readonly float[] IntensityGain = { 0.45f, 0.72f, 1f, 1.32f, 1.68f };

        /// <summary>Condition cost multiplier by intensity.</summary>
        private static readonly float[] IntensityCost = { 0.35f, 0.65f, 1f, 1.45f, 2.0f };

        public static readonly string[] IntensityNames =
        {
            "Very Light", "Light", "Normal", "Hard", "Very Hard"
        };

        public static void RunWeek(WorldDatabase db, Rng rng, int club)
        {
            List<int> squad = db.Clubs.Squad[club];
            if (squad == null || squad.Count == 0) return;

            float facilities = db.Clubs.TrainingFacilities[club] / 20f;
            int coachQuality = AverageCoaching(db, club);
            float coaching = coachQuality / 20f;

            int level = MathX.Clamp(db.Clubs.TrainingIntensity[club], 0, 4);
            float intensityGain = IntensityGain[level];
            float intensityCost = IntensityCost[level];

            // A recovery week is exactly that: no development, but condition comes back.
            bool recovery = db.Clubs.TrainingFocus[club] == TrainingFocuses.Recovery;

            for (int i = 0; i < squad.Count; i++)
            {
                int p = squad[i];
                if (db.Players.State[p] != (byte)PlayerStatus.Active) continue;

                bool injured = db.Players.Injury[p] != (byte)InjuryType.None;
                float participation = injured ? 0.25f : 1f;

                // Professionalism and determination decide how much of the session lands.
                float application = MathX.Remap(
                    db.Players.GetHidden(p, Hidden.Professionalism) * 0.6f
                    + db.Players.GetAttr(p, Attr.Determination) * 0.4f, 1f, 20f, 0.55f, 1.45f);

                float gain = 0.12f * participation * application * intensityGain
                             * (0.5f + facilities * 0.5f) * (0.6f + coaching * 0.6f);

                if (!recovery) ApplyAttributeGain(db, rng, p, club, gain);

                if (recovery)
                {
                    // Recovery restores rather than costs, which is why it exists as an option.
                    db.Players.Condition[p] = (byte)MathX.Clamp(
                        db.Players.Condition[p] + rng.Range(6f, 12f), 0f, 100f);
                    continue;
                }

                float cost = (injured ? 2f : rng.Range(3f, 9f)) * intensityCost;
                db.Players.Condition[p] = (byte)MathX.Clamp(db.Players.Condition[p] - cost, 0f, 100f);
                db.Players.Sharpness[p] = (byte)MathX.Clamp(
                    db.Players.Sharpness[p] + 3f * intensityGain, 0f, 100f);

                // Injury risk rides on condition, so hard training raises it twice over: directly
                // here, and indirectly by leaving everyone more tired.
                if (!injured) InjurySystem.RollTrainingInjury(db, rng, p, intensityCost);
            }
        }

        /// <summary>The focus a player is actually training under, resolving the inherit sentinel.</summary>
        public static int ResolveFocus(WorldDatabase db, int player, int club)
        {
            byte individual = db.Players.TrainingFocus[player];
            if (individual != PlayerTable.InheritClubTraining) return individual % TrainingFocuses.Count;
            if (club < 0) return TrainingFocuses.Balanced;
            return db.Clubs.TrainingFocus[club] % TrainingFocuses.Count;
        }

        private static void ApplyAttributeGain(WorldDatabase db, Rng rng, int player, int club, float gain)
        {
            int focus = ResolveFocus(db, player, club);
            int[] targets = TrainingFocuses.AttributesFor(focus);

            // Only a fraction of sessions produce a visible attribute change, which keeps
            // development feeling earned rather than automatic.
            if (!rng.Chance(gain)) return;

            int attribute = targets[rng.Next(targets.Length)];
            int current = db.Players.GetAttr(player, attribute);

            // Harder to improve what is already excellent.
            float difficulty = MathX.Remap(current, 1f, 20f, 1f, 0.15f);
            if (!rng.Chance(difficulty)) return;

            // Attribute growth is bounded by remaining potential.
            if (db.Players.CurrentAbility[player] >= db.Players.PotentialAbility[player]
                && !rng.Chance(0.15f))
            {
                return;
            }

            db.Players.SetAttr(player, attribute, current + 1);
        }

        private static int AverageCoaching(WorldDatabase db, int club)
        {
            int total = 0;
            int count = 0;

            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] != club) continue;
                byte role = db.Staff.Role[s];
                if (role != (byte)StaffRole.Coach && role != (byte)StaffRole.FitnessCoach
                    && role != (byte)StaffRole.GoalkeepingCoach && role != (byte)StaffRole.YouthCoach)
                {
                    continue;
                }

                total += db.Staff.GetAttr(s, StaffAttr.Technical) + db.Staff.GetAttr(s, StaffAttr.Mental);
                count += 2;
            }

            return count == 0 ? 8 : total / count;
        }
    }

    /// <summary>
    /// Monthly ability movement. Development is the sum of the player's curve, his age, how much
    /// he is playing, the club's facilities, and who is mentoring him — so two identical prospects
    /// at different clubs genuinely turn out differently.
    /// </summary>
    public static class DevelopmentSystem
    {
        public static void Step(WorldDatabase db, Rng rng, int player, int club,
            RelationshipSystem relationships)
        {
            PlayerTable players = db.Players;
            if (players.State[player] != (byte)PlayerStatus.Active) return;

            int age = players.Age(player, db.Today);
            int current = players.CurrentAbility[player];
            int potential = players.PotentialAbility[player];

            float drift = DevelopmentCurves.MonthlyDrift(
                players.DevelopmentCurve[player], age, current, potential);

            if (drift > 0f)
            {
                // Playing time is the main accelerator for a young player.
                float minutes = players.SeasonMinutes[player];
                float playingBoost = MathX.Remap(minutes, 0f, 2000f, 0.55f, 1.5f);

                float facilities = MathX.Remap(db.Clubs.TrainingFacilities[club], 1f, 20f, 0.7f, 1.35f);
                float determination = MathX.Remap(players.GetAttr(player, Attr.Determination),
                    1f, 20f, 0.75f, 1.3f);
                float mentoring = MentoringBonus(db, club, player, age, relationships);

                drift *= playingBoost * facilities * determination * mentoring;
            }
            else if (drift < 0f)
            {
                // Professionals age better.
                float professionalism = MathX.Remap(players.GetHidden(player, Hidden.Professionalism),
                    1f, 20f, 1.25f, 0.7f);
                drift *= professionalism;
            }

            // Random variation so no two careers are identical.
            drift += rng.Gaussian(0f, 0.12f);

            float updated = current + drift;
            players.CurrentAbility[player] = (short)MathX.Clamp(
                MathX.RoundToInt(updated), 1, potential);

            // A player who badly exceeds expectations can raise his ceiling a little; one who
            // never plays can have it quietly trimmed.
            if (age <= 21 && players.AverageRating(player) > 7.4f && rng.Chance(0.06f))
            {
                players.PotentialAbility[player] = (short)MathX.Min(200, potential + rng.Range(1, 4));
            }
            else if (age <= 23 && players.SeasonMinutes[player] < 200 && rng.Chance(0.05f))
            {
                players.PotentialAbility[player] = (short)MathX.Max(current, potential - rng.Range(1, 3));
            }

            RevalueAndReputation(db, player, club, age);
        }

        /// <summary>
        /// An experienced professional speeds up the youngsters around him. An explicit mentoring
        /// bond from the dressing room is worth considerably more than merely sharing a squad with
        /// a good pro, which is what makes those bonds worth having.
        /// </summary>
        private static float MentoringBonus(WorldDatabase db, int club, int player, int age,
            RelationshipSystem relationships)
        {
            if (age > 23) return 1f;

            if (relationships != null)
            {
                int mentor = relationships.MentorOf(player);
                if (mentor >= 0 && db.Players.Club[mentor] == club)
                {
                    // Scaled by how good a professional the mentor actually is.
                    float quality = MathX.Remap(
                        db.Players.GetHidden(mentor, Hidden.Professionalism) * 0.5f
                        + db.Players.GetAttr(mentor, Attr.Leadership) * 0.5f,
                        1f, 20f, 1.10f, 1.40f);
                    return quality;
                }
            }

            List<int> squad = db.Clubs.Squad[club];
            if (squad == null) return 1f;

            for (int i = 0; i < squad.Count; i++)
            {
                int mate = squad[i];
                if (mate == player) continue;
                if (db.Players.Age(mate, db.Today) < 28) continue;
                if (db.Players.HasTrait(mate, Trait.Mentor) || db.Players.HasTrait(mate, Trait.Professional))
                {
                    return 1.12f;
                }
            }

            return 1f;
        }

        private static void RevalueAndReputation(WorldDatabase db, int player, int club, int age)
        {
            int value = WorldGenerator.MarketValue(
                db.Players.CurrentAbility[player],
                db.Players.PotentialAbility[player],
                age,
                db.Clubs.Reputation[club]);

            // Values move towards the new figure rather than jumping, so the market feels stable.
            db.Players.Value[player] = MathX.RoundToInt(
                MathX.Lerp(db.Players.Value[player], value, 0.35f));

            float targetReputation = db.Players.CurrentAbility[player] * 0.8f
                                     + db.Clubs.Reputation[club] * 0.2f;
            db.Players.Reputation[player] = (short)MathX.RoundToInt(
                MathX.Lerp(db.Players.Reputation[player], targetReputation, 0.15f));
        }
    }

    /// <summary>
    /// Injuries. Risk is a product of age, condition, congestion, playing style and the player's
    /// own hidden injury proneness — never a flat random roll.
    /// </summary>
    public static class InjurySystem
    {
        public static void RollTrainingInjury(WorldDatabase db, Rng rng, int player,
            float intensityMultiplier)
        {
            float risk = BaseRisk(db, player) * 0.35f * intensityMultiplier;
            if (rng.Chance(risk)) Apply(db, rng, player, false);
        }

        public static void RollMatchInjury(WorldDatabase db, Rng rng, int player)
        {
            float risk = BaseRisk(db, player);
            if (rng.Chance(risk)) Apply(db, rng, player, true);
        }

        private static float BaseRisk(WorldDatabase db, int player)
        {
            int age = db.Players.Age(player, db.Today);

            float ageFactor = age < 22 ? 0.9f : age < 29 ? 1f : MathX.Remap(age, 29f, 38f, 1.1f, 1.9f);
            float condition = MathX.Remap(db.Players.Condition[player], 100f, 30f, 0.7f, 2.4f);
            float proneness = MathX.Remap(db.Players.GetHidden(player, Hidden.InjuryProneness),
                1f, 20f, 0.4f, 2.2f);
            float fitness = MathX.Remap(db.Players.GetAttr(player, Attr.NaturalFitness),
                1f, 20f, 1.35f, 0.7f);

            return MathX.Clamp(0.006f * ageFactor * condition * proneness * fitness, 0.0005f, 0.2f);
        }

        public static void Apply(WorldDatabase db, Rng rng, int player, bool inMatch)
        {
            InjuryType type = PickType(rng);
            int days = Injuries.BaseDays[(int)type];

            // Individual variation, plus a penalty for the injury-prone.
            float multiplier = rng.Range(0.65f, 1.5f)
                               * MathX.Remap(db.Players.GetHidden(player, Hidden.InjuryProneness),
                                   1f, 20f, 0.85f, 1.3f);

            days = MathX.Max(1, MathX.RoundToInt(days * multiplier));

            db.Players.Injury[player] = (byte)type;
            db.Players.InjuryDays[player] = (short)days;
            db.Players.Condition[player] = (byte)MathX.Min(db.Players.Condition[player], 55);

            // A long lay-off hurts morale and match sharpness alike.
            if (days > 21)
            {
                db.Players.Morale[player] = (byte)MathX.Clamp(db.Players.Morale[player] - 12f, 0f, 100f);
                db.Players.Sharpness[player] = (byte)MathX.Clamp(db.Players.Sharpness[player] - 25f, 0f, 100f);
            }
        }

        private static InjuryType PickType(Rng rng)
        {
            float total = 0f;
            for (int i = 1; i < Injuries.Weight.Length; i++) total += Injuries.Weight[i];

            float roll = rng.Value() * total;
            for (int i = 1; i < Injuries.Weight.Length; i++)
            {
                roll -= Injuries.Weight[i];
                if (roll <= 0f) return (InjuryType)i;
            }
            return InjuryType.Knock;
        }
    }

    /// <summary>
    /// Club finances. Revenue arrives weekly from gate receipts, sponsorship and merchandising;
    /// wages and running costs go out at the same time.
    /// </summary>
    public static class FinanceSystem
    {
        public static void RunWeek(WorldDatabase db, int club)
        {
            long income = WeeklyIncome(db, club);
            long outgoings = WeeklyOutgoings(db, club);

            db.Clubs.Balance[club] += income - outgoings;

            // A club in the red loses transfer headroom rather than simply going negative forever.
            if (db.Clubs.Balance[club] < 0)
            {
                db.Clubs.TransferBudget[club] = 0;
            }
        }

        public static long WeeklyIncome(WorldDatabase db, int club)
        {
            int reputation = db.Clubs.Reputation[club];
            int capacity = db.Clubs.StadiumCapacity[club];

            // Roughly one home match a fortnight over a season.
            float attendance = capacity * MathX.Remap(db.Clubs.FanConfidence[club], 0f, 100f, 0.55f, 0.98f);
            long gate = (long)(attendance * db.Clubs.SeasonTicketPrice[club] * 0.5f / 26f);

            long sponsorship = (long)reputation * reputation * 30L;
            long merchandising = (long)reputation * 120L;

            return gate + sponsorship + merchandising;
        }

        public static long WeeklyOutgoings(WorldDatabase db, int club)
        {
            long wages = db.Clubs.WageSpend[club];

            long staffWages = 0;
            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] == club) staffWages += db.Staff.Wage[s];
            }

            long running = db.Clubs.StadiumCapacity[club] * 4L
                           + db.Clubs.TrainingFacilities[club] * 3000L
                           + db.Clubs.YouthFacilities[club] * 2000L;

            return wages + staffWages + running;
        }

        public static long ProjectedAnnualProfit(WorldDatabase db, int club)
        {
            return (WeeklyIncome(db, club) - WeeklyOutgoings(db, club)) * 52L;
        }
    }

    /// <summary>
    /// The board. Confidence moves with league position against expectation, and a manager who
    /// stays below it long enough gets dismissed — including the player.
    /// </summary>
    public static class BoardSystem
    {
        public static void Review(WorldDatabase db, Rng rng, int club, NewsSystem news, int playerClub)
        {
            int league = db.Clubs.League[club];
            LeagueStandings table = db.StandingsFor(league);
            if (table == null || table.Size < 2) return;

            int position = table.PositionOf(club);
            if (position <= 0) return;

            float actual = (position - 1f) / (table.Size - 1f);
            int expectation = db.Clubs.BoardExpectation[club];
            float target = BoardExpectations.TargetPositionFraction[expectation];

            // Positive when doing better than asked.
            float surplus = target - actual;

            // Early in the season the board is patient; by spring it is not.
            int played = table.Played[MathX.Max(0, table.SlotOf(club))];
            float weight = MathX.Remap(played, 0f, 30f, 0.25f, 1.4f);

            float delta = surplus * 22f * weight;
            float confidence = db.Clubs.BoardConfidence[club] + delta;
            db.Clubs.BoardConfidence[club] = (byte)MathX.Clamp(confidence, 0f, 100f);

            float fanDelta = surplus * 26f * weight;
            db.Clubs.FanConfidence[club] = (byte)MathX.Clamp(
                db.Clubs.FanConfidence[club] + fanDelta, 0f, 100f);

            // Dismissal. The player's own club is never sacked automatically here — the game layer
            // handles that so it can show the message and offer a new post.
            if (club == playerClub) return;

            if (db.Clubs.BoardConfidence[club] < 12 && played > 8 && rng.Chance(0.25f))
            {
                SackManager(db, rng, club, news, playerClub);
            }
        }

        public static void SackManager(WorldDatabase db, Rng rng, int club, NewsSystem news, int playerClub)
        {
            int manager = db.Clubs.ManagerId[club];
            if (manager < 0) return;

            db.Staff.Club[manager] = -1;
            db.Clubs.ManagerId[club] = -1;
            db.Clubs.BoardConfidence[club] = 50;

            news.ManagerDismissed(manager, club, playerClub);
            HireReplacement(db, rng, club);
        }

        /// <summary>Fills a vacancy from the unemployed pool, preferring reputable candidates.</summary>
        public static void HireReplacement(WorldDatabase db, Rng rng, int club)
        {
            int best = -1;
            float bestScore = float.MinValue;
            int clubReputation = db.Clubs.Reputation[club];

            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] >= 0) continue;
                if (db.Staff.Role[s] != (byte)StaffRole.Manager) continue;
                if (db.Staff.IsHuman[s] != 0) continue;

                // A big club will not hire someone far below its standing, and vice versa.
                float fit = -MathX.Abs(db.Staff.Reputation[s] - clubReputation);
                float score = fit + rng.Range(-25f, 25f);

                if (score > bestScore)
                {
                    bestScore = score;
                    best = s;
                }
            }

            if (best < 0) return;

            db.Staff.Club[best] = club;
            db.Clubs.ManagerId[club] = best;
        }
    }
}
