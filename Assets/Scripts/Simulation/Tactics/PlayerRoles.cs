using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    public enum Duty : byte
    {
        Defend = 0,
        Support = 1,
        Attack = 2
    }

    /// <summary>
    /// A role is a bundle of behavioural biases applied on top of a formation slot. Two players in
    /// the same shirt position behave completely differently depending on the role given to them,
    /// and every field here is consumed by <see cref="TacticalModel"/> and the player brain.
    /// </summary>
    public struct RoleDef
    {
        public string Name;
        public string ShortName;
        /// <summary>Bitmask over <see cref="Position"/> values this role can be assigned to.</summary>
        public int PositionMask;
        /// <summary>Duties the role supports, as a bitmask over <see cref="Duty"/>.</summary>
        public int DutyMask;

        /// <summary>Metres of extra push up the pitch at Support duty. Attack adds more.</summary>
        public float AttackingBias;
        /// <summary>Positive pulls the player towards the touchline, negative infield.</summary>
        public float WidthBias;
        /// <summary>Multiplier on closing-down distance.</summary>
        public float PressingBias;
        /// <summary>Multiplier on the chance of attempting a risky, line-breaking pass.</summary>
        public float PassRiskBias;
        public float DribbleBias;
        public float ShootBias;
        public float CrossBias;
        public float ThroughBallBias;
        /// <summary>0 roams freely, 1 holds the slot rigidly.</summary>
        public float PositionalDiscipline;
        /// <summary>Tendency to drop off the front line to receive.</summary>
        public float DropDeepBias;
        /// <summary>Tendency to run beyond the last defender.</summary>
        public float RunBeyondBias;
        public string Description;
    }

    public static class Roles
    {
        private static int Mask(params Position[] positions)
        {
            int m = 0;
            for (int i = 0; i < positions.Length; i++) m |= 1 << (int)positions[i];
            return m;
        }

        private static int Duties(params Duty[] duties)
        {
            int m = 0;
            for (int i = 0; i < duties.Length; i++) m |= 1 << (int)duties[i];
            return m;
        }

        // Role ids
        public const int Goalkeeper = 0;
        public const int SweeperKeeper = 1;
        public const int CentralDefender = 2;
        public const int BallPlayingDefender = 3;
        public const int NoNonsenseCentreBack = 4;
        public const int Libero = 5;
        public const int FullBack = 6;
        public const int WingBack = 7;
        public const int InvertedFullBack = 8;
        public const int CompleteWingBack = 9;
        public const int DefensiveMidfielder = 10;
        public const int Anchor = 11;
        public const int DeepLyingPlaymaker = 12;
        public const int BallWinningMidfielder = 13;
        public const int Regista = 14;
        public const int CentralMidfielder = 15;
        public const int BoxToBox = 16;
        public const int Mezzala = 17;
        public const int AdvancedPlaymaker = 18;
        public const int Carrilero = 19;
        public const int WideMidfielder = 20;
        public const int Winger = 21;
        public const int DefensiveWinger = 22;
        public const int InsideForward = 23;
        public const int InvertedWinger = 24;
        public const int Raumdeuter = 25;
        public const int AttackingMidfielder = 26;
        public const int ShadowStriker = 27;
        public const int Trequartista = 28;
        public const int AdvancedForward = 29;
        public const int Poacher = 30;
        public const int TargetForward = 31;
        public const int CompleteForward = 32;
        public const int FalseNineRole = 33;
        public const int PressingForward = 34;
        public const int DeepLyingForward = 35;

        public const int Count = 36;

        private static readonly RoleDef[] _roles = Build();

        public static RoleDef Get(int role)
        {
            if (role < 0 || role >= Count) return _roles[CentralMidfielder];
            return _roles[role];
        }

        public static string NameOf(int role) { return Get(role).Name; }

        public static bool Allows(int role, Position position)
        {
            return (Get(role).PositionMask & (1 << (int)position)) != 0;
        }

        public static bool AllowsDuty(int role, Duty duty)
        {
            return (Get(role).DutyMask & (1 << (int)duty)) != 0;
        }

        /// <summary>The sensible default role for a formation slot, used when a tactic is created.</summary>
        public static int DefaultFor(Position position)
        {
            switch (position)
            {
                case Position.GK: return Goalkeeper;
                case Position.DC: return CentralDefender;
                case Position.DL:
                case Position.DR: return FullBack;
                case Position.WBL:
                case Position.WBR: return WingBack;
                case Position.DM: return DefensiveMidfielder;
                case Position.MC: return CentralMidfielder;
                case Position.ML:
                case Position.MR: return WideMidfielder;
                case Position.AML:
                case Position.AMR: return Winger;
                case Position.AMC: return AttackingMidfielder;
                case Position.ST: return AdvancedForward;
                default: return CentralMidfielder;
            }
        }

        public static Duty DefaultDutyFor(Position position)
        {
            switch (position)
            {
                case Position.GK:
                case Position.DC: return Duty.Defend;
                case Position.DL:
                case Position.DR:
                case Position.DM: return Duty.Defend;
                case Position.ST:
                case Position.AML:
                case Position.AMR:
                case Position.AMC: return Duty.Attack;
                default: return Duty.Support;
            }
        }

        /// <summary>All roles that can be used at a given position, for the role picker.</summary>
        public static int[] AvailableFor(Position position)
        {
            int count = 0;
            for (int i = 0; i < Count; i++)
            {
                if (Allows(i, position)) count++;
            }

            int[] result = new int[count];
            int w = 0;
            for (int i = 0; i < Count; i++)
            {
                if (Allows(i, position)) result[w++] = i;
            }
            return result;
        }

        private static void Set(RoleDef[] table, int id, string name, string shortName, int positions,
            int duties, float attacking, float width, float pressing, float passRisk, float dribble,
            float shoot, float cross, float through, float discipline, float dropDeep, float runBeyond,
            string description)
        {
            RoleDef def = new RoleDef();
            def.Name = name;
            def.ShortName = shortName;
            def.PositionMask = positions;
            def.DutyMask = duties;
            def.AttackingBias = attacking;
            def.WidthBias = width;
            def.PressingBias = pressing;
            def.PassRiskBias = passRisk;
            def.DribbleBias = dribble;
            def.ShootBias = shoot;
            def.CrossBias = cross;
            def.ThroughBallBias = through;
            def.PositionalDiscipline = discipline;
            def.DropDeepBias = dropDeep;
            def.RunBeyondBias = runBeyond;
            def.Description = description;
            table[id] = def;
        }

        private static RoleDef[] Build()
        {
            RoleDef[] r = new RoleDef[Count];

            int gk = Mask(Position.GK);
            int dc = Mask(Position.DC);
            int fb = Mask(Position.DL, Position.DR);
            int wb = Mask(Position.WBL, Position.WBR, Position.DL, Position.DR);
            int dm = Mask(Position.DM);
            int mc = Mask(Position.MC);
            int wm = Mask(Position.ML, Position.MR);
            int wf = Mask(Position.AML, Position.AMR);
            int am = Mask(Position.AMC);
            int st = Mask(Position.ST);

            Set(r, Goalkeeper, "Goalkeeper", "GK", gk, Duties(Duty.Defend),
                0f, 0f, 0.2f, 0.6f, 0.1f, 0f, 0f, 0.4f, 1.0f, 0f, 0f,
                "Stays on his line and deals with what reaches him.");
            Set(r, SweeperKeeper, "Sweeper Keeper", "SK", gk, Duties(Duty.Defend, Duty.Support, Duty.Attack),
                6f, 0f, 0.7f, 1.2f, 0.3f, 0f, 0f, 1.1f, 0.6f, 0f, 0f,
                "Patrols the space behind a high line and starts moves with his feet.");

            Set(r, CentralDefender, "Central Defender", "CD", dc, Duties(Duty.Defend, Duty.Support),
                0f, 0f, 1.0f, 0.7f, 0.3f, 0.2f, 0.1f, 0.5f, 0.95f, 0f, 0.05f,
                "Defends the middle, wins his duels, keeps it simple.");
            Set(r, BallPlayingDefender, "Ball-Playing Defender", "BPD", dc, Duties(Duty.Defend, Duty.Support),
                1f, 0f, 0.95f, 1.4f, 0.5f, 0.3f, 0.2f, 1.3f, 0.9f, 0f, 0.05f,
                "Breaks lines with his passing from the back.");
            Set(r, NoNonsenseCentreBack, "No-Nonsense Centre Back", "NCB", dc, Duties(Duty.Defend),
                -1f, 0f, 1.05f, 0.35f, 0.1f, 0.1f, 0.05f, 0.2f, 1.0f, 0f, 0f,
                "Clears his lines and takes no risks whatsoever.");
            Set(r, Libero, "Libero", "L", dc, Duties(Duty.Support, Duty.Attack),
                8f, 0f, 0.9f, 1.5f, 0.9f, 0.4f, 0.3f, 1.2f, 0.55f, 0f, 0.2f,
                "Steps out of defence into midfield with the ball.");

            Set(r, FullBack, "Full Back", "FB", fb, Duties(Duty.Defend, Duty.Support, Duty.Attack),
                4f, 0.3f, 1.0f, 0.9f, 0.6f, 0.2f, 1.0f, 0.7f, 0.85f, 0f, 0.2f,
                "Holds the flank and supports when it is safe.");
            Set(r, WingBack, "Wing Back", "WB", wb, Duties(Duty.Defend, Duty.Support, Duty.Attack),
                12f, 0.7f, 1.1f, 1.0f, 0.9f, 0.3f, 1.4f, 0.8f, 0.6f, 0f, 0.5f,
                "Provides the width up and down the entire touchline.");
            Set(r, InvertedFullBack, "Inverted Full Back", "IFB", fb, Duties(Duty.Defend, Duty.Support),
                3f, -0.9f, 1.0f, 1.1f, 0.4f, 0.2f, 0.4f, 0.9f, 0.8f, 0.2f, 0.1f,
                "Tucks into midfield in possession to build an extra passing lane.");
            Set(r, CompleteWingBack, "Complete Wing Back", "CWB", wb, Duties(Duty.Support, Duty.Attack),
                16f, 0.8f, 1.15f, 1.3f, 1.2f, 0.5f, 1.5f, 1.0f, 0.45f, 0f, 0.7f,
                "Attacks like a winger and is expected back to defend as well.");

            Set(r, DefensiveMidfielder, "Defensive Midfielder", "DM", dm, Duties(Duty.Defend, Duty.Support),
                0f, 0f, 1.1f, 0.8f, 0.4f, 0.3f, 0.2f, 0.7f, 0.9f, 0.3f, 0.05f,
                "Screens the back four and recycles possession.");
            Set(r, Anchor, "Anchor Man", "A", dm, Duties(Duty.Defend),
                -3f, -0.2f, 0.95f, 0.4f, 0.15f, 0.1f, 0.05f, 0.3f, 1.0f, 0.5f, 0f,
                "Never leaves the space in front of the defence.");
            Set(r, DeepLyingPlaymaker, "Deep-Lying Playmaker", "DLP", dm | mc, Duties(Duty.Defend, Duty.Support),
                2f, -0.2f, 0.85f, 1.6f, 0.6f, 0.5f, 0.4f, 1.6f, 0.8f, 0.7f, 0.05f,
                "Dictates tempo from deep and hits the diagonal balls.");
            Set(r, BallWinningMidfielder, "Ball-Winning Midfielder", "BWM", dm | mc, Duties(Duty.Defend, Duty.Support),
                1f, 0f, 1.45f, 0.7f, 0.4f, 0.3f, 0.2f, 0.5f, 0.7f, 0.1f, 0.15f,
                "Hunts the ball carrier and breaks up play, wherever that takes him.");
            Set(r, Regista, "Regista", "REG", dm, Duties(Duty.Support),
                5f, 0f, 0.9f, 1.8f, 0.9f, 0.7f, 0.4f, 1.8f, 0.5f, 0.4f, 0.1f,
                "A deep playmaker with licence to roam and gamble on passes.");

            Set(r, CentralMidfielder, "Central Midfielder", "CM", mc, Duties(Duty.Defend, Duty.Support, Duty.Attack),
                4f, 0f, 1.0f, 1.0f, 0.6f, 0.5f, 0.4f, 1.0f, 0.85f, 0.2f, 0.3f,
                "The dependable all-rounder in the middle of the park.");
            Set(r, BoxToBox, "Box-to-Box Midfielder", "B2B", mc, Duties(Duty.Support),
                9f, 0.1f, 1.25f, 1.0f, 0.9f, 0.9f, 0.5f, 0.9f, 0.6f, 0.2f, 0.8f,
                "Covers every blade of grass between both penalty areas.");
            Set(r, Mezzala, "Mezzala", "MEZ", mc, Duties(Duty.Support, Duty.Attack),
                10f, 0.5f, 1.05f, 1.3f, 1.1f, 0.8f, 0.8f, 1.2f, 0.5f, 0.1f, 0.7f,
                "Drifts into the half-space between full back and centre back.");
            Set(r, AdvancedPlaymaker, "Advanced Playmaker", "AP", mc | am, Duties(Duty.Support, Duty.Attack),
                12f, -0.1f, 0.85f, 1.7f, 1.0f, 0.8f, 0.6f, 1.8f, 0.55f, 0.5f, 0.3f,
                "Finds the pass between the lines that nobody else sees.");
            Set(r, Carrilero, "Carrilero", "CAR", mc, Duties(Duty.Support),
                3f, 0.4f, 1.1f, 0.9f, 0.5f, 0.3f, 0.7f, 0.8f, 0.8f, 0.2f, 0.15f,
                "Shuttles into the channel to link defence, midfield and flank.");

            Set(r, WideMidfielder, "Wide Midfielder", "WM", wm, Duties(Duty.Defend, Duty.Support, Duty.Attack),
                6f, 0.5f, 1.1f, 0.9f, 0.8f, 0.5f, 1.2f, 0.8f, 0.8f, 0.1f, 0.35f,
                "Balanced work up and down the flank.");
            Set(r, Winger, "Winger", "W", wm | wf, Duties(Duty.Support, Duty.Attack),
                12f, 0.9f, 0.95f, 1.1f, 1.5f, 0.7f, 1.7f, 0.9f, 0.55f, 0f, 0.6f,
                "Takes his man on and gets the ball into the box.");
            Set(r, DefensiveWinger, "Defensive Winger", "DW", wm | wf, Duties(Duty.Defend, Duty.Support),
                2f, 0.4f, 1.4f, 0.8f, 0.7f, 0.4f, 0.9f, 0.6f, 0.85f, 0.1f, 0.2f,
                "Wide but disciplined; helps the full back before anything else.");

            Set(r, InsideForward, "Inside Forward", "IF", wf, Duties(Duty.Support, Duty.Attack),
                14f, -0.8f, 1.0f, 1.2f, 1.5f, 1.6f, 0.5f, 1.1f, 0.45f, 0f, 0.9f,
                "Cuts inside onto his stronger foot and shoots.");
            Set(r, InvertedWinger, "Inverted Winger", "IW", wm | wf, Duties(Duty.Support, Duty.Attack),
                11f, -0.6f, 1.0f, 1.4f, 1.3f, 1.1f, 1.2f, 1.3f, 0.55f, 0.1f, 0.5f,
                "Comes infield to create rather than to finish.");
            Set(r, Raumdeuter, "Raumdeuter", "RMD", wf, Duties(Duty.Attack),
                16f, -0.3f, 0.6f, 0.9f, 0.7f, 1.7f, 0.4f, 0.8f, 0.3f, 0f, 1.4f,
                "Ignores the ball and attacks the space nobody is watching.");

            Set(r, AttackingMidfielder, "Attacking Midfielder", "AM", am, Duties(Duty.Support, Duty.Attack),
                12f, 0f, 0.9f, 1.4f, 1.1f, 1.2f, 0.6f, 1.5f, 0.6f, 0.3f, 0.6f,
                "Operates in the pocket between midfield and defence.");
            Set(r, ShadowStriker, "Shadow Striker", "SS", am, Duties(Duty.Attack),
                18f, 0f, 1.0f, 1.0f, 1.0f, 1.7f, 0.4f, 1.0f, 0.4f, 0f, 1.5f,
                "Arrives in the box behind the striker to finish.");
            Set(r, Trequartista, "Trequartista", "TRQ", am | st, Duties(Duty.Attack),
                14f, 0f, 0.45f, 1.8f, 1.4f, 1.4f, 0.6f, 1.8f, 0.25f, 0.6f, 0.6f,
                "Free of defensive duty entirely; exists to create and finish.");

            Set(r, AdvancedForward, "Advanced Forward", "AF", st, Duties(Duty.Attack),
                16f, 0f, 1.0f, 1.0f, 1.1f, 1.6f, 0.4f, 1.0f, 0.5f, 0.1f, 1.3f,
                "Leads the line and runs the channels beyond the last man.");
            Set(r, Poacher, "Poacher", "PO", st, Duties(Duty.Attack),
                18f, 0f, 0.5f, 0.6f, 0.5f, 1.9f, 0.2f, 0.5f, 0.35f, 0f, 1.6f,
                "Lives in the box; does nothing else and needs to do nothing else.");
            Set(r, TargetForward, "Target Forward", "TF", st, Duties(Duty.Support, Duty.Attack),
                12f, 0f, 0.85f, 0.7f, 0.5f, 1.2f, 0.3f, 0.7f, 0.7f, 0.3f, 0.5f,
                "The out-ball: holds it up, wins headers, brings others in.");
            Set(r, CompleteForward, "Complete Forward", "CF", st, Duties(Duty.Support, Duty.Attack),
                15f, 0.1f, 1.05f, 1.4f, 1.3f, 1.6f, 0.6f, 1.4f, 0.45f, 0.4f, 1.1f,
                "Does everything: drops in, runs beyond, finishes, creates.");
            Set(r, FalseNineRole, "False Nine", "F9", st, Duties(Duty.Support),
                8f, 0f, 0.95f, 1.6f, 1.2f, 1.1f, 0.4f, 1.7f, 0.4f, 1.5f, 0.25f,
                "Drops off the front line and drags centre backs out of shape.");
            Set(r, PressingForward, "Pressing Forward", "PF", st, Duties(Duty.Defend, Duty.Support, Duty.Attack),
                13f, 0.1f, 1.75f, 0.8f, 0.8f, 1.3f, 0.4f, 0.7f, 0.55f, 0.2f, 0.9f,
                "The first defender: harries centre backs and keepers relentlessly.");
            Set(r, DeepLyingForward, "Deep-Lying Forward", "DLF", st, Duties(Duty.Support, Duty.Attack),
                10f, 0f, 0.9f, 1.5f, 1.1f, 1.2f, 0.4f, 1.6f, 0.5f, 1.1f, 0.4f,
                "Comes short to link play before turning to attack.");

            return r;
        }

        /// <summary>
        /// How well a player's attributes actually suit a role, 0..1. The tactics screen shows this
        /// so a manager can see that his ball-winning midfielder is, in fact, a playmaker.
        /// </summary>
        public static float Suitability(PlayerTable players, int player, int role, Position position)
        {
            RoleDef def = Get(role);
            if (!Allows(role, position)) return 0f;

            float score = 0f;
            float weight = 0f;

            // Each bias is checked against the attribute that actually delivers it.
            score += Weighted(players, player, Attr.Passing, def.PassRiskBias, ref weight);
            score += Weighted(players, player, Attr.Vision, def.ThroughBallBias, ref weight);
            score += Weighted(players, player, Attr.Dribbling, def.DribbleBias, ref weight);
            score += Weighted(players, player, Attr.Finishing, def.ShootBias, ref weight);
            score += Weighted(players, player, Attr.Crossing, def.CrossBias, ref weight);
            score += Weighted(players, player, Attr.WorkRate, def.PressingBias, ref weight);
            score += Weighted(players, player, Attr.Teamwork, def.PositionalDiscipline, ref weight);
            score += Weighted(players, player, Attr.OffTheBall, def.RunBeyondBias, ref weight);
            score += Weighted(players, player, Attr.FirstTouch, def.DropDeepBias, ref weight);

            if (weight <= 0f) return 0.5f;
            float attributeFit = MathX.Clamp01(score / (weight * 20f));

            // Familiarity with the position matters as much as the attribute profile.
            float familiarity = players.GetPositionRating(player, position) / 20f;
            return MathX.Clamp01(attributeFit * 0.6f + familiarity * 0.4f);
        }

        private static float Weighted(PlayerTable players, int player, int attr, float bias, ref float weight)
        {
            if (bias <= 0.05f) return 0f;
            weight += bias;
            return players.GetAttr(player, attr) * bias;
        }
    }
}
