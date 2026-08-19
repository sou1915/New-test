using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>Pitch dimensions in metres. The simulation works in real units throughout.</summary>
    public static class Pitch
    {
        public const float Length = 105f;
        public const float Width = 68f;

        public const float HalfLength = Length * 0.5f;
        public const float HalfWidth = Width * 0.5f;

        public const float GoalWidth = 7.32f;
        public const float PenaltyAreaDepth = 16.5f;
        public const float PenaltyAreaWidth = 40.32f;
        public const float SixYardDepth = 5.5f;
        public const float PenaltySpot = 11f;
        public const float CentreCircleRadius = 9.15f;

        /// <summary>Converts a formation slot's 0..100 X into metres from the left touchline.</summary>
        public static float SlotToMetresX(float slotX)
        {
            return slotX * 0.01f * Width;
        }

        /// <summary>Converts a formation slot's 0..100 Y into metres from the team's own goal line.</summary>
        public static float SlotToMetresY(float slotY)
        {
            return slotY * 0.01f * Length;
        }

        public static bool InPenaltyArea(Vec2 position, bool attackingGoalIsFar)
        {
            float goalY = attackingGoalIsFar ? Length : 0f;
            float depth = MathX.Abs(position.Y - goalY);
            return depth <= PenaltyAreaDepth
                   && MathX.Abs(position.X - HalfWidth) <= PenaltyAreaWidth * 0.5f;
        }

        public static Vec2 GoalCentre(bool far)
        {
            return new Vec2(HalfWidth, far ? Length : 0f);
        }
    }

    /// <summary>
    /// The bridge between the tactics screen and the match engine.
    ///
    /// Every field here is a concrete quantity — a distance in metres, a probability, a multiplier —
    /// derived from the manager's settings. The match engine reads only this, never the raw
    /// options, so a tactical change is guaranteed to reach the pitch: there is no code path where
    /// a slider moves and the simulation does not.
    /// </summary>
    public sealed class TacticalModel
    {
        // ---- team shape (metres from own goal line)
        public float DefensiveLineY;
        public float LineOfEngagementY;
        public float AttackingLineY;
        public float WidthScale;
        public float AttackingWidthScale;
        public float DefensiveWidthScale;
        public float VerticalCompression;

        // ---- pressing
        public float PressingRadius;
        public float PressingAggression;
        public float CounterPressChance;
        public float CounterPressWindow;      // seconds after a loss
        public int PressingPlayers;           // how many converge on the carrier
        public bool PressGoalkeeper;
        public float PressLineMinY;           // no pressing starts below this
        public float StaminaDrainMultiplier;

        // ---- defending
        public bool OffsideTrap;
        public float OffsideTrapTiming;       // 0..1, how well timed the step-up is
        public float MarkingTightness;        // 0 zonal, 1 man
        public float TackleAggression;
        public float FoulProbabilityScale;
        public float SlideTackleShare;
        public float ForceWideBias;           // >0 shepherd wide, <0 trap inside
        public bool DoubleUpWide;

        // ---- possession
        public float PassLengthMean;          // metres
        public float PassLengthSpread;
        public float PassRiskAppetite;        // 0..1, willingness to attempt a low-percentage ball
        public float TimeOnBall;              // seconds before a decision is forced
        public float PossessionPriority;      // 0..1, retention over progression
        public float BuildUpSpeed;
        public float KeeperShortDistribution; // 0 always long, 1 always short
        public bool PlayOutOfDefence;
        public float SwitchPlayChance;

        // ---- channel bias, summing to 1
        public float LeftChannelWeight;
        public float CentreChannelWeight;
        public float RightChannelWeight;

        // ---- attacking
        public float CrossChance;
        public float CrossHeight;             // 0 drilled, 1 floated
        public int CrossTargetMode;
        public float ThroughBallChance;
        public float ShootDistanceThreshold;  // metres; further out needs a better opening
        public float ShootAppetite;
        public float DribbleAppetite;
        public float RunsFromDeepChance;
        public float CounterAttackChance;
        public float CounterDirectness;
        public bool WorkBallIntoBox;
        public bool EarlyCrosses;
        public float BodiesForwardScale;

        // ---- game management
        public float TimeWastingFactor;
        public float TacticalFoulChance;
        public float SweeperKeeperDepth;      // metres in front of goal the keeper patrols

        // ---- per-slot derived behaviour, indexed by formation slot
        public readonly float[] SlotPush = new float[Formation.SlotCount];
        public readonly float[] SlotWidth = new float[Formation.SlotCount];
        public readonly float[] SlotPressMultiplier = new float[Formation.SlotCount];
        public readonly float[] SlotDiscipline = new float[Formation.SlotCount];
        public readonly float[] SlotShoot = new float[Formation.SlotCount];
        public readonly float[] SlotCross = new float[Formation.SlotCount];
        public readonly float[] SlotDribble = new float[Formation.SlotCount];
        public readonly float[] SlotThroughBall = new float[Formation.SlotCount];
        public readonly float[] SlotPassRisk = new float[Formation.SlotCount];
        public readonly float[] SlotRunBeyond = new float[Formation.SlotCount];
        public readonly float[] SlotDropDeep = new float[Formation.SlotCount];

        /// <summary>Base position of each slot in metres, before any in-match adjustment.</summary>
        public readonly Vec2[] SlotBase = new Vec2[Formation.SlotCount];

        /// <summary>
        /// Recomputes everything from the tactic. Called when the manager changes a setting, when
        /// the score changes, and at half time — not every tick, because none of this varies
        /// within a tick.
        /// </summary>
        public void Rebuild(TeamTactics tactics, MatchSituation situation)
        {
            float mentality = tactics.Normalised(Tactic.Mentality);           // 0 defensive .. 1 attacking
            mentality = ApplyGameState(tactics, mentality, situation);

            BuildShape(tactics, mentality);
            BuildPressing(tactics, mentality);
            BuildDefending(tactics);
            BuildPossession(tactics, mentality);
            BuildAttacking(tactics, mentality);
            BuildGameManagement(tactics, situation);
            BuildSlots(tactics, mentality);
        }

        /// <summary>
        /// Protect-the-lead and chase-the-game shift mentality without the manager touching
        /// anything, which is what makes a two-goal lead visibly change how a team plays.
        /// </summary>
        private float ApplyGameState(TeamTactics tactics, float mentality, MatchSituation situation)
        {
            int protect = tactics.Get(Tactic.ProtectTheLead);
            int chase = tactics.Get(Tactic.ChaseTheGame);
            bool lateOn = situation.MinutesPlayed >= 70;

            if (situation.GoalDifference > 0 && protect > 0 && (protect == 2 || lateOn))
            {
                float strength = situation.GoalDifference >= 2 ? 0.28f : 0.16f;
                mentality -= strength;
            }

            if (situation.GoalDifference < 0 && chase > 0 && (chase == 2 || lateOn))
            {
                float urgency = situation.MinutesPlayed >= 80 ? 0.34f : 0.20f;
                if (situation.GoalDifference <= -2) urgency += 0.08f;
                mentality += urgency;
            }

            return MathX.Clamp01(mentality);
        }

        private void BuildShape(TeamTactics tactics, float mentality)
        {
            // Defensive line: the single most visible tactical lever on the pitch.
            float line = Step(tactics.Get(Tactic.DefensiveLine), 22f, 30f, 38f, 47f, 55f);

            // The block modifies it further, so "low block + high line" resolves sensibly.
            int block = tactics.Get(Tactic.DefensiveBlock);
            line += block == 0 ? -5f : block == 2 ? 5f : 0f;

            // Mentality nudges the whole shape up or down the pitch.
            line += (mentality - 0.5f) * 8f;
            DefensiveLineY = MathX.Clamp(line, 12f, 62f);

            float engage = Step(tactics.Get(Tactic.LineOfEngagement), 30f, 40f, 52f, 64f, 76f);
            engage += (mentality - 0.5f) * 8f;
            LineOfEngagementY = MathX.Clamp(engage, DefensiveLineY + 6f, 92f);

            VerticalCompression = Step(tactics.Get(Tactic.Compactness), 1.28f, 1.14f, 1f, 0.87f, 0.74f);

            AttackingLineY = MathX.Clamp(
                DefensiveLineY + 42f / VerticalCompression + (mentality - 0.5f) * 10f, 40f, 100f);

            WidthScale = Step(tactics.Get(Tactic.TeamWidth), 0.70f, 0.85f, 1f, 1.15f, 1.30f);
            AttackingWidthScale = WidthScale * Step(tactics.Get(Tactic.AttackingWidth),
                0.74f, 0.87f, 1f, 1.13f, 1.26f);
            DefensiveWidthScale = WidthScale * Step(tactics.Get(Tactic.DefensiveWidth),
                0.74f, 0.87f, 1f, 1.13f, 1.26f);
        }

        private void BuildPressing(TeamTactics tactics, float mentality)
        {
            int intensity = tactics.Get(Tactic.PressingIntensity);
            PressingRadius = Step(intensity, 6f, 9f, 12.5f, 17f, 22f);
            PressingAggression = Step(intensity, 0.20f, 0.40f, 0.60f, 0.80f, 0.96f);

            int trigger = tactics.Get(Tactic.PressingTrigger);
            if (trigger == 0)
            {
                // "Never" genuinely means never: players hold shape and wait.
                PressingRadius = MathX.Min(PressingRadius, 4.5f);
                PressingAggression *= 0.25f;
            }
            else
            {
                PressingAggression *= Step(trigger, 0f, 0.75f, 0.9f, 1.0f, 1.15f);
            }

            int pressLine = tactics.Get(Tactic.PressingLine);
            PressLineMinY = pressLine == 0 ? 0f : pressLine == 1 ? 30f : 62f;

            PressingPlayers = tactics.IsOn(Tactic.HuntTheBall) ? 3 : 1;
            if (intensity >= 4 && PressingPlayers < 2) PressingPlayers = 2;

            PressGoalkeeper = tactics.IsOn(Tactic.PressTheGoalkeeper);

            int transition = tactics.Get(Tactic.DefensiveTransition);
            CounterPressChance = tactics.IsOn(Tactic.CounterPress) ? 0.75f : 0f;
            if (transition == 2) CounterPressChance = MathX.Max(CounterPressChance, 0.85f);
            if (transition == 0 || tactics.IsOn(Tactic.RegroupOnLoss)) CounterPressChance *= 0.25f;
            CounterPressChance *= 0.6f + 0.4f * tactics.Normalised(Tactic.PressAfterLoss);
            CounterPressWindow = 5f;

            // Pressing is the main driver of fatigue, which is what stops a high press being free.
            StaminaDrainMultiplier = 0.72f
                + PressingAggression * 0.75f
                + tactics.Normalised(Tactic.Tempo) * 0.22f
                + (tactics.IsOn(Tactic.CounterPress) ? 0.12f : 0f);
        }

        private void BuildDefending(TeamTactics tactics)
        {
            OffsideTrap = tactics.IsOn(Tactic.OffsideTrap);
            OffsideTrapTiming = 0.55f;

            int marking = tactics.Get(Tactic.MarkingSystem);
            MarkingTightness = marking == 0 ? 0.15f : marking == 1 ? 0.5f : 0.85f;
            if (tactics.IsOn(Tactic.TightMarking)) MarkingTightness = MathX.Min(1f, MarkingTightness + 0.2f);

            int tackling = tactics.Get(Tactic.TacklingIntensity);
            TackleAggression = tackling == 0 ? 0.55f : tackling == 1 ? 0.8f : 1.15f;
            TackleAggression *= 0.85f + 0.30f * tactics.Normalised(Tactic.Aggression);

            FoulProbabilityScale = TackleAggression * (tactics.IsOn(Tactic.StayOnFeet) ? 0.72f : 1f);
            SlideTackleShare = tactics.IsOn(Tactic.StayOnFeet) ? 0.10f : 0.34f;

            ForceWideBias = 0f;
            if (tactics.IsOn(Tactic.ForceOutside)) ForceWideBias += 1f;
            if (tactics.IsOn(Tactic.TrapInside)) ForceWideBias -= 1f;
            DoubleUpWide = tactics.IsOn(Tactic.DoubleUpOnWingers);
        }

        private void BuildPossession(TeamTactics tactics, float mentality)
        {
            PassLengthMean = Step(tactics.Get(Tactic.PassingDirectness), 9f, 13f, 18f, 25f, 33f);
            PassLengthSpread = PassLengthMean * 0.45f;

            TimeOnBall = Step(tactics.Get(Tactic.Tempo), 1.60f, 1.25f, 0.95f, 0.72f, 0.52f);

            PassRiskAppetite = Step(tactics.Get(Tactic.PassingRisk), 0.16f, 0.30f, 0.46f, 0.64f, 0.82f);
            if (tactics.IsOn(Tactic.TakeMoreRisks)) PassRiskAppetite = MathX.Min(1f, PassRiskAppetite + 0.14f);
            PassRiskAppetite = MathX.Clamp01(PassRiskAppetite + (mentality - 0.5f) * 0.18f);

            PossessionPriority = tactics.Normalised(Tactic.PossessionFocus);
            BuildUpSpeed = tactics.Normalised(Tactic.BuildUpSpeed);

            KeeperShortDistribution = Step(tactics.Get(Tactic.BuildFromGoalkeeper), 0.05f, 0.45f, 0.88f);
            int distribution = tactics.Get(Tactic.GoalkeeperDistribution);
            if (distribution == 0) KeeperShortDistribution = MathX.Max(KeeperShortDistribution, 0.85f);
            if (distribution == 2) KeeperShortDistribution = MathX.Min(KeeperShortDistribution, 0.15f);

            PlayOutOfDefence = tactics.IsOn(Tactic.PlayOutOfDefence);
            SwitchPlayChance = Step(tactics.Get(Tactic.SwitchPlay), 0.03f, 0.09f, 0.18f);

            // Channel weighting. Explicit instructions override the natural centre bias, and the
            // result is normalised so the three always sum to one.
            float left = 1f;
            float centre = 1f;
            float right = 1f;

            if (tactics.IsOn(Tactic.PlayDownLeft)) left += 1.5f;
            if (tactics.IsOn(Tactic.PlayDownRight)) right += 1.5f;
            if (tactics.IsOn(Tactic.PlayThroughMiddle)) centre += 1.7f;

            int focus = tactics.Get(Tactic.FinalThirdFocus);
            if (focus == 0) { left += 0.8f; right += 0.8f; centre -= 0.35f; }
            else if (focus == 2) { centre += 1.1f; left -= 0.25f; right -= 0.25f; }

            left = MathX.Max(0.05f, left);
            centre = MathX.Max(0.05f, centre);
            right = MathX.Max(0.05f, right);

            float total = left + centre + right;
            LeftChannelWeight = left / total;
            CentreChannelWeight = centre / total;
            RightChannelWeight = right / total;
        }

        private void BuildAttacking(TeamTactics tactics, float mentality)
        {
            CrossChance = Step(tactics.Get(Tactic.CrossFrequency), 0.10f, 0.20f, 0.32f, 0.46f, 0.62f);

            int crossType = tactics.Get(Tactic.CrossType);
            CrossHeight = crossType == 0 ? 0.15f : crossType == 1 ? 0.5f : crossType == 2 ? 0.9f : 0.05f;
            if (tactics.IsOn(Tactic.LowCrosses)) CrossHeight = MathX.Min(CrossHeight, 0.25f);
            CrossTargetMode = tactics.Get(Tactic.CrossTarget);
            EarlyCrosses = tactics.IsOn(Tactic.EarlyCrosses);

            ThroughBallChance = Step(tactics.Get(Tactic.ThroughBallFrequency),
                0.04f, 0.09f, 0.16f, 0.25f, 0.36f);

            int shootOnSight = tactics.Get(Tactic.ShootOnSight);
            ShootDistanceThreshold = Step(shootOnSight, 13f, 17f, 22f, 28f, 35f);
            ShootAppetite = Step(shootOnSight, 0.45f, 0.7f, 1f, 1.35f, 1.75f);

            WorkBallIntoBox = tactics.IsOn(Tactic.WorkBallIntoBox);
            if (WorkBallIntoBox)
            {
                ShootDistanceThreshold = MathX.Min(ShootDistanceThreshold, 16f);
                ShootAppetite *= 0.55f;
            }

            DribbleAppetite = 0.8f + (mentality - 0.5f) * 0.5f;
            RunsFromDeepChance = Step(tactics.Get(Tactic.RunsFromDeep), 0.06f, 0.13f, 0.22f, 0.33f, 0.46f);

            CounterAttackChance = Step(tactics.Get(Tactic.CounterAttackTrigger),
                0.08f, 0.20f, 0.36f, 0.55f, 0.75f);
            CounterDirectness = tactics.Normalised(Tactic.CounterAttackSpeed);

            int approach = tactics.Get(Tactic.AttackingApproach);
            if (approach == 0)
            {
                CounterAttackChance = MathX.Min(1f, CounterAttackChance + 0.2f);
                CounterDirectness = MathX.Min(1f, CounterDirectness + 0.2f);
            }
            else if (approach == 2)
            {
                PossessionPriority = MathX.Min(1f, PossessionPriority + 0.2f);
                PassLengthMean *= 0.85f;
            }
            else if (approach == 3)
            {
                PassLengthMean *= 1.25f;
                ThroughBallChance = MathX.Min(1f, ThroughBallChance + 0.08f);
            }

            BodiesForwardScale = tactics.IsOn(Tactic.HoldShapeInAttack) ? 0.72f : 1f;
            BodiesForwardScale *= 0.85f + mentality * 0.35f;
        }

        private void BuildGameManagement(TeamTactics tactics, MatchSituation situation)
        {
            TimeWastingFactor = tactics.Normalised(Tactic.TimeWasting);
            if (tactics.IsOn(Tactic.WasteTimeOnRestarts)) TimeWastingFactor += 0.2f;
            if (situation.GoalDifference > 0 && situation.MinutesPlayed >= 75
                && tactics.Get(Tactic.ProtectTheLead) > 0)
            {
                TimeWastingFactor += 0.3f;
            }
            TimeWastingFactor = MathX.Clamp01(TimeWastingFactor);

            TacticalFoulChance = Step(tactics.Get(Tactic.TacticalFouling), 0f, 0.14f, 0.30f);

            int sweeper = tactics.Get(Tactic.GoalkeeperSweeper);
            SweeperKeeperDepth = sweeper == 0 ? 6f : sweeper == 1 ? 13f : 21f;
            // A keeper cannot sensibly sweep space that the defensive line has not vacated.
            SweeperKeeperDepth = MathX.Min(SweeperKeeperDepth, DefensiveLineY * 0.6f);
        }

        /// <summary>
        /// Turns formation slots plus roles and duties into per-player behaviour. This is where a
        /// role stops being a label: a Poacher and a False Nine in the same shirt end up with
        /// different base positions, different pressing, and different decision weights.
        /// </summary>
        private void BuildSlots(TeamTactics tactics, float mentality)
        {
            FormationSlot[] slots = tactics.Slots();

            for (int i = 0; i < Formation.SlotCount; i++)
            {
                if (i >= slots.Length)
                {
                    SlotBase[i] = new Vec2(Pitch.HalfWidth, 30f);
                    continue;
                }

                FormationSlot slot = slots[i];
                RoleDef role = Roles.Get(tactics.SlotRole[i]);
                Duty duty = (Duty)tactics.SlotDuty[i];

                float dutyPush = duty == Duty.Defend ? -3f : duty == Duty.Support ? 0f : 5f;
                float push = role.AttackingBias + dutyPush + (mentality - 0.5f) * 9f;

                // Individual "get forward" / "hold position" overrides sit on top of the role.
                if (tactics.GetIndividual(i, PlayerInstr.GetForward) == 1) push += 5f;
                if (tactics.GetIndividual(i, PlayerInstr.HoldPosition) == 1) push -= 5f;

                SlotPush[i] = push;

                float baseX = Pitch.SlotToMetresX(slot.X);
                float baseY = Pitch.SlotToMetresY(slot.Y);

                // Width: role bias, team width, plus explicit stay-wide / cut-inside instructions.
                float fromCentre = baseX - Pitch.HalfWidth;
                float widthMultiplier = Positions.BandOf(slot.Position) >= 2
                    ? AttackingWidthScale
                    : DefensiveWidthScale;

                float widthBias = role.WidthBias;
                if (tactics.GetIndividual(i, PlayerInstr.StayWide) == 1) widthBias += 0.8f;
                if (tactics.GetIndividual(i, PlayerInstr.CutInside) == 1) widthBias -= 0.8f;
                if (tactics.IsOn(Tactic.HugTouchline) && Positions.BandOf(slot.Position) == 3) widthBias += 0.5f;
                if (tactics.IsOn(Tactic.InsideForwards) && IsWideAttacker(slot.Position)) widthBias -= 0.7f;
                if (tactics.IsOn(Tactic.InvertedFullBacks) && IsFullBack(slot.Position)) widthBias -= 1.0f;

                fromCentre = fromCentre * widthMultiplier + widthBias * 6f * Sign(fromCentre);
                SlotWidth[i] = widthBias;

                SlotBase[i] = new Vec2(
                    MathX.Clamp(Pitch.HalfWidth + fromCentre, 2f, Pitch.Width - 2f),
                    MathX.Clamp(baseY + push, 2f, Pitch.Length - 4f));

                // Behavioural weights, role first then individual override.
                float closingDown = tactics.ResolveIndividual(i, PlayerInstr.ClosingDown, 2) / 2f;
                SlotPressMultiplier[i] = role.PressingBias * MathX.Clamp(closingDown, 0.2f, 2f);
                if (tactics.GetIndividual(i, PlayerInstr.PressMore) == 1) SlotPressMultiplier[i] *= 1.35f;

                SlotDiscipline[i] = role.PositionalDiscipline;
                if (tactics.GetIndividual(i, PlayerInstr.Roam) == 1) SlotDiscipline[i] *= 0.5f;
                if (tactics.GetIndividual(i, PlayerInstr.HoldPosition) == 1) SlotDiscipline[i] = 1f;

                SlotShoot[i] = role.ShootBias * ThreeStep(tactics, i, PlayerInstr.Shooting) * ShootAppetite;
                SlotCross[i] = role.CrossBias * ThreeStep(tactics, i, PlayerInstr.Crossing);
                SlotDribble[i] = role.DribbleBias * ThreeStep(tactics, i, PlayerInstr.Dribbling)
                                 * ThreeStep(tactics, i, PlayerInstr.RunWithBall);
                SlotThroughBall[i] = role.ThroughBallBias * ThreeStep(tactics, i, PlayerInstr.ThroughBalls);
                SlotPassRisk[i] = role.PassRiskBias;
                SlotRunBeyond[i] = role.RunBeyondBias;
                SlotDropDeep[i] = role.DropDeepBias;

                // Squad-level instructions that reshape specific roles.
                if (tactics.IsOn(Tactic.FalseNine) && slot.Position == Position.ST)
                {
                    SlotDropDeep[i] = MathX.Max(SlotDropDeep[i], 1.4f);
                    SlotRunBeyond[i] *= 0.35f;
                    SlotBase[i] = new Vec2(SlotBase[i].X, SlotBase[i].Y - 7f);
                }

                if (tactics.IsOn(Tactic.TargetMan) && slot.Position == Position.ST)
                {
                    SlotDropDeep[i] *= 0.6f;
                    SlotDiscipline[i] = MathX.Max(SlotDiscipline[i], 0.7f);
                }

                if (tactics.IsOn(Tactic.DropDeepPlaymaker) && IsPlaymaker(tactics.SlotRole[i]))
                {
                    SlotDropDeep[i] = MathX.Max(SlotDropDeep[i], 1.1f);
                }

                // Overlaps push the relevant full back further forward than his duty alone would.
                if (slot.Position == Position.DL || slot.Position == Position.WBL)
                {
                    if (tactics.IsOn(Tactic.OverlapLeft)) SlotPush[i] += 7f;
                    if (tactics.IsOn(Tactic.UnderlapLeft)) SlotWidth[i] -= 0.5f;
                }
                if (slot.Position == Position.DR || slot.Position == Position.WBR)
                {
                    if (tactics.IsOn(Tactic.OverlapRight)) SlotPush[i] += 7f;
                    if (tactics.IsOn(Tactic.UnderlapRight)) SlotWidth[i] -= 0.5f;
                }
            }
        }

        private static bool IsWideAttacker(Position p)
        {
            return p == Position.AML || p == Position.AMR;
        }

        private static bool IsFullBack(Position p)
        {
            return p == Position.DL || p == Position.DR || p == Position.WBL || p == Position.WBR;
        }

        private static bool IsPlaymaker(int role)
        {
            return role == Roles.DeepLyingPlaymaker || role == Roles.AdvancedPlaymaker
                   || role == Roles.Regista || role == Roles.Trequartista;
        }

        private static float Sign(float v)
        {
            return v < 0f ? -1f : 1f;
        }

        /// <summary>Maps a three-step individual instruction (Less/Default/More) onto a multiplier.</summary>
        private static float ThreeStep(TeamTactics tactics, int slot, int instruction)
        {
            byte value = tactics.GetIndividual(slot, instruction);
            if (value == PlayerInstr.UseTeamDefault) return 1f;
            return value == 0 ? 0.55f : value == 1 ? 1f : 1.55f;
        }

        private static float Step(int index, float a, float b, float c)
        {
            switch (MathX.Clamp(index, 0, 2))
            {
                case 0: return a;
                case 1: return b;
                default: return c;
            }
        }

        private static float Step(int index, float a, float b, float c, float d, float e)
        {
            switch (MathX.Clamp(index, 0, 4))
            {
                case 0: return a;
                case 1: return b;
                case 2: return c;
                case 3: return d;
                default: return e;
            }
        }
    }

    /// <summary>Match context the tactical model needs in order to react to the game state.</summary>
    public struct MatchSituation
    {
        public int MinutesPlayed;
        public int GoalDifference;
        public bool IsHome;
        public int PlayersOnPitch;
        public int OpponentPlayersOnPitch;

        public static MatchSituation Neutral()
        {
            MatchSituation s = new MatchSituation();
            s.PlayersOnPitch = 11;
            s.OpponentPlayersOnPitch = 11;
            return s;
        }
    }
}
