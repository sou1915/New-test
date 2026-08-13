namespace Dugout.Data
{
    /// <summary>
    /// Visible attribute indices. Values are 1-20 stored as bytes, one contiguous block per player
    /// inside <see cref="PlayerTable"/>, so reading a whole player's technical profile is a single
    /// cache line rather than a pointer chase.
    /// </summary>
    public static class Attr
    {
        // --- Technical (0-13)
        public const int Corners = 0;
        public const int Crossing = 1;
        public const int Dribbling = 2;
        public const int Finishing = 3;
        public const int FirstTouch = 4;
        public const int FreeKicks = 5;
        public const int Heading = 6;
        public const int LongShots = 7;
        public const int LongThrows = 8;
        public const int Marking = 9;
        public const int Passing = 10;
        public const int Penalties = 11;
        public const int Tackling = 12;
        public const int Technique = 13;

        // --- Mental (14-27)
        public const int Aggression = 14;
        public const int Anticipation = 15;
        public const int Bravery = 16;
        public const int Composure = 17;
        public const int Concentration = 18;
        public const int Decisions = 19;
        public const int Determination = 20;
        public const int Flair = 21;
        public const int Leadership = 22;
        public const int OffTheBall = 23;
        public const int Positioning = 24;
        public const int Teamwork = 25;
        public const int Vision = 26;
        public const int WorkRate = 27;

        // --- Physical (28-35)
        public const int Acceleration = 28;
        public const int Agility = 29;
        public const int Balance = 30;
        public const int Jumping = 31;
        public const int NaturalFitness = 32;
        public const int Pace = 33;
        public const int Stamina = 34;
        public const int Strength = 35;

        // --- Goalkeeping (36-44)
        public const int AerialReach = 36;
        public const int CommandOfArea = 37;
        public const int Communication = 38;
        public const int Handling = 39;
        public const int Kicking = 40;
        public const int OneOnOnes = 41;
        public const int Reflexes = 42;
        public const int RushingOut = 43;
        public const int Throwing = 44;

        public const int Count = 45;

        public const int TechnicalStart = 0;
        public const int TechnicalEnd = 14;
        public const int MentalStart = 14;
        public const int MentalEnd = 28;
        public const int PhysicalStart = 28;
        public const int PhysicalEnd = 36;
        public const int GoalkeepingStart = 36;
        public const int GoalkeepingEnd = 45;

        public static readonly string[] Names =
        {
            "Corners", "Crossing", "Dribbling", "Finishing", "First Touch", "Free Kicks",
            "Heading", "Long Shots", "Long Throws", "Marking", "Passing", "Penalties",
            "Tackling", "Technique",
            "Aggression", "Anticipation", "Bravery", "Composure", "Concentration", "Decisions",
            "Determination", "Flair", "Leadership", "Off The Ball", "Positioning", "Teamwork",
            "Vision", "Work Rate",
            "Acceleration", "Agility", "Balance", "Jumping", "Natural Fitness", "Pace",
            "Stamina", "Strength",
            "Aerial Reach", "Command Of Area", "Communication", "Handling", "Kicking",
            "One On Ones", "Reflexes", "Rushing Out", "Throwing"
        };

        public static string Name(int index) { return Names[index]; }
    }

    /// <summary>
    /// Attributes the player never sees a number for. They drive development, injury and
    /// dressing-room behaviour, and scouting reports only ever hint at them.
    /// </summary>
    public static class Hidden
    {
        public const int Consistency = 0;
        public const int ImportantMatches = 1;
        public const int InjuryProneness = 2;
        public const int Versatility = 3;
        public const int Adaptability = 4;
        public const int Ambition = 5;
        public const int Loyalty = 6;
        public const int Pressure = 7;
        public const int Professionalism = 8;
        public const int Sportsmanship = 9;
        public const int Temperament = 10;
        public const int Controversy = 11;

        public const int Count = 12;

        public static readonly string[] Names =
        {
            "Consistency", "Important Matches", "Injury Proneness", "Versatility", "Adaptability",
            "Ambition", "Loyalty", "Pressure", "Professionalism", "Sportsmanship", "Temperament",
            "Controversy"
        };
    }

    /// <summary>
    /// Per-position attribute weightings. These convert a player's raw attributes into how good he
    /// actually is *in a given position*, which is what both the match engine and the squad screen
    /// need. A world-class winger deployed at centre-back should read as mediocre, and this is the
    /// table that makes that true rather than a special case somewhere in the UI.
    /// </summary>
    public static class RoleWeights
    {
        // Weight sets are sparse: only attributes that matter get a non-zero entry.
        private static readonly float[][] _weights = BuildWeights();

        public static float[] For(Position p)
        {
            return _weights[(int)p];
        }

        private static void Set(float[] w, int attr, float value)
        {
            w[attr] = value;
        }

        private static float[][] BuildWeights()
        {
            float[][] all = new float[Positions.Count][];
            for (int i = 0; i < Positions.Count; i++) all[i] = new float[Attr.Count];

            // Goalkeeper
            float[] gk = all[(int)Position.GK];
            Set(gk, Attr.Reflexes, 5f); Set(gk, Attr.Handling, 4f); Set(gk, Attr.AerialReach, 3f);
            Set(gk, Attr.CommandOfArea, 3f); Set(gk, Attr.OneOnOnes, 3f); Set(gk, Attr.Positioning, 3f);
            Set(gk, Attr.Concentration, 3f); Set(gk, Attr.Communication, 2f); Set(gk, Attr.Kicking, 2f);
            Set(gk, Attr.RushingOut, 2f); Set(gk, Attr.Throwing, 1.5f); Set(gk, Attr.Agility, 3f);
            Set(gk, Attr.Composure, 2f); Set(gk, Attr.Decisions, 2f); Set(gk, Attr.Anticipation, 2f);

            // Centre back
            float[] dc = all[(int)Position.DC];
            Set(dc, Attr.Marking, 5f); Set(dc, Attr.Tackling, 4.5f); Set(dc, Attr.Heading, 4f);
            Set(dc, Attr.Positioning, 4f); Set(dc, Attr.Strength, 3.5f); Set(dc, Attr.Jumping, 3f);
            Set(dc, Attr.Concentration, 3f); Set(dc, Attr.Anticipation, 3f); Set(dc, Attr.Bravery, 2.5f);
            Set(dc, Attr.Decisions, 2.5f); Set(dc, Attr.Composure, 2f); Set(dc, Attr.Pace, 2f);
            Set(dc, Attr.Acceleration, 1.5f); Set(dc, Attr.Passing, 1.5f); Set(dc, Attr.FirstTouch, 1f);

            // Full backs share a profile
            for (int i = 0; i < 2; i++)
            {
                float[] fb = all[i == 0 ? (int)Position.DL : (int)Position.DR];
                Set(fb, Attr.Marking, 3.5f); Set(fb, Attr.Tackling, 3.5f); Set(fb, Attr.Positioning, 3f);
                Set(fb, Attr.Pace, 3.5f); Set(fb, Attr.Acceleration, 3f); Set(fb, Attr.Stamina, 3.5f);
                Set(fb, Attr.WorkRate, 3f); Set(fb, Attr.Crossing, 2.5f); Set(fb, Attr.Anticipation, 2.5f);
                Set(fb, Attr.Concentration, 2.5f); Set(fb, Attr.Teamwork, 2f); Set(fb, Attr.Passing, 2f);
                Set(fb, Attr.FirstTouch, 1.5f); Set(fb, Attr.Dribbling, 1.5f); Set(fb, Attr.Decisions, 2f);
            }

            // Wing backs: everything a full back needs, pushed further forward
            for (int i = 0; i < 2; i++)
            {
                float[] wb = all[i == 0 ? (int)Position.WBL : (int)Position.WBR];
                Set(wb, Attr.Stamina, 4.5f); Set(wb, Attr.Pace, 4f); Set(wb, Attr.Acceleration, 3.5f);
                Set(wb, Attr.WorkRate, 4f); Set(wb, Attr.Crossing, 3.5f); Set(wb, Attr.Tackling, 3f);
                Set(wb, Attr.Marking, 2.5f); Set(wb, Attr.Dribbling, 2.5f); Set(wb, Attr.Teamwork, 2.5f);
                Set(wb, Attr.Positioning, 2f); Set(wb, Attr.OffTheBall, 2f); Set(wb, Attr.Passing, 2f);
                Set(wb, Attr.FirstTouch, 2f); Set(wb, Attr.Anticipation, 2f); Set(wb, Attr.Decisions, 2f);
            }

            // Defensive midfielder
            float[] dm = all[(int)Position.DM];
            Set(dm, Attr.Tackling, 4f); Set(dm, Attr.Positioning, 4f); Set(dm, Attr.Anticipation, 3.5f);
            Set(dm, Attr.Marking, 3.5f); Set(dm, Attr.Passing, 3.5f); Set(dm, Attr.Teamwork, 3.5f);
            Set(dm, Attr.WorkRate, 3.5f); Set(dm, Attr.Stamina, 3f); Set(dm, Attr.Decisions, 3f);
            Set(dm, Attr.Concentration, 3f); Set(dm, Attr.Strength, 2.5f); Set(dm, Attr.FirstTouch, 2.5f);
            Set(dm, Attr.Composure, 2.5f); Set(dm, Attr.Aggression, 2f); Set(dm, Attr.Vision, 2f);

            // Central midfielder
            float[] mc = all[(int)Position.MC];
            Set(mc, Attr.Passing, 4.5f); Set(mc, Attr.Vision, 3.5f); Set(mc, Attr.Decisions, 3.5f);
            Set(mc, Attr.FirstTouch, 3.5f); Set(mc, Attr.Technique, 3f); Set(mc, Attr.Teamwork, 3f);
            Set(mc, Attr.WorkRate, 3f); Set(mc, Attr.Stamina, 3f); Set(mc, Attr.Composure, 3f);
            Set(mc, Attr.Anticipation, 2.5f); Set(mc, Attr.OffTheBall, 2.5f); Set(mc, Attr.Tackling, 2f);
            Set(mc, Attr.Positioning, 2f); Set(mc, Attr.Dribbling, 2f); Set(mc, Attr.LongShots, 1.5f);

            // Wide midfielders
            for (int i = 0; i < 2; i++)
            {
                float[] wm = all[i == 0 ? (int)Position.ML : (int)Position.MR];
                Set(wm, Attr.Crossing, 3.5f); Set(wm, Attr.Dribbling, 3.5f); Set(wm, Attr.Pace, 3.5f);
                Set(wm, Attr.Stamina, 3.5f); Set(wm, Attr.WorkRate, 3f); Set(wm, Attr.Acceleration, 3f);
                Set(wm, Attr.Passing, 3f); Set(wm, Attr.Technique, 2.5f); Set(wm, Attr.FirstTouch, 2.5f);
                Set(wm, Attr.OffTheBall, 2.5f); Set(wm, Attr.Teamwork, 2.5f); Set(wm, Attr.Decisions, 2f);
                Set(wm, Attr.Tackling, 1.5f); Set(wm, Attr.Flair, 1.5f); Set(wm, Attr.Agility, 2f);
            }

            // Wingers (AML/AMR): more end product, less defensive duty
            for (int i = 0; i < 2; i++)
            {
                float[] w = all[i == 0 ? (int)Position.AML : (int)Position.AMR];
                Set(w, Attr.Dribbling, 4.5f); Set(w, Attr.Pace, 4f); Set(w, Attr.Acceleration, 4f);
                Set(w, Attr.Technique, 3.5f); Set(w, Attr.Crossing, 3f); Set(w, Attr.Agility, 3f);
                Set(w, Attr.FirstTouch, 3f); Set(w, Attr.Flair, 3f); Set(w, Attr.OffTheBall, 3f);
                Set(w, Attr.Finishing, 2.5f); Set(w, Attr.Balance, 2.5f); Set(w, Attr.Passing, 2.5f);
                Set(w, Attr.Decisions, 2f); Set(w, Attr.Composure, 2f); Set(w, Attr.Stamina, 2f);
            }

            // Attacking midfielder
            float[] am = all[(int)Position.AMC];
            Set(am, Attr.Vision, 4.5f); Set(am, Attr.Passing, 4f); Set(am, Attr.Technique, 4f);
            Set(am, Attr.FirstTouch, 4f); Set(am, Attr.Decisions, 3.5f); Set(am, Attr.Flair, 3f);
            Set(am, Attr.Dribbling, 3f); Set(am, Attr.OffTheBall, 3f); Set(am, Attr.Composure, 3f);
            Set(am, Attr.LongShots, 2.5f); Set(am, Attr.Finishing, 2.5f); Set(am, Attr.Anticipation, 2.5f);
            Set(am, Attr.Agility, 2f); Set(am, Attr.Balance, 2f); Set(am, Attr.Teamwork, 1.5f);

            // Striker
            float[] st = all[(int)Position.ST];
            Set(st, Attr.Finishing, 5f); Set(st, Attr.OffTheBall, 4.5f); Set(st, Attr.Composure, 4f);
            Set(st, Attr.FirstTouch, 3.5f); Set(st, Attr.Anticipation, 3.5f); Set(st, Attr.Acceleration, 3f);
            Set(st, Attr.Pace, 3f); Set(st, Attr.Technique, 3f); Set(st, Attr.Heading, 2.5f);
            Set(st, Attr.Strength, 2.5f); Set(st, Attr.Dribbling, 2.5f); Set(st, Attr.Decisions, 2.5f);
            Set(st, Attr.Jumping, 2f); Set(st, Attr.Balance, 2f); Set(st, Attr.LongShots, 1.5f);

            return all;
        }
    }
}
