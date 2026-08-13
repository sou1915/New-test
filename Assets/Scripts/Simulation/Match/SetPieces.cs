using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Restarts. Every one reads the manager's set-piece instructions, so "Corner Delivery:
    /// Inswinging" and "Bodies In The Box: Very High" change where players stand and where the
    /// ball is aimed rather than being labels on a menu.
    /// </summary>
    public static class SetPieces
    {
        /// <summary>Throw-ins, goal kicks and free kicks all restart through here.</summary>
        public static void TakeRestart(MatchEngine engine, int side, Vec2 position)
        {
            MatchTeam team = engine.TeamOf(side);
            MatchPlayer taker = NearestOutfield(team, position);
            if (taker == null) taker = team.Goalkeeper;
            if (taker == null) return;

            taker.Pos = position;
            engine.GiveBallTo(taker);

            bool isGoalKick = Vec2.Distance(position, team.DefendingGoal) < 12f;

            if (isGoalKick)
            {
                MatchPlayer keeper = team.Goalkeeper;
                if (keeper != null)
                {
                    keeper.Pos = position;
                    engine.GiveBallTo(keeper);
                    TakeGoalKick(engine, team, keeper);
                }
                return;
            }

            bool longThrow = team.Tactics.IsOn(Tactic.LongThrows)
                             && PlayerBrain.AdvancedY(team, position) > Pitch.Length * 0.7f;

            if (longThrow)
            {
                Vec2 box = team.AttackingGoal;
                Vec2 aim = box + new Vec2(0f, PlayerBrain.AdvanceDirection(team).Y * -7f);
                MatchPlayer target = MostAdvanced(team, taker);
                engine.KickBall(taker, aim, 16f, 6.5f, target);
                taker.Action = PlayerAction.Throw;
                taker.ActionTimer = 0.4f;
                return;
            }

            // Otherwise the brain resolves it on the next tick like any other possession.
            taker.TimeOnBall = 0f;
        }

        /// <summary>
        /// Goal kicks split between playing out and going long, exactly as the manager instructed
        /// via Build From Goalkeeper and Keeper Distribution.
        /// </summary>
        private static void TakeGoalKick(MatchEngine engine, MatchTeam team, MatchPlayer keeper)
        {
            bool playShort = engine.Random.Chance(team.Model.KeeperShortDistribution);

            if (playShort)
            {
                MatchPlayer nearest = NearestDefender(team, keeper);
                if (nearest != null)
                {
                    engine.KickBall(keeper, nearest.Pos, 12f, 0.4f, nearest);
                    keeper.Action = PlayerAction.Pass;
                    keeper.ActionTimer = 0.3f;
                    return;
                }
            }

            MatchPlayer target = MostAdvanced(team, keeper);
            Vec2 aim = target != null
                ? target.Pos
                : keeper.Pos + PlayerBrain.AdvanceDirection(team) * 55f;

            engine.KickBall(keeper, aim, 24f, 9f, target);
            keeper.Action = PlayerAction.LongPass;
            keeper.ActionTimer = 0.4f;
        }

        public static void TakeCorner(MatchEngine engine, int side, Vec2 position)
        {
            MatchTeam team = engine.TeamOf(side);
            MatchTeam opponent = engine.Opponent(team);

            MatchPlayer taker = PickCornerTaker(team);
            if (taker == null) return;

            taker.Pos = position;

            // Bodies in the box is a real instruction: it decides how many attackers are sent up.
            int bodies = 2 + team.Tactics.Get(Tactic.CornerBodiesInBox);
            LoadBox(engine, team, opponent, bodies, taker);

            Vec2 goal = team.AttackingGoal;
            int delivery = team.Tactics.Get(Tactic.CornerDelivery);

            if (delivery == 2)
            {
                // Short corner.
                MatchPlayer support = NearestTeammate(team, position, taker);
                if (support != null)
                {
                    engine.KickBall(taker, support.Pos, 10f, 0.4f, support);
                    taker.Action = PlayerAction.Pass;
                    return;
                }
            }

            float depthSign = team.AttackingPositiveY ? -1f : 1f;
            Vec2 aim;

            switch (delivery)
            {
                case 3: aim = goal + new Vec2(position.X < Pitch.HalfWidth ? -4f : 4f, depthSign * 4.5f); break;
                case 4: aim = goal + new Vec2(position.X < Pitch.HalfWidth ? 4.5f : -4.5f, depthSign * 8f); break;
                default: aim = goal + new Vec2(0f, depthSign * 6f); break;
            }

            // Inswinging and outswinging bend the delivery towards or away from goal.
            float swing = delivery == 0 ? -1.8f : delivery == 1 ? 1.8f : 0f;
            aim.X += position.X < Pitch.HalfWidth ? swing : -swing;

            if (team.Tactics.IsOn(Tactic.CornerNearPostFlick))
            {
                aim = goal + new Vec2(position.X < Pitch.HalfWidth ? -5f : 5f, depthSign * 4f);
            }

            MatchPlayer target = BestAerialTarget(team, aim);
            float accuracy = taker == null ? 0.5f : MathX.Remap(taker.Crossing, 1f, 20f, 0.35f, 0.9f);
            Vec2 scatter = engine.RandomUnit() * (1f - accuracy) * engine.Random.Range(1.5f, 5f);

            engine.KickBall(taker, aim + scatter, 17f, 7f, target);
            taker.Action = PlayerAction.Cross;
            taker.ActionTimer = 0.4f;
        }

        /// <summary>
        /// Sends attackers into the box and organises the defence according to whether the
        /// defending manager set zonal or man marking.
        /// </summary>
        private static void LoadBox(MatchEngine engine, MatchTeam attacking, MatchTeam defending,
            int bodies, MatchPlayer taker)
        {
            Vec2 goal = attacking.AttackingGoal;
            float depthSign = attacking.AttackingPositiveY ? -1f : 1f;

            int placed = 0;
            for (int slot = 0; slot < Formation.SlotCount && placed < bodies; slot++)
            {
                MatchPlayer p = attacking.OnPitch[slot];
                if (p == null || !p.OnPitch || p == taker || p.IsGoalkeeper) continue;

                // Tallest and most dangerous go nearest the six-yard box.
                float spread = (placed - bodies * 0.5f) * 3.4f;
                p.Pos = goal + new Vec2(spread, depthSign * (4.5f + placed * 1.3f));
                p.Target = p.Pos;
                placed++;
            }

            // Keeper joins for a late corner if instructed and the game demands it.
            if (attacking.Tactics.IsOn(Tactic.GoalkeeperJoinsCorners)
                && engine.Clock > 85f * 60f
                && attacking.Score < engine.Opponent(attacking).Score)
            {
                MatchPlayer keeper = attacking.Goalkeeper;
                if (keeper != null)
                {
                    keeper.Pos = goal + new Vec2(0f, depthSign * 6f);
                    keeper.Target = keeper.Pos;
                }
            }

            bool zonal = defending.Tactics.IsOn(Tactic.DefendCornersZonally);
            int defenders = 0;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer d = defending.OnPitch[slot];
                if (d == null || !d.OnPitch || d.IsGoalkeeper) continue;

                // Men left upfield, as instructed.
                int leaveUp = defending.Tactics.Get(Tactic.LeaveMenUpstairs);
                if (Positions.BandOf(d.Position) == 3 && defenders >= 8 - leaveUp) continue;

                if (zonal)
                {
                    float spread = (defenders - 4f) * 2.6f;
                    d.Pos = goal + new Vec2(spread, depthSign * (3.2f + (defenders % 3) * 1.8f));
                }
                else
                {
                    MatchPlayer mark = attacking.OnPitch[defenders % Formation.SlotCount];
                    d.Pos = mark != null && mark.OnPitch
                        ? mark.Pos + new Vec2(0.6f, depthSign * -0.8f)
                        : goal + new Vec2((defenders - 4f) * 2.6f, depthSign * 4f);
                }

                d.Target = d.Pos;
                defenders++;
            }
        }

        public static void TakePenalty(MatchEngine engine, int side, Vec2 spot)
        {
            MatchTeam team = engine.TeamOf(side);
            MatchTeam opponent = engine.Opponent(team);
            MatchPlayer taker = PickPenaltyTaker(team);
            MatchPlayer keeper = opponent.Goalkeeper;

            if (taker == null) return;

            taker.Pos = spot + PlayerBrain.AdvanceDirection(team) * -1.5f;
            engine.GiveBallTo(taker);

            taker.Shots++;
            taker.ExpectedGoals += 0.78f;
            team.Stats.Shots++;
            team.Stats.ExpectedGoals += 0.78f;
            team.Stats.BigChances++;

            // Penalties are mostly about the taker's nerve.
            float scoreChance = MathX.Clamp01(
                MathX.Remap(taker.Composure * 0.4f + 0.6f * TakerPenaltySkill(taker), 1f, 20f, 0.55f, 0.92f));

            if (keeper != null)
            {
                scoreChance -= MathX.Remap(keeper.Reflexes * 0.6f + keeper.OneOnOnes * 0.4f,
                    1f, 20f, 0.02f, 0.16f);
            }

            engine.ClearPossession();
            taker.Action = PlayerAction.Shoot;
            taker.ActionTimer = 0.5f;

            Vec2 goal = team.AttackingGoal;

            if (engine.Random.Chance(MathX.Clamp01(scoreChance)))
            {
                taker.ShotsOnTarget++;
                team.Stats.ShotsOnTarget++;
                Vec2 into = goal + new Vec2(engine.Random.Range(-2.8f, 2.8f),
                    PlayerBrain.AdvanceDirection(team).Y * 2.5f);
                engine.KickBall(taker, into, 26f, 0.6f, null);
            }
            else if (keeper != null && engine.Random.Chance(0.55f))
            {
                keeper.Saves++;
                opponent.Stats.Saves++;
                keeper.Action = PlayerAction.Dive;
                keeper.ActionTimer = 0.8f;
                team.Stats.BigChancesMissed++;
                engine.Emit(MatchEventKind.Save, opponent.Side, keeper.PlayerId, keeper.Pos);
                engine.KickBall(keeper, keeper.Pos + engine.RandomUnit() * 8f, 7f, 1f, null);
            }
            else
            {
                team.Stats.BigChancesMissed++;
                Vec2 miss = goal + new Vec2(engine.Random.Range(-6f, 6f), 0f);
                engine.KickBall(taker, miss, 25f, engine.Random.Range(2f, 5f), null);
            }
        }

        private static float TakerPenaltySkill(MatchPlayer p)
        {
            return p.Finishing * 0.6f + p.Technique * 0.4f;
        }

        // ---- selection helpers -------------------------------------------------

        private static MatchPlayer PickCornerTaker(MatchTeam team)
        {
            if (team.Tactics.CornerTaker >= 0)
            {
                MatchPlayer designated = team.FindByPlayerId(team.Tactics.CornerTaker);
                if (designated != null && designated.OnPitch) return designated;
            }

            MatchPlayer best = null;
            float bestScore = -1f;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                float score = p.Crossing * 0.7f + p.Technique * 0.3f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        private static MatchPlayer PickPenaltyTaker(MatchTeam team)
        {
            int mode = team.Tactics.Get(Tactic.PenaltyTakerChoice);

            if (mode == 2 && team.Tactics.PenaltyTaker >= 0)
            {
                MatchPlayer designated = team.FindByPlayerId(team.Tactics.PenaltyTaker);
                if (designated != null && designated.OnPitch) return designated;
            }

            MatchPlayer best = null;
            float bestScore = -1f;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;

                float score = mode == 1
                    ? p.Composure * 0.7f + p.Finishing * 0.3f
                    : p.Finishing * 0.8f + p.Technique * 0.2f;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        private static MatchPlayer NearestOutfield(MatchTeam team, Vec2 position)
        {
            MatchPlayer best = null;
            float bestDistance = float.MaxValue;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                float distance = Vec2.SqrDistance(p.Pos, position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = p;
                }
            }
            return best;
        }

        private static MatchPlayer NearestTeammate(MatchTeam team, Vec2 position, MatchPlayer exclude)
        {
            MatchPlayer best = null;
            float bestDistance = float.MaxValue;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p == exclude) continue;
                float distance = Vec2.SqrDistance(p.Pos, position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = p;
                }
            }
            return best;
        }

        private static MatchPlayer NearestDefender(MatchTeam team, MatchPlayer from)
        {
            MatchPlayer best = null;
            float bestDistance = float.MaxValue;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                if (Positions.BandOf(p.Position) != 1) continue;
                float distance = Vec2.SqrDistance(p.Pos, from.Pos);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = p;
                }
            }
            return best;
        }

        private static MatchPlayer MostAdvanced(MatchTeam team, MatchPlayer exclude)
        {
            MatchPlayer best = null;
            float bestAdvance = float.MinValue;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p == exclude) continue;
                float advance = PlayerBrain.AdvancedY(team, p.Pos);
                if (advance > bestAdvance)
                {
                    bestAdvance = advance;
                    best = p;
                }
            }
            return best;
        }

        private static MatchPlayer BestAerialTarget(MatchTeam team, Vec2 aim)
        {
            MatchPlayer best = null;
            float bestScore = float.MinValue;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;

                float distance = Vec2.Distance(p.Pos, aim);
                if (distance > 12f) continue;

                float score = p.Heading * 0.5f + p.Jumping * 0.3f + p.Strength * 0.2f - distance;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }
    }
}
