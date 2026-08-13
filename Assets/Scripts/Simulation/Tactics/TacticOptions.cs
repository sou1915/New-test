using System;

namespace Dugout.Simulation
{
    public enum TacticCategory : byte
    {
        Shape = 0,
        Defending = 1,
        Pressing = 2,
        Possession = 3,
        Attacking = 4,
        Transition = 5,
        SetPieces = 6,
        Discipline = 7
    }

    public static class TacticCategories
    {
        public const int Count = 8;

        public static readonly string[] Names =
        {
            "Shape", "Defending", "Pressing", "Possession", "Attacking", "Transition",
            "Set Pieces", "Game Management"
        };
    }

    /// <summary>Metadata for one tactical setting: what it is called, and what its values mean.</summary>
    public struct TacticOptionDef
    {
        public string Name;
        public TacticCategory Category;
        public string[] Labels;
        public byte Default;
        public string Description;

        public int Steps { get { return Labels.Length; } }
        public bool IsToggle { get { return Labels.Length == 2; } }
    }

    /// <summary>
    /// The full set of manager instructions.
    ///
    /// Every option in this registry is read by <see cref="TacticalModel"/> and turned into a
    /// concrete number the match engine uses — a distance, a probability, a position offset. None
    /// of them are decorative: if an option is added here and nothing consumes it, the tactics
    /// screen will show a control that does nothing, which is precisely what this project is not
    /// allowed to do.
    /// </summary>
    public static class Tactic
    {
        // ---- Shape (0-7)
        public const int Mentality = 0;
        public const int TeamShape = 1;
        public const int DefensiveLine = 2;
        public const int LineOfEngagement = 3;
        public const int TeamWidth = 4;
        public const int Compactness = 5;
        public const int AttackingWidth = 6;
        public const int DefensiveWidth = 7;

        // ---- Defending (8-19)
        public const int DefensiveBlock = 8;
        public const int MarkingSystem = 9;
        public const int TacklingIntensity = 10;
        public const int OffsideTrap = 11;
        public const int TightMarking = 12;
        public const int ForceOutside = 13;
        public const int TrapInside = 14;
        public const int DoubleUpOnWingers = 15;
        public const int StayOnFeet = 16;
        public const int MarkTheTargetMan = 17;
        public const int DropDeepOnLead = 18;
        public const int DefendCornersZonally = 19;

        // ---- Pressing (20-27)
        public const int PressingIntensity = 20;
        public const int PressingTrigger = 21;
        public const int CounterPress = 22;
        public const int PressTheGoalkeeper = 23;
        public const int PressingLine = 24;
        public const int HuntTheBall = 25;
        public const int PressWideAreas = 26;
        public const int PressAfterLoss = 27;

        // ---- Possession (28-45)
        public const int PassingDirectness = 28;
        public const int Tempo = 29;
        public const int PassingRisk = 30;
        public const int BuildFromGoalkeeper = 31;
        public const int BuildUpSpeed = 32;
        public const int PossessionFocus = 33;
        public const int PlayThroughMiddle = 34;
        public const int PlayDownLeft = 35;
        public const int PlayDownRight = 36;
        public const int SwitchPlay = 37;
        public const int OverlapLeft = 38;
        public const int OverlapRight = 39;
        public const int UnderlapLeft = 40;
        public const int UnderlapRight = 41;
        public const int InvertedFullBacks = 42;
        public const int DropDeepPlaymaker = 43;
        public const int WorkBallIntoBox = 44;
        public const int PlayOutOfDefence = 45;

        // ---- Attacking (46-61)
        public const int AttackingApproach = 46;
        public const int FinalThirdFocus = 47;
        public const int CrossFrequency = 48;
        public const int CrossType = 49;
        public const int CrossTarget = 50;
        public const int ThroughBallFrequency = 51;
        public const int ShootOnSight = 52;
        public const int RunsFromDeep = 53;
        public const int TargetMan = 54;
        public const int FalseNine = 55;
        public const int InsideForwards = 56;
        public const int HugTouchline = 57;
        public const int EarlyCrosses = 58;
        public const int HoldShapeInAttack = 59;
        public const int TakeMoreRisks = 60;
        public const int LowCrosses = 61;

        // ---- Transition (62-69)
        public const int CounterAttackTrigger = 62;
        public const int CounterAttackSpeed = 63;
        public const int DefensiveTransition = 64;
        public const int RegroupOnLoss = 65;
        public const int GoalkeeperDistribution = 66;
        public const int GoalkeeperSweeper = 67;
        public const int QuickFreeKicks = 68;
        public const int RecycleWhenBlocked = 69;

        // ---- Set pieces (70-79)
        public const int CornerDelivery = 70;
        public const int CornerBodiesInBox = 71;
        public const int CornerNearPostFlick = 72;
        public const int FreeKickApproach = 73;
        public const int PenaltyTakerChoice = 74;
        public const int ThrowInStyle = 75;
        public const int LongThrows = 76;
        public const int LeaveMenUpstairs = 77;
        public const int GoalkeeperJoinsCorners = 78;
        public const int SetPieceVariation = 79;

        // ---- Game management (80-87)
        public const int Aggression = 80;
        public const int TimeWasting = 81;
        public const int ProtectTheLead = 82;
        public const int ChaseTheGame = 83;
        public const int TacticalFouling = 84;
        public const int WasteTimeOnRestarts = 85;
        public const int RotateInCongestion = 86;
        public const int PlayForSetPieces = 87;

        public const int Count = 88;

        private static readonly string[] FiveStep =
        {
            "Very Low", "Low", "Standard", "High", "Very High"
        };

        private static readonly string[] OffOn = { "Off", "On" };

        private static readonly TacticOptionDef[] _defs = Build();

        public static TacticOptionDef Def(int option)
        {
            return _defs[option];
        }

        public static string NameOf(int option) { return _defs[option].Name; }

        public static string LabelOf(int option, int value)
        {
            TacticOptionDef def = _defs[option];
            if (value < 0 || value >= def.Labels.Length) return "?";
            return def.Labels[value];
        }

        public static byte DefaultOf(int option) { return _defs[option].Default; }
        public static int StepsOf(int option) { return _defs[option].Labels.Length; }

        /// <summary>Options belonging to a category, for building the tactics screen.</summary>
        public static int[] InCategory(TacticCategory category)
        {
            int count = 0;
            for (int i = 0; i < Count; i++)
            {
                if (_defs[i].Category == category) count++;
            }

            int[] result = new int[count];
            int w = 0;
            for (int i = 0; i < Count; i++)
            {
                if (_defs[i].Category == category) result[w++] = i;
            }
            return result;
        }

        private static void Add(TacticOptionDef[] table, int id, string name, TacticCategory category,
            string[] labels, byte defaultValue, string description)
        {
            TacticOptionDef def = new TacticOptionDef();
            def.Name = name;
            def.Category = category;
            def.Labels = labels;
            def.Default = defaultValue;
            def.Description = description;
            table[id] = def;
        }

        private static TacticOptionDef[] Build()
        {
            TacticOptionDef[] t = new TacticOptionDef[Count];

            // ---- Shape
            Add(t, Mentality, "Mentality", TacticCategory.Shape,
                new[] { "Very Defensive", "Defensive", "Balanced", "Attacking", "Very Attacking" }, 2,
                "The overall risk the team accepts in everything it does.");
            Add(t, TeamShape, "Team Shape", TacticCategory.Shape,
                new[] { "Very Structured", "Structured", "Balanced", "Fluid", "Very Fluid" }, 2,
                "How rigidly players hold their assigned duties. Fluid sides swap roles freely.");
            Add(t, DefensiveLine, "Defensive Line", TacticCategory.Shape,
                new[] { "Very Deep", "Deep", "Standard", "High", "Very High" }, 2,
                "How far up the pitch the back line holds its position.");
            Add(t, LineOfEngagement, "Line of Engagement", TacticCategory.Shape,
                new[] { "Very Deep", "Deep", "Standard", "High", "Very High" }, 2,
                "Where the team first challenges the ball carrier.");
            Add(t, TeamWidth, "Team Width", TacticCategory.Shape,
                new[] { "Very Narrow", "Narrow", "Standard", "Wide", "Very Wide" }, 2,
                "Baseline horizontal spread of the whole shape.");
            Add(t, Compactness, "Compactness", TacticCategory.Shape,
                new[] { "Very Loose", "Loose", "Standard", "Compact", "Very Compact" }, 2,
                "Vertical distance between the defensive and attacking lines.");
            Add(t, AttackingWidth, "Attacking Width", TacticCategory.Shape,
                new[] { "Very Narrow", "Narrow", "Standard", "Wide", "Very Wide" }, 2,
                "Spread when in possession in the opposition half.");
            Add(t, DefensiveWidth, "Defensive Width", TacticCategory.Shape,
                new[] { "Very Narrow", "Narrow", "Standard", "Wide", "Very Wide" }, 2,
                "Spread when defending. Narrow protects the centre and concedes the flanks.");

            // ---- Defending
            Add(t, DefensiveBlock, "Defensive Block", TacticCategory.Defending,
                new[] { "Low Block", "Mid Block", "High Block" }, 1,
                "Where the team sets its defensive shape without the ball.");
            Add(t, MarkingSystem, "Marking", TacticCategory.Defending,
                new[] { "Zonal", "Mixed", "Man" }, 0,
                "Zonal holds shape; man marking follows opponents out of position.");
            Add(t, TacklingIntensity, "Tackling", TacticCategory.Defending,
                new[] { "Conservative", "Normal", "Aggressive" }, 1,
                "How committed challenges are. Aggressive wins more balls and more cards.");
            Add(t, OffsideTrap, "Offside Trap", TacticCategory.Defending, OffOn, 0,
                "The back line steps up together to catch runners offside.");
            Add(t, TightMarking, "Tight Marking", TacticCategory.Defending, OffOn, 0,
                "Defenders stay close to their man, at the cost of being turned.");
            Add(t, ForceOutside, "Force Play Outside", TacticCategory.Defending, OffOn, 0,
                "Shepherd the ball carrier towards the touchline.");
            Add(t, TrapInside, "Trap Inside", TacticCategory.Defending, OffOn, 0,
                "Invite the ball into congested central areas and swarm it.");
            Add(t, DoubleUpOnWingers, "Double Up On Wingers", TacticCategory.Defending, OffOn, 0,
                "Full back and wide midfielder press wide opponents together.");
            Add(t, StayOnFeet, "Stay On Feet", TacticCategory.Defending, OffOn, 0,
                "Fewer slide tackles: less risk of being beaten, fewer balls won.");
            Add(t, MarkTheTargetMan, "Mark The Target Man", TacticCategory.Defending, OffOn, 0,
                "Assign a centre back to the opposition's aerial outlet.");
            Add(t, DropDeepOnLead, "Drop Deeper When Leading", TacticCategory.Defending, OffOn, 0,
                "Automatically lower the line once ahead.");
            Add(t, DefendCornersZonally, "Defend Corners Zonally", TacticCategory.Defending, OffOn, 1,
                "Zonal corner defending rather than man-for-man.");

            // ---- Pressing
            Add(t, PressingIntensity, "Pressing Intensity", TacticCategory.Pressing, FiveStep, 2,
                "How hard players close down. Drives stamina drain and space conceded behind.");
            Add(t, PressingTrigger, "Pressing Trigger", TacticCategory.Pressing,
                new[] { "Never", "Wide Areas", "After Loss", "Bad Touch", "Always" }, 2,
                "The cue that starts a press.");
            Add(t, CounterPress, "Counter-Press", TacticCategory.Pressing, OffOn, 0,
                "Swarm the ball immediately after losing it, rather than regrouping.");
            Add(t, PressTheGoalkeeper, "Press The Goalkeeper", TacticCategory.Pressing, OffOn, 0,
                "Forwards pressure the keeper in possession.");
            Add(t, PressingLine, "Pressing Line", TacticCategory.Pressing,
                new[] { "Own Third", "Middle Third", "Final Third" }, 1,
                "The zone in which pressing is allowed to start.");
            Add(t, HuntTheBall, "Hunt The Ball", TacticCategory.Pressing, OffOn, 0,
                "Nearest three players converge rather than just the closest.");
            Add(t, PressWideAreas, "Press Wide Areas", TacticCategory.Pressing, OffOn, 0,
                "Prioritise pressing on the flanks over the centre.");
            Add(t, PressAfterLoss, "Press Intensity After Loss", TacticCategory.Pressing, FiveStep, 2,
                "Extra pressing effort in the seconds after a turnover.");

            // ---- Possession
            Add(t, PassingDirectness, "Passing Directness", TacticCategory.Possession,
                new[] { "Very Short", "Short", "Mixed", "Direct", "Very Direct" }, 2,
                "Average length of pass the team looks for.");
            Add(t, Tempo, "Tempo", TacticCategory.Possession, FiveStep, 2,
                "How quickly the ball is moved on. High tempo means fewer touches, more errors.");
            Add(t, PassingRisk, "Passing Risk", TacticCategory.Possession,
                new[] { "Very Safe", "Safe", "Balanced", "Risky", "Very Risky" }, 2,
                "Willingness to attempt low-percentage passes that break lines.");
            Add(t, BuildFromGoalkeeper, "Build From Goalkeeper", TacticCategory.Possession,
                new[] { "Long", "Mixed", "Short" }, 1,
                "Whether the keeper plays out or goes long.");
            Add(t, BuildUpSpeed, "Build-Up Speed", TacticCategory.Possession, FiveStep, 2,
                "How fast the team progresses through the thirds.");
            Add(t, PossessionFocus, "Possession Focus", TacticCategory.Possession, FiveStep, 2,
                "Priority on keeping the ball versus progressing it.");
            Add(t, PlayThroughMiddle, "Play Through The Middle", TacticCategory.Possession, OffOn, 0,
                "Bias attacks into central channels.");
            Add(t, PlayDownLeft, "Play Down The Left", TacticCategory.Possession, OffOn, 0,
                "Bias attacks to the left flank.");
            Add(t, PlayDownRight, "Play Down The Right", TacticCategory.Possession, OffOn, 0,
                "Bias attacks to the right flank.");
            Add(t, SwitchPlay, "Switch Play", TacticCategory.Possession,
                new[] { "Rarely", "Sometimes", "Often" }, 1,
                "Frequency of long diagonal balls to the opposite flank.");
            Add(t, OverlapLeft, "Overlap Left", TacticCategory.Possession, OffOn, 0,
                "Left back runs beyond the winger.");
            Add(t, OverlapRight, "Overlap Right", TacticCategory.Possession, OffOn, 0,
                "Right back runs beyond the winger.");
            Add(t, UnderlapLeft, "Underlap Left", TacticCategory.Possession, OffOn, 0,
                "Left back runs inside the winger into the half-space.");
            Add(t, UnderlapRight, "Underlap Right", TacticCategory.Possession, OffOn, 0,
                "Right back runs inside the winger into the half-space.");
            Add(t, InvertedFullBacks, "Inverted Full Backs", TacticCategory.Possession, OffOn, 0,
                "Full backs tuck into midfield in possession.");
            Add(t, DropDeepPlaymaker, "Playmaker Drops Deep", TacticCategory.Possession, OffOn, 0,
                "The creative midfielder collects from the defenders.");
            Add(t, WorkBallIntoBox, "Work Ball Into Box", TacticCategory.Possession, OffOn, 0,
                "Refuse low-percentage shots in favour of a better opening.");
            Add(t, PlayOutOfDefence, "Play Out Of Defence", TacticCategory.Possession, OffOn, 0,
                "Insist on short build-up even under pressure.");

            // ---- Attacking
            Add(t, AttackingApproach, "Attacking Approach", TacticCategory.Attacking,
                new[] { "Counter-Attack", "Balanced", "Possession", "Direct" }, 1,
                "The team's primary route to goal.");
            Add(t, FinalThirdFocus, "Final Third Focus", TacticCategory.Attacking,
                new[] { "Wide", "Balanced", "Central" }, 1,
                "Where chances are manufactured.");
            Add(t, CrossFrequency, "Cross Frequency", TacticCategory.Attacking, FiveStep, 2,
                "How readily wide players deliver rather than continue.");
            Add(t, CrossType, "Cross Type", TacticCategory.Attacking,
                new[] { "Low", "Mixed", "High", "Cutback" }, 1,
                "The delivery wide players attempt.");
            Add(t, CrossTarget, "Cross Target", TacticCategory.Attacking,
                new[] { "Near Post", "Far Post", "Centre", "Mixed" }, 3,
                "Where crosses are aimed.");
            Add(t, ThroughBallFrequency, "Through Balls", TacticCategory.Attacking, FiveStep, 2,
                "How often players attempt to split the defence.");
            Add(t, ShootOnSight, "Shoot On Sight", TacticCategory.Attacking, FiveStep, 2,
                "Willingness to shoot from distance.");
            Add(t, RunsFromDeep, "Runs From Deep", TacticCategory.Attacking, FiveStep, 2,
                "Midfielders breaking beyond the forward line.");
            Add(t, TargetMan, "Target Man", TacticCategory.Attacking, OffOn, 0,
                "Route long balls to the strongest forward and play off him.");
            Add(t, FalseNine, "False Nine", TacticCategory.Attacking, OffOn, 0,
                "The striker drops into midfield, pulling centre backs out of position.");
            Add(t, InsideForwards, "Inside Forwards", TacticCategory.Attacking, OffOn, 0,
                "Wide attackers cut infield onto their stronger foot.");
            Add(t, HugTouchline, "Hug The Touchline", TacticCategory.Attacking, OffOn, 0,
                "Wide players stay chalk-on-boots to stretch the defence.");
            Add(t, EarlyCrosses, "Early Crosses", TacticCategory.Attacking, OffOn, 0,
                "Deliver from deep before the defence can set.");
            Add(t, HoldShapeInAttack, "Hold Shape In Attack", TacticCategory.Attacking, OffOn, 0,
                "Fewer bodies forward, better protection against the counter.");
            Add(t, TakeMoreRisks, "Take More Risks", TacticCategory.Attacking, OffOn, 0,
                "Everyone accepts lower-percentage actions across the board.");
            Add(t, LowCrosses, "Prefer Low Crosses", TacticCategory.Attacking, OffOn, 0,
                "Favour drilled deliveries over floated ones.");

            // ---- Transition
            Add(t, CounterAttackTrigger, "Counter-Attack", TacticCategory.Transition, FiveStep, 2,
                "How eagerly the team breaks the moment it wins the ball.");
            Add(t, CounterAttackSpeed, "Counter-Attack Speed", TacticCategory.Transition, FiveStep, 2,
                "How directly a counter is carried once started.");
            Add(t, DefensiveTransition, "Defensive Transition", TacticCategory.Transition,
                new[] { "Regroup", "Balanced", "Counter-Press" }, 1,
                "The reflex on losing the ball.");
            Add(t, RegroupOnLoss, "Regroup On Loss", TacticCategory.Transition, OffOn, 0,
                "Drop into shape immediately rather than chasing.");
            Add(t, GoalkeeperDistribution, "Keeper Distribution", TacticCategory.Transition,
                new[] { "Short", "Mixed", "Long", "Fast Throw" }, 1,
                "How the keeper restarts play.");
            Add(t, GoalkeeperSweeper, "Sweeper Keeper", TacticCategory.Transition,
                new[] { "Never", "Sometimes", "Often" }, 1,
                "How far the keeper leaves his line to cover the space behind.");
            Add(t, QuickFreeKicks, "Take Quick Free Kicks", TacticCategory.Transition, OffOn, 0,
                "Restart before the opposition is set.");
            Add(t, RecycleWhenBlocked, "Recycle When Blocked", TacticCategory.Transition, OffOn, 1,
                "Play backwards and rebuild rather than forcing it.");

            // ---- Set pieces
            Add(t, CornerDelivery, "Corner Delivery", TacticCategory.SetPieces,
                new[] { "Inswinging", "Outswinging", "Short", "Near Post", "Far Post" }, 0,
                "The corner routine.");
            Add(t, CornerBodiesInBox, "Bodies In The Box", TacticCategory.SetPieces, FiveStep, 2,
                "How many players attack a corner.");
            Add(t, CornerNearPostFlick, "Near Post Flick-On", TacticCategory.SetPieces, OffOn, 0,
                "Target a flick-on at the near post.");
            Add(t, FreeKickApproach, "Free Kicks", TacticCategory.SetPieces,
                new[] { "Shoot", "Cross", "Short" }, 1,
                "Preferred approach to attacking free kicks.");
            Add(t, PenaltyTakerChoice, "Penalty Taker", TacticCategory.SetPieces,
                new[] { "Best Finisher", "Best Composure", "Designated" }, 1,
                "How the penalty taker is chosen.");
            Add(t, ThrowInStyle, "Throw-Ins", TacticCategory.SetPieces,
                new[] { "Quick", "Safe", "Long" }, 0,
                "How throw-ins are taken.");
            Add(t, LongThrows, "Long Throws", TacticCategory.SetPieces, OffOn, 0,
                "Launch attacking throw-ins into the box.");
            Add(t, LeaveMenUpstairs, "Leave Men Upfield", TacticCategory.SetPieces,
                new[] { "None", "One", "Two" }, 1,
                "Players kept forward when defending set pieces.");
            Add(t, GoalkeeperJoinsCorners, "Keeper Joins Late Corners", TacticCategory.SetPieces, OffOn, 0,
                "Send the keeper up when chasing in the closing minutes.");
            Add(t, SetPieceVariation, "Routine Variation", TacticCategory.SetPieces,
                new[] { "Low", "Medium", "High" }, 1,
                "How much set-piece routines are mixed up.");

            // ---- Game management
            Add(t, Aggression, "Aggression", TacticCategory.Discipline, FiveStep, 2,
                "Physicality across the team. Higher means more fouls and cards.");
            Add(t, TimeWasting, "Time Wasting", TacticCategory.Discipline, FiveStep, 0,
                "Slowing the game down deliberately.");
            Add(t, ProtectTheLead, "Protect The Lead", TacticCategory.Discipline,
                new[] { "Never", "Late On", "Always" }, 1,
                "Shift to a conservative posture when ahead.");
            Add(t, ChaseTheGame, "Chase The Game", TacticCategory.Discipline,
                new[] { "Never", "Late On", "Always" }, 1,
                "Shift to an aggressive posture when behind.");
            Add(t, TacticalFouling, "Tactical Fouling", TacticCategory.Discipline,
                new[] { "Never", "Sometimes", "Often" }, 0,
                "Break up counters with cynical fouls, at the cost of cards.");
            Add(t, WasteTimeOnRestarts, "Slow Restarts", TacticCategory.Discipline, OffOn, 0,
                "Take longer over throw-ins, goal kicks and free kicks.");
            Add(t, RotateInCongestion, "Rotate In Congestion", TacticCategory.Discipline, OffOn, 1,
                "Rest key players automatically during fixture pile-ups.");
            Add(t, PlayForSetPieces, "Play For Set Pieces", TacticCategory.Discipline, OffOn, 0,
                "Invite contact in dangerous areas to win free kicks.");

            // Any option left unset would silently be a zero-step control on the tactics screen,
            // so fail loudly here rather than shipping a broken slider.
            for (int i = 0; i < Count; i++)
            {
                if (t[i].Labels == null)
                {
                    throw new InvalidOperationException("Tactic option " + i + " has no definition.");
                }
            }

            return t;
        }
    }
}
