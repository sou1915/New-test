using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Carries out whatever the brain decided, and works out whether it came off.
    ///
    /// Everything that happens on the ball funnels through here, which keeps the probability model
    /// in one place: a pass's accuracy, a shot's outcome and a tackle's result are all derived from
    /// attributes and context using the same style of calculation.
    /// </summary>
    public sealed class ActionResolver
    {
        private readonly MatchEngine _engine;
        private readonly Rng _rng;

        public ActionResolver(MatchEngine engine, Rng rng)
        {
            _engine = engine;
            _rng = rng;
        }

        public void Execute(MatchPlayer carrier, MatchTeam team, BrainDecision decision)
        {
            switch (decision.Kind)
            {
                case DecisionKind.Shoot: Shoot(carrier, team, decision); break;
                case DecisionKind.Cross: Cross(carrier, team, decision); break;
                case DecisionKind.Dribble: Dribble(carrier, team, decision); break;
                case DecisionKind.Clear: Clear(carrier, team); break;
                case DecisionKind.ThroughBall: Pass(carrier, team, decision, true, false); break;
                case DecisionKind.LongPass: Pass(carrier, team, decision, false, true); break;
                case DecisionKind.Pass:
                case DecisionKind.BackPass: Pass(carrier, team, decision, false, false); break;
                default: HoldUp(carrier); break;
            }
        }

        // ---- passing ----------------------------------------------------------

        private void Pass(MatchPlayer carrier, MatchTeam team, BrainDecision decision,
            bool throughBall, bool longPass)
        {
            MatchPlayer target = decision.Target;
            if (target == null)
            {
                HoldUp(carrier);
                return;
            }

            carrier.Passes++;
            team.Stats.Passes++;

            Vec2 aim = target.Pos;

            if (throughBall)
            {
                // Lead the runner into the space behind rather than at his feet.
                Vec2 run = PlayerBrain.AdvanceDirection(team) * (6f + target.Pace * 0.35f);
                aim = target.Pos + run;
            }
            else
            {
                // Lead a moving target slightly.
                aim = target.Pos + target.Velocity * 0.35f;
            }

            float distance = Vec2.Distance(carrier.Pos, aim);

            // Accuracy: technique and passing against distance, pressure and fatigue.
            float pressure = _engine.PressureOn(carrier);
            float skill = carrier.Passing * 0.6f + carrier.Technique * 0.25f + carrier.Vision * 0.15f;
            float accuracy = MathX.Clamp01(
                MathX.Remap(skill, 1f, 20f, 0.42f, 0.97f)
                - distance * 0.006f
                - pressure * 0.055f
                - MathX.Remap(carrier.Stamina, 100f, 20f, 0f, 0.12f));

            if (throughBall) accuracy *= 0.78f;
            if (longPass) accuracy *= 0.85f;

            // A settled dressing room finds team-mates more reliably. Deliberately a small effect:
            // chemistry should tilt a season, not decide a match.
            accuracy *= MathX.Lerp(0.93f, 1.06f, team.Chemistry);

            // Weaker foot costs accuracy.
            accuracy *= FootPenalty(carrier, aim);

            float error = (1f - accuracy) * _rng.Range(2.5f, 8f);
            Vec2 scatter = _engine.RandomUnit() * error;
            Vec2 finalAim = aim + scatter;

            float speed = MathX.Clamp(distance * 1.35f, 7f, 30f);
            float loft = longPass ? 5.5f : throughBall ? 1.2f : 0.4f;

            _engine.KickBall(carrier, finalAim, speed, loft, target);

            MatchEventKind kind = throughBall ? MatchEventKind.ThroughBall
                : longPass ? MatchEventKind.LongPass : MatchEventKind.Pass;
            _engine.Emit(kind, team.Side, carrier.PlayerId, carrier.Pos);

            carrier.Action = longPass ? PlayerAction.LongPass : PlayerAction.Pass;
            carrier.ActionTimer = 0.3f;

            // A pass that sets up a shooting chance counts as a key pass.
            if (throughBall && Vec2.Distance(finalAim, team.AttackingGoal) < 25f)
            {
                carrier.KeyPasses++;
                carrier.AdjustRating(0.12f);
            }

            CheckOffside(team, target, finalAim);
        }

        private void CheckOffside(MatchTeam team, MatchPlayer receiver, Vec2 aim)
        {
            float line = _engine.OffsideLineFor(team);
            bool beyond = team.AttackingPositiveY ? receiver.Pos.Y > line + 0.5f : receiver.Pos.Y < line - 0.5f;
            if (!beyond) return;

            // Concentration gives the receiver a chance of timing the run correctly.
            float timing = MathX.Remap(receiver.OffTheBall * 0.6f + receiver.Anticipation * 0.4f,
                1f, 20f, 0.75f, 0.2f);
            if (!_rng.Chance(timing)) return;

            receiver.Offsides++;
            team.Stats.Offsides++;
            _engine.Emit(MatchEventKind.Offside, team.Side, receiver.PlayerId, receiver.Pos);

            MatchTeam defending = _engine.Opponent(team);
            _engine.BeginFreeKick(defending.Side, receiver.Pos, false);
        }

        private float FootPenalty(MatchPlayer player, Vec2 aim)
        {
            if (player.PreferredFoot == Foot.Both) return 1f;

            bool aimingLeft = aim.X < player.Pos.X;
            bool wrongFoot = player.PreferredFoot == Foot.Right ? aimingLeft : !aimingLeft;
            if (!wrongFoot) return 1f;

            // Technique softens the weaker-foot penalty.
            return MathX.Remap(player.Technique, 1f, 20f, 0.82f, 0.97f);
        }

        // ---- shooting ---------------------------------------------------------

        private void Shoot(MatchPlayer shooter, MatchTeam team, BrainDecision decision)
        {
            MatchTeam opponent = _engine.Opponent(team);
            Vec2 goal = team.AttackingGoal;
            float distance = Vec2.Distance(shooter.Pos, goal);

            float quality = ExpectedGoals.Estimate(_engine, shooter, team, opponent, distance);
            float conversion = ExpectedGoals.ConversionChance(shooter, quality, distance);

            shooter.Shots++;
            shooter.ExpectedGoals += quality;
            team.Stats.Shots++;
            team.Stats.ExpectedGoals += quality;
            if (ExpectedGoals.IsBigChance(quality)) team.Stats.BigChances++;

            shooter.Action = distance > 18f ? PlayerAction.Shoot : PlayerAction.Shoot;
            shooter.ActionTimer = 0.4f;

            MatchEvent shotEvent = new MatchEvent();
            shotEvent.Kind = MatchEventKind.Shot;
            shotEvent.Side = (byte)team.Side;
            shotEvent.Player = shooter.PlayerId;
            shotEvent.Position = shooter.Pos;
            shotEvent.Value = quality;
            _engine.Emit(shotEvent);

            // Blocked before it ever reaches the keeper?
            float blockChance = MathX.Clamp01(0.10f + CountBlockersInLine(shooter, opponent, goal) * 0.14f);
            if (_rng.Chance(blockChance))
            {
                MatchPlayer blocker = NearestOpponent(shooter, opponent);
                if (blocker != null)
                {
                    blocker.Blocks++;
                    blocker.AdjustRating(0.15f);
                    opponent.Stats.Blocks++;
                }
                team.Stats.ShotsBlocked++;
                DeflectBall(shooter, goal, 0.4f);
                _engine.Emit(MatchEventKind.Block, opponent.Side, blocker != null ? blocker.PlayerId : -1,
                    shooter.Pos);
                return;
            }

            // Accuracy: does it hit the target at all?
            float accuracy = MathX.Clamp01(
                MathX.Remap(shooter.Finishing * 0.5f + shooter.Technique * 0.3f + shooter.Composure * 0.2f,
                    1f, 20f, 0.32f, 0.85f)
                - distance * 0.007f);
            accuracy *= FootPenalty(shooter, goal);

            if (!_rng.Chance(accuracy))
            {
                // Off target.
                Vec2 miss = goal + new Vec2(_rng.Range(-7f, 7f), 0f);
                _engine.KickBall(shooter, miss, 24f, _rng.Range(1.5f, 6f), null);
                return;
            }

            shooter.ShotsOnTarget++;
            team.Stats.ShotsOnTarget++;
            _engine.Emit(MatchEventKind.ShotOnTarget, team.Side, shooter.PlayerId, shooter.Pos);

            MatchPlayer keeper = opponent.Goalkeeper;
            float saveChance = keeper == null ? 0f : SaveChance(keeper, conversion, distance);

            if (keeper != null && _rng.Chance(saveChance))
            {
                keeper.Saves++;
                keeper.AdjustRating(0.22f);
                opponent.Stats.Saves++;
                keeper.Action = PlayerAction.Dive;
                keeper.ActionTimer = 0.7f;
                _engine.Emit(MatchEventKind.Save, opponent.Side, keeper.PlayerId, keeper.Pos);

                if (ExpectedGoals.IsBigChance(quality)) team.Stats.BigChancesMissed++;

                // Parried or held?
                float hold = MathX.Remap(keeper.Handling, 1f, 20f, 0.35f, 0.88f);
                if (_rng.Chance(hold))
                {
                    _engine.GiveBallTo(keeper);
                    keeper.Action = PlayerAction.Catch;
                }
                else
                {
                    // Rebound into a dangerous area.
                    Vec2 rebound = keeper.Pos + _engine.RandomUnit() * _rng.Range(4f, 11f);
                    _engine.KickBall(keeper, rebound, 9f, 0.6f, null);
                    keeper.Action = PlayerAction.Punch;
                }
                return;
            }

            // Past the keeper — but the woodwork is still there.
            if (_rng.Chance(0.06f))
            {
                _engine.Emit(MatchEventKind.Post, team.Side, shooter.PlayerId, shooter.Pos);
                DeflectBall(shooter, goal, 0.8f);
                if (ExpectedGoals.IsBigChance(quality)) team.Stats.BigChancesMissed++;
                return;
            }

            // Goal: send the ball over the line and let boundary handling score it.
            Vec2 into = goal + new Vec2(_rng.Range(-3.2f, 3.2f), PlayerBrain.AdvanceDirection(team).Y * 2.5f);
            _engine.KickBall(shooter, into, 26f, _rng.Range(0f, 1.6f), null);
        }

        private float SaveChance(MatchPlayer keeper, float conversion, float distance)
        {
            float ability = keeper.Reflexes * 0.5f + keeper.Handling * 0.2f
                            + keeper.OneOnOnes * 0.15f + keeper.Positioning * 0.15f;

            float basis = MathX.Remap(ability, 1f, 20f, 0.35f, 0.86f);

            // A better chance is harder to save; distance gives the keeper more time.
            float difficulty = MathX.Clamp01(conversion);
            float save = basis * (1f - difficulty * 0.75f) + MathX.Remap(distance, 6f, 30f, 0f, 0.18f);

            return MathX.Clamp01(save);
        }

        private int CountBlockersInLine(MatchPlayer shooter, MatchTeam opponent, Vec2 goal)
        {
            Vec2 toGoal = goal - shooter.Pos;
            float length = toGoal.Length;
            if (length < 0.1f) return 0;
            Vec2 direction = toGoal / length;

            int blockers = 0;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer o = opponent.OnPitch[slot];
                if (o == null || !o.OnPitch || o.IsGoalkeeper) continue;

                Vec2 toOpponent = o.Pos - shooter.Pos;
                float along = Vec2.Dot(toOpponent, direction);
                if (along < 0.5f || along > MathX.Min(length, 6f)) continue;

                float lateral = Vec2.Distance(o.Pos, shooter.Pos + direction * along);
                if (lateral < 1.4f) blockers++;
            }
            return blockers;
        }

        private void DeflectBall(MatchPlayer from, Vec2 towards, float energy)
        {
            Vec2 direction = (towards - from.Pos).Normalized;
            Vec2 deflected = (direction + _engine.RandomUnit() * 0.8f).Normalized;
            _engine.KickBall(from, from.Pos + deflected * 10f, 8f * (0.5f + energy), 1.5f, null);
        }

        // ---- crossing ---------------------------------------------------------

        private void Cross(MatchPlayer crosser, MatchTeam team, BrainDecision decision)
        {
            crosser.Crosses++;
            crosser.Passes++;
            team.Stats.Crosses++;
            team.Stats.Passes++;

            Vec2 aim = decision.Point;
            float accuracy = MathX.Clamp01(MathX.Remap(crosser.Crossing, 1f, 20f, 0.28f, 0.82f)
                                           - _engine.PressureOn(crosser) * 0.05f);
            accuracy *= FootPenalty(crosser, aim);

            Vec2 scatter = _engine.RandomUnit() * (1f - accuracy) * _rng.Range(3f, 9f);
            Vec2 finalAim = aim + scatter;

            // Find the likeliest target, which is who the ball is actually aimed at.
            MatchPlayer target = NearestTeammate(team, finalAim, crosser);

            float loft = MathX.Lerp(1.5f, 7.5f, team.Model.CrossHeight);
            float distance = Vec2.Distance(crosser.Pos, finalAim);
            _engine.KickBall(crosser, finalAim, MathX.Clamp(distance * 1.3f, 10f, 26f), loft, target);

            _engine.Emit(MatchEventKind.Cross, team.Side, crosser.PlayerId, crosser.Pos);
            crosser.Action = PlayerAction.Cross;
            crosser.ActionTimer = 0.35f;

            if (target != null && Vec2.Distance(target.Pos, finalAim) < 4f)
            {
                team.Stats.CrossesCompleted++;
                crosser.KeyPasses++;
            }
        }

        // ---- dribbling and duels ----------------------------------------------

        private void Dribble(MatchPlayer carrier, MatchTeam team, BrainDecision decision)
        {
            MatchTeam opponent = _engine.Opponent(team);
            MatchPlayer challenger = NearestOpponent(carrier, opponent);

            carrier.Action = PlayerAction.Dribble;
            carrier.TimeOnBall = 0f;

            // Move the target on; the mover will carry the ball there.
            carrier.Target = decision.Point;

            if (challenger == null || Vec2.Distance(challenger.Pos, carrier.Pos) > 2.4f) return;

            // A challenge is happening.
            team.Stats.Dribbles++;
            carrier.Dribbles++;
            opponent.Stats.Tackles++;
            challenger.Tackles++;

            float attack = carrier.Dribbling * 0.4f + carrier.Agility * 0.2f + carrier.Balance * 0.2f
                           + carrier.Strength * 0.1f + carrier.Flair * 0.1f;
            float defend = challenger.Tackling * 0.45f + challenger.Marking * 0.2f
                           + challenger.Anticipation * 0.2f + challenger.Strength * 0.15f;

            defend *= opponent.Model.TackleAggression;

            float attackerWins = MathX.Logistic(attack - defend, 0.22f);

            if (_rng.Chance(attackerWins))
            {
                team.Stats.DribblesCompleted++;
                carrier.AdjustRating(0.10f);
                challenger.AdjustRating(-0.06f);
                _engine.Emit(MatchEventKind.Dribble, team.Side, carrier.PlayerId, carrier.Pos);
                return;
            }

            // Defender got there. Was it clean?
            bool clean = _rng.Chance(MathX.Remap(challenger.Tackling, 1f, 20f, 0.45f, 0.9f)
                                     / MathX.Max(0.6f, opponent.Model.FoulProbabilityScale));

            if (clean)
            {
                challenger.TacklesWon++;
                opponent.Stats.TacklesWon++;
                challenger.AdjustRating(0.12f);
                _engine.Emit(MatchEventKind.Tackle, opponent.Side, challenger.PlayerId, challenger.Pos);
                _engine.GiveBallTo(challenger);
            }
            else
            {
                _engine.Referee.RegisterFoul(_engine, challenger, carrier, carrier.Pos);
            }
        }

        private void Clear(MatchPlayer player, MatchTeam team)
        {
            player.Clearances++;
            team.Stats.Clearances++;
            player.Action = PlayerAction.Clear;
            player.ActionTimer = 0.3f;

            Vec2 forward = PlayerBrain.AdvanceDirection(team);
            Vec2 aim = player.Pos + forward * _rng.Range(28f, 45f)
                       + new Vec2(_rng.Range(-18f, 18f), 0f);

            _engine.KickBall(player, aim, _rng.Range(18f, 26f), _rng.Range(6f, 10f), null);
            _engine.Emit(MatchEventKind.Clearance, team.Side, player.PlayerId, player.Pos);
        }

        private void HoldUp(MatchPlayer player)
        {
            player.Action = PlayerAction.Shield;
            player.TimeOnBall = 0f;
        }

        // ---- lookups ----------------------------------------------------------

        private MatchPlayer NearestOpponent(MatchPlayer player, MatchTeam opponent)
        {
            MatchPlayer best = null;
            float bestDistance = float.MaxValue;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer o = opponent.OnPitch[slot];
                if (o == null || !o.OnPitch) continue;

                float distance = Vec2.SqrDistance(o.Pos, player.Pos);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = o;
                }
            }
            return best;
        }

        private MatchPlayer NearestTeammate(MatchTeam team, Vec2 position, MatchPlayer exclude)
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
    }
}
