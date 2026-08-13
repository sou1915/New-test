namespace Dugout.Data
{
    /// <summary>
    /// Pitch positions. Ordered back-to-front so comparisons like "is this player further forward
    /// than that one" are a straight int compare, and so formation slots sort naturally.
    /// </summary>
    public enum Position : byte
    {
        GK = 0,
        DL = 1,
        DC = 2,
        DR = 3,
        WBL = 4,
        WBR = 5,
        DM = 6,
        ML = 7,
        MC = 8,
        MR = 9,
        AML = 10,
        AMC = 11,
        AMR = 12,
        ST = 13
    }

    public static class Positions
    {
        public const int Count = 14;

        public static readonly string[] Short =
        {
            "GK", "DL", "DC", "DR", "WBL", "WBR", "DM", "ML", "MC", "MR", "AML", "AMC", "AMR", "ST"
        };

        public static readonly string[] Long =
        {
            "Goalkeeper", "Left Back", "Centre Back", "Right Back", "Left Wing Back",
            "Right Wing Back", "Defensive Midfielder", "Left Midfielder", "Central Midfielder",
            "Right Midfielder", "Left Winger", "Attacking Midfielder", "Right Winger", "Striker"
        };

        /// <summary>0 keeper, 1 defence, 2 midfield, 3 attack. Drives sorting and squad grouping.</summary>
        public static readonly byte[] Band = { 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3 };

        public static string Name(Position p) { return Short[(int)p]; }
        public static string FullName(Position p) { return Long[(int)p]; }
        public static int BandOf(Position p) { return Band[(int)p]; }
        public static bool IsGoalkeeper(Position p) { return p == Position.GK; }
    }

    public enum Foot : byte
    {
        Right = 0,
        Left = 1,
        Both = 2
    }

    /// <summary>
    /// Where a player sits in the squad hierarchy. Drives playing-time expectations, which drive
    /// morale, which drives transfer requests — this one byte starts a lot of stories.
    /// </summary>
    public enum SquadStatus : byte
    {
        Star = 0,
        Important = 1,
        Rotation = 2,
        Squad = 3,
        Fringe = 4,
        Youth = 5
    }

    public enum PlayerStatus : byte
    {
        Active = 0,
        Retired = 1,
        FreeAgent = 2,
        OnLoan = 3
    }

    /// <summary>Personality traits as flags: a player can hold several at once.</summary>
    [System.Flags]
    public enum Trait : int
    {
        None = 0,
        Professional = 1 << 0,
        Leader = 1 << 1,
        Ambitious = 1 << 2,
        Loyal = 1 << 3,
        Aggressive = 1 << 4,
        TeamPlayer = 1 << 5,
        Individualist = 1 << 6,
        MediaFriendly = 1 << 7,
        Quiet = 1 << 8,
        PressurePerformer = 1 << 9,
        BigGamePlayer = 1 << 10,
        InjuryProne = 1 << 11,
        Consistent = 1 << 12,
        Unpredictable = 1 << 13,
        Temperamental = 1 << 14,
        Mentor = 1 << 15,
        Perfectionist = 1 << 16,
        Resilient = 1 << 17,
        Homesick = 1 << 18,
        Determined = 1 << 19
    }

    public static class Traits
    {
        public static readonly Trait[] All =
        {
            Trait.Professional, Trait.Leader, Trait.Ambitious, Trait.Loyal, Trait.Aggressive,
            Trait.TeamPlayer, Trait.Individualist, Trait.MediaFriendly, Trait.Quiet,
            Trait.PressurePerformer, Trait.BigGamePlayer, Trait.InjuryProne, Trait.Consistent,
            Trait.Unpredictable, Trait.Temperamental, Trait.Mentor, Trait.Perfectionist,
            Trait.Resilient, Trait.Homesick, Trait.Determined
        };

        public static string Name(Trait t)
        {
            switch (t)
            {
                case Trait.Professional: return "Professional";
                case Trait.Leader: return "Leader";
                case Trait.Ambitious: return "Ambitious";
                case Trait.Loyal: return "Loyal";
                case Trait.Aggressive: return "Aggressive";
                case Trait.TeamPlayer: return "Team Player";
                case Trait.Individualist: return "Individualist";
                case Trait.MediaFriendly: return "Media Friendly";
                case Trait.Quiet: return "Quiet";
                case Trait.PressurePerformer: return "Performs Under Pressure";
                case Trait.BigGamePlayer: return "Big Game Player";
                case Trait.InjuryProne: return "Injury Prone";
                case Trait.Consistent: return "Consistent";
                case Trait.Unpredictable: return "Unpredictable";
                case Trait.Temperamental: return "Temperamental";
                case Trait.Mentor: return "Mentor";
                case Trait.Perfectionist: return "Perfectionist";
                case Trait.Resilient: return "Resilient";
                case Trait.Homesick: return "Homesick";
                case Trait.Determined: return "Determined";
                default: return "";
            }
        }

        public static string Describe(Trait t)
        {
            switch (t)
            {
                case Trait.Professional: return "Trains hard, ages well, rarely a dressing-room problem.";
                case Trait.Leader: return "Lifts team-mates around him; a natural captain.";
                case Trait.Ambitious: return "Wants trophies and will agitate if the club stalls.";
                case Trait.Loyal: return "Reluctant to leave, cheaper to renew.";
                case Trait.Aggressive: return "Commits to tackles; collects cards.";
                case Trait.TeamPlayer: return "Follows instructions, holds shape.";
                case Trait.Individualist: return "Backs himself; shoots and dribbles more than told.";
                case Trait.MediaFriendly: return "Handles press attention without damage.";
                case Trait.Quiet: return "Little influence on the dressing room either way.";
                case Trait.PressurePerformer: return "Holds his level when the stakes rise.";
                case Trait.BigGamePlayer: return "Raises his level in derbies and finals.";
                case Trait.InjuryProne: return "Breaks down more often than his fitness suggests.";
                case Trait.Consistent: return "Delivers close to his rating most weeks.";
                case Trait.Unpredictable: return "Match-winner or passenger, rarely in between.";
                case Trait.Temperamental: return "Morale swings hard on results and selection.";
                case Trait.Mentor: return "Accelerates the development of young team-mates.";
                case Trait.Perfectionist: return "Demanding of himself; slow to accept a squad role.";
                case Trait.Resilient: return "Recovers quickly from setbacks and poor runs.";
                case Trait.Homesick: return "Unsettles abroad, thrives near home.";
                case Trait.Determined: return "Trains through adversity; better development curve.";
                default: return "";
            }
        }
    }

    public enum InjuryType : byte
    {
        None = 0,
        Knock = 1,
        Fatigue = 2,
        Muscle = 3,
        Hamstring = 4,
        Groin = 5,
        Ankle = 6,
        Knee = 7,
        Back = 8,
        Shoulder = 9,
        Head = 10,
        Fracture = 11,
        CruciateLigament = 12
    }

    public static class Injuries
    {
        public static readonly string[] Names =
        {
            "Fit", "Knock", "Fatigue", "Muscle Strain", "Hamstring Injury", "Groin Strain",
            "Ankle Injury", "Knee Injury", "Back Injury", "Shoulder Injury", "Head Injury",
            "Fracture", "Cruciate Ligament Damage"
        };

        /// <summary>Typical lay-off in days, before per-player modifiers.</summary>
        public static readonly short[] BaseDays =
        {
            0, 4, 3, 14, 28, 18, 21, 70, 16, 24, 8, 84, 240
        };

        /// <summary>Relative likelihood weight when an injury is rolled.</summary>
        public static readonly float[] Weight =
        {
            0f, 34f, 18f, 16f, 9f, 6f, 6f, 3f, 3f, 2f, 2f, 1.2f, 0.4f
        };

        public static string Name(InjuryType t) { return Names[(int)t]; }
        public static bool IsSerious(InjuryType t) { return BaseDays[(int)t] >= 28; }
    }

    /// <summary>How an AI board or director of football behaves at the negotiating table.</summary>
    public enum NegotiationStyle : byte
    {
        Balanced = 0,
        Hardline = 1,
        Businesslike = 2,
        Desperate = 3,
        Opportunistic = 4,
        Selling = 5
    }

    public enum ClubPhilosophy : byte
    {
        Balanced = 0,
        YouthFirst = 1,
        BuyBig = 2,
        Developmental = 3,
        Community = 4,
        Sustainable = 5
    }

    public enum CompetitionKind : byte
    {
        League = 0,
        DomesticCup = 1,
        LeagueCup = 2,
        SuperCup = 3,
        Continental = 4,
        ContinentalSecondary = 5,
        International = 6,
        Youth = 7
    }

    public enum Confederation : byte
    {
        Europe = 0,
        SouthAmerica = 1,
        Africa = 2,
        Asia = 3,
        NorthAmerica = 4,
        Oceania = 5
    }

    public static class Confederations
    {
        public static readonly string[] Names =
        {
            "Europe", "South America", "Africa", "Asia", "North America", "Oceania"
        };

        public static readonly string[] ContinentalCupNames =
        {
            "Champions Trophy", "Copa Continental", "African Champions Cup",
            "Asian Champions Cup", "CONCACAF Champions Cup", "Oceania Club Cup"
        };

        public const int Count = 6;
    }

    public enum StaffRole : byte
    {
        AssistantManager = 0,
        Coach = 1,
        GoalkeepingCoach = 2,
        FitnessCoach = 3,
        Scout = 4,
        Physio = 5,
        Analyst = 6,
        YouthCoach = 7,
        DirectorOfFootball = 8,
        Manager = 9
    }

    public static class StaffRoles
    {
        public static readonly string[] Names =
        {
            "Assistant Manager", "Coach", "Goalkeeping Coach", "Fitness Coach", "Scout",
            "Physio", "Analyst", "Youth Coach", "Director of Football", "Manager"
        };

        public const int Count = 10;
    }

    /// <summary>
    /// How much CPU a given competition is worth this week. The world has 100+ leagues; only the
    /// ones the player can see get expensive treatment. See WorldSimulation.
    /// </summary>
    public enum SimulationTier : byte
    {
        /// <summary>The match the player is watching: full 3D-backed tick simulation.</summary>
        Live = 0,
        /// <summary>Player's own league: possession-model statistical simulation, full stats.</summary>
        Detailed = 1,
        /// <summary>Competitions the player can qualify for: reduced statistical model.</summary>
        Medium = 2,
        /// <summary>Everything else: closed-form result generation from team strength.</summary>
        Background = 3
    }
}
