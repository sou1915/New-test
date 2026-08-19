using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// The football simulation. Contains no reference to Unity of any kind: it advances a fixed
    /// tick, moves twenty-two players and a ball around a 105x68 rectangle, and emits
    /// <see cref="MatchEvent"/>s. The renderer subscribes to those events and to the player
    /// positions; nothing in here knows a renderer exists.
    ///
    /// That separation is what allows the same code to drive a watched match at 60fps and to
    /// resolve a background fixture in a fraction of a millisecond by stepping it without ever
    /// building a presentation layer.
    /// </summary>
    public sealed class MatchEngine
    {
        /// <summary>Simulation tick. 10Hz is enough for football decisions; rendering interpolates.</summary>
        public const float TickSeconds = 0.1f;

        public const float HalfLengthSeconds = 45f * 60f;

        private readonly WorldDatabase _db;
        private readonly Rng _rng;
        private readonly PlayerBrain _brain;
        private readonly ActionResolver _resolver;

        public readonly MatchTeam Home = new MatchTeam();
        public readonly MatchTeam Away = new MatchTeam();
        public readonly MatchEventQueue Events = new MatchEventQueue(256);
        public readonly RefereeAI Referee;
        public readonly TacticalTimeline Timeline = new TacticalTimeline();

        public MatchPhase Phase { get; private set; }
        public float Clock { get; private set; }
        public int Half { get; private set; }
        public float AddedTime { get; private set; }

        // ---- ball state
        public Vec2 BallPos;
        public Vec2 BallVelocity;
        public float BallHeight;
        public float BallVerticalVelocity;
        public MatchPlayer BallOwner;
        public MatchPlayer LastTouch;
        public MatchPlayer PendingReceiver;
        public MatchPlayer LastPasser;
        public int PossessionSide = -1;

        private float _restartTimer;
        private Vec2 _restartPosition;
        private int _restartSide;
        private MatchPlayer _restartTaker;
        private float _accumulator;
        private float _statsTimer;
        private float _lastModelRefresh;

        private readonly List<MatchPlayer> _scratch = new List<MatchPlayer>(24);

        public bool IsFinished { get { return Phase == MatchPhase.FullTime; } }

        public MatchEngine(WorldDatabase db, ulong seed)
        {
            _db = db;
            _rng = new Rng(seed);
            Referee = new RefereeAI(_rng);
            _brain = new PlayerBrain(this, _rng);
            _resolver = new ActionResolver(this, _rng);
            Timeline.Attach(this);
            Phase = MatchPhase.PreMatch;
        }

        public WorldDatabase Database { get { return _db; } }
        public Rng Random { get { return _rng; } }

        public MatchTeam TeamOf(int side) { return side == 0 ? Home : Away; }

        /// <summary>
        /// Sets a side's dressing-room chemistry. Called by the game layer after Setup; left at the
        /// neutral default when nobody supplies it, so the engine never depends on it existing.
        /// </summary>
        public void SetChemistry(int side, float chemistry)
        {
            TeamOf(side).Chemistry = MathX.Clamp01(chemistry);
        }
        public MatchTeam Opponent(MatchTeam team) { return team.Side == 0 ? Away : Home; }

        // ---- setup ------------------------------------------------------------

        public void Setup(int homeClub, int awayClub, TeamTactics homeTactics, TeamTactics awayTactics)
        {
            ConfigureTeam(Home, 0, homeClub, homeTactics, true);
            ConfigureTeam(Away, 1, awayClub, awayTactics, false);

            Referee.AssignForMatch(_db, homeClub, awayClub);

            Home.ResetForMatch();
            Away.ResetForMatch();
            Events.Clear();
            Timeline.Clear();

            Clock = 0f;
            Half = 1;
            AddedTime = 0f;
            Phase = MatchPhase.KickOff;
            _accumulator = 0f;
            _statsTimer = 0f;

            Home.RefreshModel(0, 0);
            Away.RefreshModel(0, 0);

            PlaceForKickOff(0);
        }

        private void ConfigureTeam(MatchTeam team, int side, int club, TeamTactics tactics, bool attackingPositiveY)
        {
            team.Side = side;
            team.ClubId = club;
            team.Name = _db.ClubName(club);
            team.Tactics = tactics;
            team.AttackingPositiveY = attackingPositiveY;
            team.Squad.Clear();

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                team.OnPitch[slot] = null;
                int playerId = tactics.Selection[slot];
                if (playerId < 0) continue;

                MatchPlayer p = new MatchPlayer();
                p.LoadFrom(_db.Players, playerId);
                p.Side = side;
                p.Slot = slot;
                p.Position = tactics.PositionAt(slot);
                p.Role = tactics.SlotRole[slot];
                p.Duty = (Duty)tactics.SlotDuty[slot];
                p.IsGoalkeeper = p.Position == Position.GK;
                p.OnPitch = true;

                team.OnPitch[slot] = p;
                team.Squad.Add(p);
            }

            for (int i = 0; i < tactics.BenchCount; i++)
            {
                int playerId = tactics.Bench[i];
                if (playerId < 0) continue;

                MatchPlayer p = new MatchPlayer();
                p.LoadFrom(_db.Players, playerId);
                p.Side = side;
                p.Slot = -1;
                p.Position = _db.Players.BestPosition(playerId);
                p.Role = Roles.DefaultFor(p.Position);
                p.Duty = Roles.DefaultDutyFor(p.Position);
                p.IsGoalkeeper = p.Position == Position.GK;
                p.OnPitch = false;
                team.Squad.Add(p);
            }
        }

        // ---- main loop --------------------------------------------------------

        /// <summary>
        /// Advances the match by <paramref name="deltaSeconds"/> of match time. The caller decides
        /// how much that is: the live view passes real time multiplied by the speed setting, a
        /// background simulation passes large chunks at once.
        /// </summary>
        public void Advance(float deltaSeconds)
        {
            if (Phase == MatchPhase.FullTime || Phase == MatchPhase.PreMatch) return;

            _accumulator += deltaSeconds;
            int guard = 0;

            while (_accumulator >= TickSeconds && guard++ < 20000)
            {
                _accumulator -= TickSeconds;
                Tick();
                if (Phase == MatchPhase.FullTime) break;
            }
        }

        private void Tick()
        {
            if (Phase == MatchPhase.HalfTime) return;

            Clock += TickSeconds;

            UpdateTeamPhase(Home);
            UpdateTeamPhase(Away);

            UpdatePositioning(Home);
            UpdatePositioning(Away);

            MovePlayers(Home);
            MovePlayers(Away);

            UpdateBall();

            if (Phase == MatchPhase.InPlay)
            {
                ResolvePossession();
                UpdateOnBallDecision();
                CheckBoundaries();
                Referee.Update(this, TickSeconds);
            }
            else
            {
                UpdateRestart();
            }

            AccumulateStats();
            CheckPeriodEnd();
            RefreshModelsIfNeeded();
        }

        private void UpdateTeamPhase(MatchTeam team)
        {
            bool hasBall = PossessionSide == team.Side;

            if (hasBall)
            {
                team.TimeSinceLoss = 999f;
                if (team.CounterAttackTimer > 0f) team.CounterAttackTimer -= TickSeconds;
            }
            else
            {
                if (team.TimeSinceLoss < 900f) team.TimeSinceLoss += TickSeconds;
            }
        }

        /// <summary>
        /// Marks the moment possession changes hands, which is what opens the counter-attack and
        /// counter-press windows. Both are tactical settings, and both are visible on the pitch.
        /// </summary>
        private void ChangePossession(MatchPlayer newOwner)
        {
            if (newOwner == null) return;

            int previous = PossessionSide;
            PossessionSide = newOwner.Side;

            if (previous >= 0 && previous != PossessionSide)
            {
                MatchTeam winners = TeamOf(PossessionSide);
                MatchTeam losers = TeamOf(previous);

                losers.TimeSinceLoss = 0f;

                if (_rng.Chance(winners.Model.CounterAttackChance))
                {
                    // A counter lasts a few seconds: long enough to change how everyone moves.
                    winners.CounterAttackTimer = 4f + winners.Model.CounterDirectness * 5f;
                }

                Emit(MatchEventKind.PossessionLost, losers.Side, -1, BallPos);
            }
        }

        // ---- off-ball positioning ---------------------------------------------

        /// <summary>
        /// Where every player wants to be this tick.
        ///
        /// This is the heart of "tactics must be visible". A player's target is his formation slot,
        /// shifted by the team's current defensive line, compressed by compactness, slid sideways
        /// towards the ball, then overridden by a pressing or marking assignment. Change the
        /// defensive line on the tactics screen and the back four physically moves within a tick.
        /// </summary>
        private void UpdatePositioning(MatchTeam team)
        {
            TacticalModel model = team.Model;
            MatchTeam opponent = Opponent(team);
            bool inPossession = PossessionSide == team.Side;

            // Ball position expressed in this team's tactical space (Y measured from own goal).
            float ballOwnY = team.AttackingPositiveY ? BallPos.Y : Pitch.Length - BallPos.Y;
            float ballOwnX = team.AttackingPositiveY ? BallPos.X : Pitch.Width - BallPos.X;

            // The line the whole block hangs off. It rises as the ball advances and drops as it
            // retreats, around the tactical setting the manager chose.
            float lineY = model.DefensiveLineY + (ballOwnY - 50f) * 0.30f;
            if (inPossession) lineY += 6f;
            if (team.CounterAttackTimer > 0f) lineY += 4f * model.CounterDirectness;
            lineY = MathX.Clamp(lineY, 8f, 68f);

            float compression = inPossession ? 1f : model.VerticalCompression;
            float lateralShift = inPossession ? 0.14f : 0.32f;
            lateralShift *= 2f - MathX.Clamp(model.WidthScale, 0.7f, 1.3f);

            // Who is pressing this tick.
            AssignPressers(team, opponent, model);

            float offsideLine = OffsideLineFor(team);

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;

                if (p.IsGoalkeeper)
                {
                    p.Target = GoalkeeperTarget(team, model);
                    continue;
                }

                Vec2 baseT = model.SlotBase[slot];

                // Distance from the tactical defensive line is preserved, then compressed.
                float y = lineY + (baseT.Y - model.DefensiveLineY) * compression;

                // Runs beyond the last man, only when the team is actually attacking.
                if (inPossession && ballOwnY > 45f)
                {
                    y += model.SlotRunBeyond[slot] * 6f;
                    if (team.CounterAttackTimer > 0f) y += model.SlotRunBeyond[slot] * 5f;
                }

                // Dropping off to receive.
                if (inPossession && model.SlotDropDeep[slot] > 0.5f)
                {
                    y -= model.SlotDropDeep[slot] * 5f;
                }

                float x = baseT.X + (ballOwnX - Pitch.HalfWidth) * lateralShift;

                // Shepherding: force the play wide or trap it inside.
                if (!inPossession && model.ForceWideBias != 0f)
                {
                    float toCentre = Pitch.HalfWidth - x;
                    x += toCentre * 0.12f * model.ForceWideBias;
                }

                Vec2 target = team.ToPitch(new Vec2(
                    MathX.Clamp(x, 1.5f, Pitch.Width - 1.5f),
                    MathX.Clamp(y, 2f, Pitch.Length - 2f)));

                // Pressing and marking override the positional target.
                if (p.MarkTarget >= 0)
                {
                    MatchPlayer mark = FindOpponentByIndex(opponent, p.MarkTarget);
                    if (mark != null && mark.OnPitch)
                    {
                        Vec2 goalward = (team.DefendingGoal - mark.Pos).Normalized;
                        float tightness = MathX.Lerp(2.6f, 0.9f, model.MarkingTightness);
                        Vec2 markTarget = mark.Pos + goalward * tightness;
                        target = Vec2.Lerp(target, markTarget, MathX.Clamp01(0.35f + model.MarkingTightness * 0.6f));
                    }
                }

                if (p.Action == PlayerAction.Sprint && BallOwner != null && BallOwner.Side != team.Side)
                {
                    // Pressing assignment set by AssignPressers.
                    target = BallOwner.Pos;
                }

                // Attackers hold the offside line rather than standing offside all game.
                if (inPossession && Positions.BandOf(p.Position) >= 2)
                {
                    target = ClampToOffside(team, target, offsideLine);
                }

                // Positional discipline blends between holding the slot and chasing the action.
                float discipline = MathX.Clamp01(model.SlotDiscipline[slot]);
                if (discipline < 0.95f && BallOwner != null && BallOwner.Side == team.Side)
                {
                    Vec2 towardsBall = Vec2.Lerp(target, BallPos, (1f - discipline) * 0.18f);
                    target = towardsBall;
                }

                p.Target = target;
            }
        }

        /// <summary>
        /// Chooses who closes the ball down. Pressing intensity sets the radius, the trigger and
        /// pressing line gate whether a press is allowed at all, and "hunt the ball" decides
        /// whether one player goes or three.
        /// </summary>
        private void AssignPressers(MatchTeam team, MatchTeam opponent, TacticalModel model)
        {
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p != null && p.Action == PlayerAction.Sprint) p.Action = PlayerAction.Jog;
            }

            if (BallOwner == null || BallOwner.Side == team.Side) return;
            if (BallOwner.IsGoalkeeper && !model.PressGoalkeeper) return;

            float ballOwnY = team.AttackingPositiveY ? BallPos.Y : Pitch.Length - BallPos.Y;
            if (ballOwnY < model.PressLineMinY) return;
            if (_rng.Value() > model.PressingAggression) return;

            // Counter-pressing extends the radius briefly after a loss.
            float radius = model.PressingRadius;
            if (team.TimeSinceLoss <= model.CounterPressWindow && _rng.Chance(model.CounterPressChance))
            {
                radius *= 1.7f;
            }

            _scratch.Clear();
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;

                float effectiveRadius = radius * MathX.Clamp(model.SlotPressMultiplier[slot], 0.2f, 2.5f);
                if (Vec2.Distance(p.Pos, BallPos) <= effectiveRadius) _scratch.Add(p);
            }

            _scratch.Sort(CompareDistanceToBall);

            int pressers = MathX.Min(model.PressingPlayers, _scratch.Count);
            for (int i = 0; i < pressers; i++)
            {
                _scratch[i].Action = PlayerAction.Sprint;
            }
        }

        private int CompareDistanceToBall(MatchPlayer a, MatchPlayer b)
        {
            float da = Vec2.SqrDistance(a.Pos, BallPos);
            float db = Vec2.SqrDistance(b.Pos, BallPos);
            return da.CompareTo(db);
        }

        private Vec2 GoalkeeperTarget(MatchTeam team, TacticalModel model)
        {
            Vec2 goal = team.DefendingGoal;
            Vec2 toBall = BallPos - goal;
            float distance = toBall.Length;

            // The keeper stands on the line between goal and ball, at a depth set by the sweeper
            // keeper setting, and comes further out when the ball is closer.
            float depth = MathX.Min(model.SweeperKeeperDepth, distance * 0.25f);
            depth = MathX.Max(depth, 1.5f);

            Vec2 direction = distance < 0.1f ? new Vec2(0f, team.AttackingPositiveY ? 1f : -1f) : toBall / distance;
            Vec2 target = goal + direction * depth;

            // Never stray beyond the width of the six-yard box while playing normally.
            float maxOffset = Pitch.GoalWidth;
            target.X = MathX.Clamp(target.X, Pitch.HalfWidth - maxOffset, Pitch.HalfWidth + maxOffset);
            return target;
        }

        /// <summary>Pitch-space Y of the offside line for the given attacking team.</summary>
        public float OffsideLineFor(MatchTeam attacking)
        {
            MatchTeam defending = Opponent(attacking);

            // Second-deepest defender, which is the offside line in practice.
            float deepest = attacking.AttackingPositiveY ? float.MinValue : float.MaxValue;
            float second = deepest;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = defending.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;

                float y = p.Pos.Y;
                if (attacking.AttackingPositiveY)
                {
                    if (y > deepest) { second = deepest; deepest = y; }
                    else if (y > second) second = y;
                }
                else
                {
                    if (y < deepest) { second = deepest; deepest = y; }
                    else if (y < second) second = y;
                }
            }

            if (second == float.MinValue || second == float.MaxValue)
            {
                second = attacking.AttackingPositiveY ? Pitch.Length : 0f;
            }

            // The halfway line always counts as onside.
            if (attacking.AttackingPositiveY) return MathX.Max(second, Pitch.HalfLength);
            return MathX.Min(second, Pitch.HalfLength);
        }

        private Vec2 ClampToOffside(MatchTeam team, Vec2 target, float offsideLine)
        {
            float ballY = BallPos.Y;
            if (team.AttackingPositiveY)
            {
                float limit = MathX.Max(offsideLine, ballY);
                if (target.Y > limit) target.Y = limit - 0.4f;
            }
            else
            {
                float limit = MathX.Min(offsideLine, ballY);
                if (target.Y < limit) target.Y = limit + 0.4f;
            }
            return target;
        }

        private MatchPlayer FindOpponentByIndex(MatchTeam opponent, int slot)
        {
            if (slot < 0 || slot >= Formation.SlotCount) return null;
            return opponent.OnPitch[slot];
        }

        // ---- movement ---------------------------------------------------------

        private void MovePlayers(MatchTeam team)
        {
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;

                Vec2 toTarget = p.Target - p.Pos;
                float distance = toTarget.Length;

                float desiredSpeed;
                if (distance < 0.4f) desiredSpeed = 0f;
                else if (p.Action == PlayerAction.Sprint) desiredSpeed = p.TopSpeed;
                else if (distance > 12f) desiredSpeed = p.TopSpeed * 0.82f;
                else if (distance > 4f) desiredSpeed = p.TopSpeed * 0.55f;
                else desiredSpeed = p.TopSpeed * 0.30f;

                // The ball carrier moves at dribbling speed, not sprinting speed.
                if (BallOwner == p) desiredSpeed = MathX.Min(desiredSpeed, p.TopSpeed * 0.72f);

                Vec2 desiredVelocity = distance < 0.001f ? Vec2.Zero : (toTarget / distance) * desiredSpeed;
                Vec2 change = desiredVelocity - p.Velocity;
                float maxChange = p.AccelerationRate * TickSeconds;
                p.Velocity += Vec2.ClampLength(change, maxChange);

                Vec2 step = p.Velocity * TickSeconds;
                p.Pos += step;
                p.Pos.X = MathX.Clamp(p.Pos.X, -1.5f, Pitch.Width + 1.5f);
                p.Pos.Y = MathX.Clamp(p.Pos.Y, -2f, Pitch.Length + 2f);

                float moved = step.Length;
                p.DistanceCovered += moved;
                team.Stats.DistanceCovered += moved;

                if (p.Velocity.SqrLength > 0.05f)
                {
                    p.Facing = MathX.Atan2(p.Velocity.Y, p.Velocity.X);
                }

                DrainStamina(team, p, moved);
                UpdateActionState(p, desiredSpeed);
                p.MinutesPlayed += TickSeconds / 60f;
            }
        }

        /// <summary>
        /// Stamina is where pressing gets paid for. A very high press multiplies the drain by
        /// roughly two, which is why a team that presses for ninety minutes visibly stops doing it
        /// after seventy.
        /// </summary>
        private void DrainStamina(MatchTeam team, MatchPlayer p, float metresMoved)
        {
            float efficiency = 0.55f + p.StaminaAttr * 0.0225f;
            float drain = metresMoved * 0.0135f / efficiency;
            drain *= team.Model.StaminaDrainMultiplier;
            if (p.Action == PlayerAction.Sprint) drain *= 1.35f;

            p.Stamina = MathX.Max(0f, p.Stamina - drain);
        }

        private void UpdateActionState(MatchPlayer p, float speed)
        {
            if (p.ActionTimer > 0f)
            {
                p.ActionTimer -= TickSeconds;
                return;
            }

            if (BallOwner == p)
            {
                p.Action = PlayerAction.Dribble;
            }
            else if (p.Action != PlayerAction.Sprint)
            {
                if (speed < 0.5f) p.Action = PlayerAction.Idle;
                else if (speed < p.TopSpeed * 0.35f) p.Action = PlayerAction.Walk;
                else p.Action = PlayerAction.Jog;
            }
        }

        // ---- ball -------------------------------------------------------------

        private void UpdateBall()
        {
            if (BallOwner != null && BallOwner.OnPitch)
            {
                // Ball sits just in front of the carrier's feet.
                Vec2 ahead = new Vec2(MathX.Cos(BallOwner.Facing), MathX.Sin(BallOwner.Facing));
                BallPos = BallOwner.Pos + ahead * 0.75f;
                BallVelocity = BallOwner.Velocity;
                BallHeight = 0.11f;
                BallVerticalVelocity = 0f;
                BallOwner.TimeOnBall += TickSeconds;
                return;
            }

            BallPos += BallVelocity * TickSeconds;

            if (BallHeight > 0.12f)
            {
                BallVerticalVelocity -= 9.81f * TickSeconds;
                BallHeight += BallVerticalVelocity * TickSeconds;

                if (BallHeight <= 0.11f)
                {
                    BallHeight = 0.11f;
                    // Bounce, losing most of the vertical energy and a little of the horizontal.
                    if (BallVerticalVelocity < -1.2f)
                    {
                        BallVerticalVelocity = -BallVerticalVelocity * 0.42f;
                        BallVelocity = BallVelocity * 0.78f;
                    }
                    else
                    {
                        BallVerticalVelocity = 0f;
                    }
                }

                // Air drag.
                BallVelocity = BallVelocity * (1f - 0.28f * TickSeconds);
            }
            else
            {
                // Rolling friction.
                BallVelocity = BallVelocity * (1f - 1.15f * TickSeconds);
                if (BallVelocity.SqrLength < 0.02f) BallVelocity = Vec2.Zero;
            }
        }

        /// <summary>Decides who, if anyone, gains control of a loose ball this tick.</summary>
        private void ResolvePossession()
        {
            if (BallOwner != null) return;
            if (BallHeight > 2.6f) return;

            MatchPlayer best = null;
            float bestScore = float.MaxValue;

            for (int side = 0; side < 2; side++)
            {
                MatchTeam team = TeamOf(side);
                for (int slot = 0; slot < Formation.SlotCount; slot++)
                {
                    MatchPlayer p = team.OnPitch[slot];
                    if (p == null || !p.OnPitch) continue;

                    float distance = Vec2.Distance(p.Pos, BallPos);
                    float reach = 1.1f + p.FirstTouch * 0.035f;
                    if (p.IsGoalkeeper && BallHeight < 2.4f) reach += 0.9f;
                    if (distance > reach) continue;

                    // The intended receiver of a pass gets a meaningful head start, and a defender
                    // reading the play can still get there first.
                    float score = distance;
                    if (p == PendingReceiver) score -= 0.55f;
                    if (p == LastTouch) score += 0.35f;
                    score -= p.Anticipation * 0.012f;

                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = p;
                    }
                }
            }

            if (best == null) return;

            // Controlling a moving ball is not automatic.
            float ballSpeed = BallVelocity.Length;
            float control = MathX.Clamp01(0.42f + best.FirstTouch * 0.035f + best.Technique * 0.012f
                                          - ballSpeed * 0.022f - BallHeight * 0.06f);
            if (best == PendingReceiver) control += 0.18f;

            if (!_rng.Chance(control))
            {
                // Bad touch: the ball squirts away and stays live.
                BallVelocity = BallVelocity * 0.55f + RandomUnit() * _rng.Range(1.5f, 3.5f);
                LastTouch = best;
                return;
            }

            bool interception = PossessionSide >= 0 && PossessionSide != best.Side;

            BallOwner = best;
            best.TimeOnBall = 0f;
            LastTouch = best;

            if (interception)
            {
                best.Interceptions++;
                TeamOf(best.Side).Stats.Interceptions++;
                best.AdjustRating(0.08f);
                Emit(MatchEventKind.Interception, best.Side, best.PlayerId, BallPos);
            }
            else if (PendingReceiver == best && LastPasser != null && LastPasser.Side == best.Side)
            {
                LastPasser.PassesCompleted++;
                TeamOf(LastPasser.Side).Stats.PassesCompleted++;
            }

            PendingReceiver = null;
            ChangePossession(best);
        }

        private void UpdateOnBallDecision()
        {
            if (BallOwner == null) return;

            MatchTeam team = TeamOf(BallOwner.Side);
            float pressure = PressureOn(BallOwner);

            // Time on the ball shrinks under pressure and with a high tempo instruction.
            float allowed = team.Model.TimeOnBall * MathX.Lerp(1.15f, 0.35f, MathX.Clamp01(pressure));
            allowed *= MathX.Lerp(1.25f, 0.8f, MathX.Clamp01(BallOwner.Composure / 20f));

            if (BallOwner.TimeOnBall < allowed) return;

            BrainDecision decision = _brain.Decide(BallOwner, team);
            _resolver.Execute(BallOwner, team, decision);
        }

        /// <summary>How hard the given player is being pressed, 0 = free, 1+ = heavily.</summary>
        public float PressureOn(MatchPlayer p)
        {
            MatchTeam opponent = Opponent(TeamOf(p.Side));
            float pressure = 0f;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer o = opponent.OnPitch[slot];
                if (o == null || !o.OnPitch) continue;

                float distance = Vec2.Distance(o.Pos, p.Pos);
                if (distance > 9f) continue;
                pressure += MathX.Remap(distance, 0.5f, 9f, 1.1f, 0f);
            }

            return pressure;
        }

        // ---- boundaries and restarts -------------------------------------------

        private void CheckBoundaries()
        {
            if (BallOwner != null) return;

            bool outLeft = BallPos.X < 0f;
            bool outRight = BallPos.X > Pitch.Width;
            bool outBottom = BallPos.Y < 0f;
            bool outTop = BallPos.Y > Pitch.Length;

            if (!outLeft && !outRight && !outBottom && !outTop) return;

            int lastSide = LastTouch != null ? LastTouch.Side : 0;
            int otherSide = 1 - lastSide;

            if (outTop || outBottom)
            {
                bool intoTopGoal = outTop;
                // Is it a goal? Between the posts and under the bar.
                bool withinPosts = MathX.Abs(BallPos.X - Pitch.HalfWidth) < Pitch.GoalWidth * 0.5f;
                if (withinPosts && BallHeight < 2.44f)
                {
                    MatchTeam scoring = intoTopGoal
                        ? (Home.AttackingPositiveY ? Home : Away)
                        : (Home.AttackingPositiveY ? Away : Home);
                    ScoreGoal(scoring);
                    return;
                }

                MatchTeam defendingTeam = intoTopGoal
                    ? (Home.AttackingPositiveY ? Away : Home)
                    : (Home.AttackingPositiveY ? Home : Away);

                if (lastSide == defendingTeam.Side)
                {
                    BeginCorner(Opponent(defendingTeam), BallPos);
                }
                else
                {
                    BeginGoalKick(defendingTeam);
                }
                return;
            }

            BeginThrowIn(otherSide, new Vec2(outLeft ? 0f : Pitch.Width,
                MathX.Clamp(BallPos.Y, 1f, Pitch.Length - 1f)));
        }

        private void ScoreGoal(MatchTeam scoringTeam)
        {
            scoringTeam.Score++;

            MatchPlayer scorer = LastTouch;
            if (scorer != null && scorer.Side == scoringTeam.Side)
            {
                scorer.Goals++;
                scorer.AdjustRating(1.4f);

                if (LastPasser != null && LastPasser != scorer && LastPasser.Side == scoringTeam.Side)
                {
                    LastPasser.Assists++;
                    LastPasser.AdjustRating(0.8f);
                    Emit(MatchEventKind.Assist, scoringTeam.Side, LastPasser.PlayerId, BallPos);
                }
            }

            Emit(MatchEventKind.Goal, scoringTeam.Side, scorer != null ? scorer.PlayerId : -1, BallPos);
            Timeline.RecordGoal(Clock, scoringTeam.Side, Home.Score, Away.Score);

            Phase = MatchPhase.GoalCelebration;
            _restartTimer = 4f;
            _restartSide = 1 - scoringTeam.Side;

            // The scoreline changes what both managers' instructions mean, so both models refresh.
            RefreshModels();
        }

        private void BeginThrowIn(int side, Vec2 position)
        {
            Phase = MatchPhase.ThrowIn;
            _restartSide = side;
            _restartPosition = position;
            _restartTimer = 1.5f + TeamOf(side).Model.TimeWastingFactor * 5f;
            BallOwner = null;
            BallVelocity = Vec2.Zero;
            BallPos = position;
            BallHeight = 0.11f;
            TeamOf(side).Stats.Passes += 0;
            Emit(MatchEventKind.ThrowIn, side, -1, position);
        }

        private void BeginGoalKick(MatchTeam team)
        {
            Phase = MatchPhase.GoalKick;
            _restartSide = team.Side;
            Vec2 goal = team.DefendingGoal;
            _restartPosition = new Vec2(Pitch.HalfWidth,
                goal.Y + (team.AttackingPositiveY ? Pitch.SixYardDepth : -Pitch.SixYardDepth));
            _restartTimer = 3f + team.Model.TimeWastingFactor * 8f;
            BallOwner = null;
            BallVelocity = Vec2.Zero;
            BallPos = _restartPosition;
            BallHeight = 0.11f;
            Emit(MatchEventKind.GoalKick, team.Side, -1, _restartPosition);
        }

        private void BeginCorner(MatchTeam attackingTeam, Vec2 where)
        {
            Phase = MatchPhase.Corner;
            _restartSide = attackingTeam.Side;
            attackingTeam.Stats.Corners++;

            float cornerY = attackingTeam.AttackingPositiveY ? Pitch.Length - 0.3f : 0.3f;
            _restartPosition = new Vec2(where.X < Pitch.HalfWidth ? 0.3f : Pitch.Width - 0.3f, cornerY);
            _restartTimer = 4f;
            BallOwner = null;
            BallVelocity = Vec2.Zero;
            BallPos = _restartPosition;
            BallHeight = 0.11f;
            Emit(MatchEventKind.Corner, attackingTeam.Side, -1, _restartPosition);
        }

        public void BeginFreeKick(int side, Vec2 position, bool penalty)
        {
            Phase = penalty ? MatchPhase.Penalty : MatchPhase.FreeKick;
            _restartSide = side;
            _restartPosition = penalty
                ? PenaltySpotFor(TeamOf(side))
                : position;
            _restartTimer = penalty ? 5f : 3f;
            BallOwner = null;
            BallVelocity = Vec2.Zero;
            BallPos = _restartPosition;
            BallHeight = 0.11f;
            Emit(penalty ? MatchEventKind.Penalty : MatchEventKind.FreeKick, side, -1, _restartPosition);
        }

        private Vec2 PenaltySpotFor(MatchTeam attacking)
        {
            Vec2 goal = attacking.AttackingGoal;
            float y = attacking.AttackingPositiveY ? goal.Y - Pitch.PenaltySpot : goal.Y + Pitch.PenaltySpot;
            return new Vec2(Pitch.HalfWidth, y);
        }

        private void UpdateRestart()
        {
            _restartTimer -= TickSeconds;
            if (_restartTimer > 0f) return;

            switch (Phase)
            {
                case MatchPhase.KickOff:
                case MatchPhase.GoalCelebration:
                    PlaceForKickOff(_restartSide);
                    Phase = MatchPhase.InPlay;
                    TakeKickOff(_restartSide);
                    break;

                case MatchPhase.ThrowIn:
                case MatchPhase.GoalKick:
                case MatchPhase.FreeKick:
                    Phase = MatchPhase.InPlay;
                    SetPieces.TakeRestart(this, _restartSide, _restartPosition);
                    break;

                case MatchPhase.Corner:
                    Phase = MatchPhase.InPlay;
                    SetPieces.TakeCorner(this, _restartSide, _restartPosition);
                    break;

                case MatchPhase.Penalty:
                    Phase = MatchPhase.InPlay;
                    SetPieces.TakePenalty(this, _restartSide, _restartPosition);
                    break;

                case MatchPhase.InjuryStoppage:
                    Phase = MatchPhase.InPlay;
                    break;
            }
        }

        private void PlaceForKickOff(int side)
        {
            for (int s = 0; s < 2; s++)
            {
                MatchTeam team = TeamOf(s);
                for (int slot = 0; slot < Formation.SlotCount; slot++)
                {
                    MatchPlayer p = team.OnPitch[slot];
                    if (p == null || !p.OnPitch) continue;

                    Vec2 baseT = team.Model.SlotBase[slot];
                    Vec2 pitchPos = team.ToPitch(baseT);

                    // Nobody may be in the opposition half at kick-off.
                    if (team.AttackingPositiveY) pitchPos.Y = MathX.Min(pitchPos.Y, Pitch.HalfLength - 1f);
                    else pitchPos.Y = MathX.Max(pitchPos.Y, Pitch.HalfLength + 1f);

                    p.Pos = pitchPos;
                    p.Target = pitchPos;
                    p.Velocity = Vec2.Zero;
                }
            }

            BallPos = new Vec2(Pitch.HalfWidth, Pitch.HalfLength);
            BallVelocity = Vec2.Zero;
            BallHeight = 0.11f;
            BallOwner = null;
            PendingReceiver = null;
            LastPasser = null;
        }

        private void TakeKickOff(int side)
        {
            MatchTeam team = TeamOf(side);
            MatchPlayer taker = null;
            float bestY = -1f;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                float advanced = team.AttackingPositiveY ? p.Pos.Y : Pitch.Length - p.Pos.Y;
                if (advanced > bestY)
                {
                    bestY = advanced;
                    taker = p;
                }
            }

            if (taker == null) return;

            taker.Pos = new Vec2(Pitch.HalfWidth, Pitch.HalfLength);
            BallOwner = taker;
            LastTouch = taker;
            PossessionSide = side;
            taker.TimeOnBall = 0f;
            Emit(MatchEventKind.KickOff, side, taker.PlayerId, BallPos);
        }

        // ---- period management -------------------------------------------------

        private void CheckPeriodEnd()
        {
            float periodEnd = HalfLengthSeconds * Half + AddedTime;

            if (Half == 1 && Clock >= HalfLengthSeconds && AddedTime <= 0f)
            {
                AddedTime = Referee.CalculateAddedTime(this, 1);
            }
            else if (Half == 2 && Clock >= HalfLengthSeconds * 2f && AddedTime <= 0f)
            {
                AddedTime = Referee.CalculateAddedTime(this, 2);
            }

            if (Clock < periodEnd) return;
            // Only stop with the ball out of a dangerous area, as a referee would.
            if (Phase == MatchPhase.InPlay && IsInDangerousArea()) return;

            if (Half == 1)
            {
                Half = 2;
                AddedTime = 0f;
                Clock = HalfLengthSeconds;
                Phase = MatchPhase.HalfTime;
                SwapEnds();
                Emit(MatchEventKind.HalfTime, 0, -1, BallPos);
            }
            else
            {
                Phase = MatchPhase.FullTime;
                Emit(MatchEventKind.FullTime, 0, -1, BallPos);
            }
        }

        private bool IsInDangerousArea()
        {
            MatchTeam attacking = PossessionSide >= 0 ? TeamOf(PossessionSide) : null;
            if (attacking == null) return false;
            return Vec2.Distance(BallPos, attacking.AttackingGoal) < 30f;
        }

        private void SwapEnds()
        {
            Home.AttackingPositiveY = !Home.AttackingPositiveY;
            Away.AttackingPositiveY = !Away.AttackingPositiveY;
            RefreshModels();
        }

        /// <summary>Resumes after the interval. The UI calls this once the manager has had his say.</summary>
        public void StartSecondHalf()
        {
            if (Phase != MatchPhase.HalfTime) return;
            Phase = MatchPhase.KickOff;
            _restartSide = 1;
            _restartTimer = 1f;
            PlaceForKickOff(1);
        }

        private void RefreshModelsIfNeeded()
        {
            if (Clock - _lastModelRefresh < 30f) return;
            _lastModelRefresh = Clock;
            RefreshModels();
        }

        /// <summary>
        /// Rebuilds both tactical models. Called whenever the manager changes something, when the
        /// score moves, and periodically so that time-based instructions engage.
        /// </summary>
        public void RefreshModels()
        {
            int minutes = (int)(Clock / 60f);
            Home.RefreshModel(minutes, Home.Score - Away.Score);
            Away.RefreshModel(minutes, Away.Score - Home.Score);
        }

        private void AccumulateStats()
        {
            if (PossessionSide < 0) return;

            MatchTeam team = TeamOf(PossessionSide);
            team.Stats.PossessionSeconds += TickSeconds;

            float ballOwnY = team.AttackingPositiveY ? BallPos.Y : Pitch.Length - BallPos.Y;
            if (ballOwnY > Pitch.Length * 0.66f) team.Stats.FinalThirdSeconds += TickSeconds;

            _statsTimer += TickSeconds;
            if (_statsTimer >= 1f)
            {
                _statsTimer = 0f;
                for (int s = 0; s < 2; s++)
                {
                    MatchTeam t = TeamOf(s);
                    for (int slot = 0; slot < Formation.SlotCount; slot++)
                    {
                        MatchPlayer p = t.OnPitch[slot];
                        if (p != null && p.OnPitch) p.RecordHeat();
                    }
                }
            }
        }

        // ---- helpers used by the brain, resolver, referee and set pieces --------

        public void Emit(MatchEventKind kind, int side, int player, Vec2 position)
        {
            MatchEvent e = new MatchEvent();
            e.Kind = kind;
            e.Time = Clock;
            e.Side = (byte)side;
            e.Player = player;
            e.SecondaryPlayer = -1;
            e.Position = position;
            Events.Push(e);
        }

        public void Emit(MatchEvent e)
        {
            e.Time = Clock;
            Events.Push(e);
        }

        /// <summary>Launches the ball. All kicking actions funnel through here.</summary>
        public void KickBall(MatchPlayer from, Vec2 target, float speed, float height, MatchPlayer intendedReceiver)
        {
            Vec2 delta = target - from.Pos;
            float distance = delta.Length;
            Vec2 direction = distance < 0.01f ? new Vec2(0f, 1f) : delta / distance;

            BallOwner = null;
            LastTouch = from;
            LastPasser = from;
            PendingReceiver = intendedReceiver;

            BallPos = from.Pos + direction * 0.6f;
            BallVelocity = direction * speed;
            BallHeight = 0.11f;
            BallVerticalVelocity = height;
            from.TimeOnBall = 0f;
        }

        public Vec2 RandomUnit()
        {
            float angle = _rng.Value() * MathX.TwoPi;
            return new Vec2(MathX.Cos(angle), MathX.Sin(angle));
        }

        /// <summary>Puts the ball at a player's feet, used by restarts and saves.</summary>
        public void GiveBallTo(MatchPlayer p)
        {
            BallOwner = p;
            LastTouch = p;
            PendingReceiver = null;
            p.TimeOnBall = 0f;
            BallVelocity = Vec2.Zero;
            BallHeight = 0.11f;
            ChangePossession(p);
        }

        public void ClearPossession()
        {
            BallOwner = null;
        }

        /// <summary>Total match time including added time, in seconds.</summary>
        public float ExpectedDuration
        {
            get { return HalfLengthSeconds * 2f + AddedTime; }
        }

        /// <summary>
        /// Writes the match back into the world: appearances, goals, ratings, condition and
        /// cards. Called once at full time.
        /// </summary>
        public void CommitToWorld()
        {
            CommitTeam(Home);
            CommitTeam(Away);
        }

        private void CommitTeam(MatchTeam team)
        {
            PlayerTable players = _db.Players;

            for (int i = 0; i < team.Squad.Count; i++)
            {
                MatchPlayer p = team.Squad[i];
                if (p.MinutesPlayed <= 0f) continue;

                int id = p.PlayerId;
                bool started = team.Tactics.SlotOfPlayer(id) >= 0;

                if (started) players.SeasonApps[id]++;
                else players.SeasonSubApps[id]++;

                players.SeasonMinutes[id] += (int)p.MinutesPlayed;
                players.SeasonGoals[id] += (short)p.Goals;
                players.SeasonAssists[id] += (short)p.Assists;
                players.SeasonYellow[id] += (short)p.YellowCards;
                if (p.RedCard) players.SeasonRed[id]++;
                players.SeasonRatingSum[id] += p.Rating;

                players.CareerApps[id]++;
                players.CareerGoals[id] += p.Goals;
                players.CareerAssists[id] += p.Assists;
                players.CareerMinutes[id] += (int)p.MinutesPlayed;

                players.Condition[id] = (byte)MathX.Clamp(p.Stamina, 0f, 100f);

                // Sharpness rises with minutes played, which is why a returning player needs games.
                float sharpnessGain = p.MinutesPlayed * 0.22f;
                players.Sharpness[id] = (byte)MathX.Clamp(players.Sharpness[id] + sharpnessGain, 0f, 100f);

                if (p.IsGoalkeeper)
                {
                    int conceded = team.Side == 0 ? Away.Score : Home.Score;
                    players.SeasonConceded[id] += (short)conceded;
                    if (conceded == 0 && p.MinutesPlayed > 60f) players.SeasonCleanSheets[id]++;
                }
            }
        }
    }
}
