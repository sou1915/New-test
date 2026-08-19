using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    public enum DecisionKind : byte
    {
        Pass = 0,
        ThroughBall = 1,
        Cross = 2,
        Shoot = 3,
        Dribble = 4,
        Clear = 5,
        HoldUp = 6,
        BackPass = 7,
        LongPass = 8
    }

    public struct BrainDecision
    {
        public DecisionKind Kind;
        public MatchPlayer Target;
        public Vec2 Point;
        public float Quality;
    }

    /// <summary>
    /// Decides what the player on the ball does.
    ///
    /// Options are scored rather than scripted: every candidate action gets a value built from the
    /// player's attributes, the space available, the state of the game and — critically — the
    /// manager's instructions. Turning "Shoot On Sight" up does not add a shooting animation, it
    /// raises the score of the shoot option so that shooting wins more evaluations. That is what
    /// makes an instruction change visible without any of this code special-casing it.
    /// </summary>
    public sealed class PlayerBrain
    {
        private readonly MatchEngine _engine;
        private readonly Rng _rng;

        private const int MaxCandidates = 10;
        private readonly MatchPlayer[] _candidates = new MatchPlayer[MaxCandidates];
        private readonly float[] _candidateScores = new float[MaxCandidates];
        private readonly DecisionKind[] _candidateKinds = new DecisionKind[MaxCandidates];

        public PlayerBrain(MatchEngine engine, Rng rng)
        {
            _engine = engine;
            _rng = rng;
        }

        public BrainDecision Decide(MatchPlayer carrier, MatchTeam team)
        {
            TacticalModel model = team.Model;
            MatchTeam opponent = _engine.Opponent(team);

            float pressure = _engine.PressureOn(carrier);
            Vec2 goal = team.AttackingGoal;
            float distanceToGoal = Vec2.Distance(carrier.Pos, goal);
            bool inFinalThird = AdvancedY(team, carrier.Pos) > Pitch.Length * 0.66f;
            bool inOwnThird = AdvancedY(team, carrier.Pos) < Pitch.Length * 0.33f;

            BrainDecision best = new BrainDecision();
            best.Kind = DecisionKind.HoldUp;
            best.Quality = 0.05f;

            // Composure and decision-making set how much noise is applied to every evaluation, so
            // a poor decision-maker under pressure genuinely picks the wrong option more often.
            float noise = MathX.Remap(carrier.Decisions, 1f, 20f, 0.55f, 0.14f)
                          * (1f + MathX.Clamp01(pressure) * 0.6f);

            // ---- clearance under duress
            if (inOwnThird && pressure > 1.5f)
            {
                float clearScore = MathX.Remap(pressure, 1.5f, 3.5f, 0.35f, 0.95f);
                clearScore *= model.PlayOutOfDefence ? 0.45f : 1f;
                clearScore *= MathX.Remap(carrier.Composure, 1f, 20f, 1.2f, 0.65f);
                Consider(ref best, DecisionKind.Clear, null, goal, clearScore, noise);
            }

            // ---- shooting
            if (distanceToGoal < model.ShootDistanceThreshold + 8f)
            {
                float shootScore = EvaluateShot(carrier, team, opponent, distanceToGoal, pressure);
                Consider(ref best, DecisionKind.Shoot, null, goal, shootScore, noise);
            }

            // ---- dribbling
            {
                float dribbleScore = EvaluateDribble(carrier, team, opponent, pressure);
                Vec2 forward = AdvanceDirection(team);
                Consider(ref best, DecisionKind.Dribble, null, carrier.Pos + forward * 6f, dribbleScore, noise);
            }

            // ---- crossing
            if (inFinalThird && IsWide(carrier.Pos))
            {
                float crossScore = EvaluateCross(carrier, team, pressure);
                Consider(ref best, DecisionKind.Cross, null, CrossTarget(team, model), crossScore, noise);
            }
            else if (model.EarlyCrosses && IsWide(carrier.Pos)
                     && AdvancedY(team, carrier.Pos) > Pitch.Length * 0.5f)
            {
                float crossScore = EvaluateCross(carrier, team, pressure) * 0.8f;
                Consider(ref best, DecisionKind.Cross, null, CrossTarget(team, model), crossScore, noise);
            }

            // ---- passing options
            int count = GatherPassOptions(carrier, team, opponent, model);
            for (int i = 0; i < count; i++)
            {
                Consider(ref best, _candidateKinds[i], _candidates[i], _candidates[i].Pos,
                    _candidateScores[i], noise);
            }

            return best;
        }

        private void Consider(ref BrainDecision best, DecisionKind kind, MatchPlayer target,
            Vec2 point, float score, float noise)
        {
            if (score <= 0f) return;
            float jittered = score * (1f + _rng.Gaussian(0f, noise));
            if (jittered <= best.Quality) return;

            best.Kind = kind;
            best.Target = target;
            best.Point = point;
            best.Quality = jittered;
        }

        // ---- individual option evaluation -------------------------------------

        private float EvaluateShot(MatchPlayer carrier, MatchTeam team, MatchTeam opponent,
            float distance, float pressure)
        {
            float xg = ExpectedGoals.Estimate(_engine, carrier, team, opponent, distance);
            if (xg <= 0.0005f) return 0f;

            // A long-range effort is worth attempting in proportion to the shooter's long shots.
            float rangeSkill = distance > 20f
                ? MathX.Remap(carrier.LongShots, 1f, 20f, 0.25f, 1.35f)
                : MathX.Remap(carrier.Finishing, 1f, 20f, 0.55f, 1.25f);

            float appetite = team.Model.SlotShoot[MathX.Clamp(carrier.Slot, 0, Formation.SlotCount - 1)];
            if (carrier.Slot < 0) appetite = team.Model.ShootAppetite;

            float score = xg * 4.2f * rangeSkill * MathX.Max(0.15f, appetite);

            // Under pressure a shot is harder but also sometimes the only option left.
            score *= MathX.Remap(pressure, 0f, 3f, 1.05f, 0.6f);

            if (team.Model.WorkBallIntoBox && distance > 16f) score *= 0.35f;
            if (carrier.HasTrait(Trait.Individualist)) score *= 1.2f;

            return score;
        }

        private float EvaluateDribble(MatchPlayer carrier, MatchTeam team, MatchTeam opponent, float pressure)
        {
            int slot = MathX.Clamp(carrier.Slot, 0, Formation.SlotCount - 1);
            float appetite = carrier.Slot >= 0 ? team.Model.SlotDribble[slot] : 1f;

            float skill = MathX.Remap(carrier.Dribbling * 0.6f + carrier.Agility * 0.2f
                                      + carrier.Balance * 0.2f, 1f, 20f, 0.2f, 1.5f);

            // Space in front is what actually makes a dribble sensible.
            Vec2 forward = AdvanceDirection(team);
            Vec2 probe = carrier.Pos + forward * 7f;
            float congestion = OpponentsNear(opponent, probe, 7f);
            float space = MathX.Remap(congestion, 0f, 3f, 1.3f, 0.15f);

            float score = 0.55f * skill * space * MathX.Max(0.1f, appetite)
                          * team.Model.DribbleAppetite;

            score *= MathX.Remap(pressure, 0f, 3f, 1.1f, 0.45f);
            if (carrier.HasTrait(Trait.Individualist)) score *= 1.25f;
            if (carrier.IsGoalkeeper) score *= 0.05f;

            return score;
        }

        private float EvaluateCross(MatchPlayer carrier, MatchTeam team, float pressure)
        {
            int slot = MathX.Clamp(carrier.Slot, 0, Formation.SlotCount - 1);
            float appetite = carrier.Slot >= 0 ? team.Model.SlotCross[slot] : 1f;

            float skill = MathX.Remap(carrier.Crossing, 1f, 20f, 0.3f, 1.4f);

            // A cross is only worth playing if there is somebody to aim at.
            int targets = 0;
            Vec2 box = team.AttackingGoal;
            for (int s = 0; s < Formation.SlotCount; s++)
            {
                MatchPlayer mate = team.OnPitch[s];
                if (mate == null || !mate.OnPitch || mate == carrier) continue;
                if (Vec2.Distance(mate.Pos, box) < 18f) targets++;
            }

            if (targets == 0) return 0f;

            float score = team.Model.CrossChance * 2.4f * skill * MathX.Max(0.1f, appetite);
            score *= MathX.Remap(targets, 1f, 4f, 0.75f, 1.35f);
            score *= MathX.Remap(pressure, 0f, 3f, 1.05f, 0.65f);
            return score;
        }

        /// <summary>
        /// Builds the list of passing options. Each teammate is scored on how much the pass
        /// progresses the attack, how likely it is to arrive, and how well it matches the manager's
        /// channel and directness instructions.
        /// </summary>
        private int GatherPassOptions(MatchPlayer carrier, MatchTeam team, MatchTeam opponent,
            TacticalModel model)
        {
            int count = 0;
            float carrierAdvance = AdvancedY(team, carrier.Pos);
            float offsideLine = _engine.OffsideLineFor(team);

            for (int slot = 0; slot < Formation.SlotCount && count < MaxCandidates; slot++)
            {
                MatchPlayer mate = team.OnPitch[slot];
                if (mate == null || !mate.OnPitch || mate == carrier) continue;

                float distance = Vec2.Distance(carrier.Pos, mate.Pos);
                if (distance < 2f) continue;

                // Beyond what this player can actually hit, the pass is not an option.
                float maxRange = 14f + carrier.Passing * 2.6f + carrier.Technique * 0.7f;
                if (distance > maxRange) continue;

                bool ahead = AdvancedY(team, mate.Pos) > carrierAdvance;
                bool wouldBeOffside = IsBeyondOffside(team, mate.Pos, offsideLine);

                // How well the pass length matches the instructed directness.
                float lengthFit = MathX.Exp(-MathX.Abs(distance - model.PassLengthMean)
                                            / MathX.Max(4f, model.PassLengthSpread));

                float openness = MathX.Remap(_engine.PressureOn(mate), 0f, 3f, 1.25f, 0.25f);
                float progression = MathX.Remap(AdvancedY(team, mate.Pos) - carrierAdvance,
                    -20f, 30f, 0.45f, 1.5f);

                float channel = ChannelWeight(team, model, mate.Pos);
                float risk = InterceptionRisk(carrier, mate, opponent);
                float safety = MathX.Remap(risk, 0f, 1f, 1.3f, 0.1f);

                // A risky-passing instruction trades safety for progression.
                float riskTolerance = MathX.Lerp(0.35f, 1.5f, model.PassRiskAppetite);
                float score = lengthFit * openness * progression * channel
                              * MathX.Lerp(safety, 1f, model.PassRiskAppetite * 0.6f);

                score *= MathX.Remap(carrier.Passing * 0.6f + carrier.Vision * 0.4f, 1f, 20f, 0.55f, 1.35f);
                score *= riskTolerance * 0.9f;

                // Keeping the ball is explicitly valued when possession focus is high.
                if (!ahead) score *= MathX.Lerp(0.7f, 1.25f, model.PossessionPriority);

                DecisionKind kind = DecisionKind.Pass;

                if (distance > 30f)
                {
                    kind = DecisionKind.LongPass;
                    score *= MathX.Remap(carrier.Passing, 1f, 20f, 0.4f, 1.2f);
                    score *= 0.6f + model.SwitchPlayChance * 3f;
                }
                else if (ahead && wouldBeOffside)
                {
                    // A pass into an offside position is only sensible as a timed through ball.
                    kind = DecisionKind.ThroughBall;
                    int mateSlot = MathX.Clamp(mate.Slot, 0, Formation.SlotCount - 1);
                    float runner = model.SlotRunBeyond[mateSlot];
                    score *= model.ThroughBallChance * 3.2f * MathX.Max(0.2f, runner);
                    score *= MathX.Remap(carrier.Vision, 1f, 20f, 0.35f, 1.5f);
                }
                else if (!ahead && AdvancedY(team, mate.Pos) < carrierAdvance - 12f)
                {
                    kind = DecisionKind.BackPass;
                    score *= MathX.Lerp(0.55f, 1.15f, model.PossessionPriority);
                }

                if (mate.IsGoalkeeper)
                {
                    // Playing back to the keeper is a retention move, and only when told to.
                    score *= model.PlayOutOfDefence ? 0.8f : 0.35f;
                    score *= MathX.Lerp(0.4f, 1.2f, model.KeeperShortDistribution);
                }

                _candidates[count] = mate;
                _candidateScores[count] = score;
                _candidateKinds[count] = kind;
                count++;
            }

            return count;
        }

        // ---- helpers ----------------------------------------------------------

        /// <summary>Y measured from the team's own goal line, so "advanced" always means forward.</summary>
        public static float AdvancedY(MatchTeam team, Vec2 position)
        {
            return team.AttackingPositiveY ? position.Y : Pitch.Length - position.Y;
        }

        public static Vec2 AdvanceDirection(MatchTeam team)
        {
            return new Vec2(0f, team.AttackingPositiveY ? 1f : -1f);
        }

        private static bool IsWide(Vec2 position)
        {
            float fromCentre = MathX.Abs(position.X - Pitch.HalfWidth);
            return fromCentre > Pitch.Width * 0.28f;
        }

        private static bool IsBeyondOffside(MatchTeam team, Vec2 position, float offsideLine)
        {
            return team.AttackingPositiveY ? position.Y > offsideLine : position.Y < offsideLine;
        }

        /// <summary>Applies the manager's left / centre / right channel bias to a target position.</summary>
        private static float ChannelWeight(MatchTeam team, TacticalModel model, Vec2 position)
        {
            // Channels are expressed from the attacking team's point of view.
            float x = team.AttackingPositiveY ? position.X : Pitch.Width - position.X;
            float third = Pitch.Width / 3f;

            float weight = x < third ? model.LeftChannelWeight
                : x < third * 2f ? model.CentreChannelWeight
                : model.RightChannelWeight;

            // Weights sum to 1 across three channels, so 0.333 is neutral. Rescale around that.
            return 0.55f + weight * 1.35f;
        }

        private float InterceptionRisk(MatchPlayer from, MatchPlayer to, MatchTeam opponent)
        {
            Vec2 line = to.Pos - from.Pos;
            float length = line.Length;
            if (length < 0.1f) return 0f;
            Vec2 direction = line / length;

            float worst = 0f;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer o = opponent.OnPitch[slot];
                if (o == null || !o.OnPitch) continue;

                Vec2 toOpponent = o.Pos - from.Pos;
                float along = Vec2.Dot(toOpponent, direction);
                if (along < 0f || along > length) continue;

                Vec2 closest = from.Pos + direction * along;
                float lateral = Vec2.Distance(o.Pos, closest);

                // Anticipation lets a defender cover more of the passing lane.
                float reach = 1.6f + o.Anticipation * 0.09f + o.Pace * 0.04f;
                if (lateral > reach) continue;

                float risk = MathX.Remap(lateral, 0f, reach, 1f, 0f);
                if (risk > worst) worst = risk;
            }

            return worst;
        }

        private static float OpponentsNear(MatchTeam opponent, Vec2 position, float radius)
        {
            float count = 0f;
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer o = opponent.OnPitch[slot];
                if (o == null || !o.OnPitch) continue;
                float distance = Vec2.Distance(o.Pos, position);
                if (distance < radius) count += MathX.Remap(distance, 0f, radius, 1f, 0f);
            }
            return count;
        }

        private static Vec2 CrossTarget(MatchTeam team, TacticalModel model)
        {
            Vec2 goal = team.AttackingGoal;
            float depth = team.AttackingPositiveY ? -1f : 1f;

            switch (model.CrossTargetMode)
            {
                case 0: return goal + new Vec2(-4.5f, depth * 5.5f);   // near post
                case 1: return goal + new Vec2(4.5f, depth * 7.5f);    // far post
                case 2: return goal + new Vec2(0f, depth * 9f);        // centre
                default: return goal + new Vec2(0f, depth * 7.5f);     // mixed
            }
        }
    }
}
