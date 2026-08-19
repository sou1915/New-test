using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>What a player is doing right now. The presentation layer maps these onto animation.</summary>
    public enum PlayerAction : byte
    {
        Idle = 0,
        Walk = 1,
        Jog = 2,
        Sprint = 3,
        Pass = 4,
        LongPass = 5,
        Cross = 6,
        Shoot = 7,
        Volley = 8,
        Header = 9,
        Dribble = 10,
        Tackle = 11,
        SlideTackle = 12,
        Clear = 13,
        Block = 14,
        Trap = 15,
        Shield = 16,
        Celebrate = 17,
        Down = 18,
        Dive = 19,
        Catch = 20,
        Punch = 21,
        Throw = 22,
        KickOut = 23,
        Foul = 24,
        Appeal = 25
    }

    /// <summary>
    /// A footballer as the match sees him: a position, a velocity, and the handful of attributes
    /// that matter, unpacked from the byte tables into floats once at kick-off.
    ///
    /// Unpacking matters: the brain reads a dozen attributes per player per decision, and going
    /// back to <see cref="PlayerTable"/> each time would be a byte-array index plus a conversion,
    /// thousands of times a second, on a phone.
    /// </summary>
    public sealed class MatchPlayer
    {
        public int PlayerId;
        public int Side;
        public int Slot;
        public Position Position;
        public int Role;
        public Duty Duty;

        public Vec2 Pos;
        public Vec2 Velocity;
        public Vec2 Target;
        public float Facing;

        public bool OnPitch;
        public bool IsGoalkeeper;
        public bool SentOff;

        /// <summary>Live stamina, 0..100. Falls during the match and is written back at full time.</summary>
        public float Stamina;
        public float Sharpness;
        public float Morale;

        /// <summary>Set when the player picks up a knock; he plays on at reduced effectiveness.</summary>
        public bool Hobbling;

        public float Rating;
        public float MinutesPlayed;
        public float DistanceCovered;

        public int Goals;
        public int Assists;
        public int Shots;
        public int ShotsOnTarget;
        public int Passes;
        public int PassesCompleted;
        public int KeyPasses;
        public int Crosses;
        public int Dribbles;
        public int Tackles;
        public int TacklesWon;
        public int Interceptions;
        public int Blocks;
        public int Clearances;
        public int Fouls;
        public int FoulsSuffered;
        public int Saves;
        public int Offsides;
        public int YellowCards;
        public bool RedCard;
        public float ExpectedGoals;
        public float ExpectedAssists;

        /// <summary>Index of the opponent this player is currently responsible for, or -1.</summary>
        public int MarkTarget = -1;

        public PlayerAction Action;
        public float ActionTimer;

        /// <summary>Seconds this player has been in possession; drives when a decision is forced.</summary>
        public float TimeOnBall;

        /// <summary>Coarse heatmap, 8 columns by 12 rows, accumulated once a second.</summary>
        public readonly ushort[] Heat = new ushort[HeatColumns * HeatRows];
        public const int HeatColumns = 8;
        public const int HeatRows = 12;

        // ---- cached attributes, 0..20 as floats
        public float Pace;
        public float Acceleration;
        public float Agility;
        public float Balance;
        public float StaminaAttr;
        public float NaturalFitness;
        public float Strength;
        public float Jumping;
        public float Passing;
        public float Technique;
        public float FirstTouch;
        public float Vision;
        public float Decisions;
        public float Composure;
        public float Anticipation;
        public float Concentration;
        public float OffTheBall;
        public float Positioning;
        public float Marking;
        public float Tackling;
        public float Aggression;
        public float Bravery;
        public float WorkRate;
        public float Teamwork;
        public float Finishing;
        public float LongShots;
        public float Heading;
        public float Crossing;
        public float Dribbling;
        public float Flair;
        public float Reflexes;
        public float Handling;
        public float AerialReach;
        public float CommandOfArea;
        public float OneOnOnes;
        public float RushingOut;
        public float Kicking;
        public float Throwing;

        public float Ability;
        public Foot PreferredFoot;
        public int TraitFlags;

        /// <summary>Top speed in metres per second, derived from pace and current condition.</summary>
        public float TopSpeed
        {
            get
            {
                float basis = 5.2f + Pace * 0.155f;
                float fatigue = 0.72f + 0.28f * MathX.Clamp01(Stamina / 100f);
                float knock = Hobbling ? 0.82f : 1f;
                return basis * fatigue * knock;
            }
        }

        public float AccelerationRate
        {
            get { return 4.0f + Acceleration * 0.24f; }
        }

        public bool HasTrait(Trait t)
        {
            return (TraitFlags & (int)t) != 0;
        }

        public void LoadFrom(PlayerTable players, int player)
        {
            PlayerId = player;

            Pace = players.GetAttr(player, Attr.Pace);
            Acceleration = players.GetAttr(player, Attr.Acceleration);
            Agility = players.GetAttr(player, Attr.Agility);
            Balance = players.GetAttr(player, Attr.Balance);
            StaminaAttr = players.GetAttr(player, Attr.Stamina);
            NaturalFitness = players.GetAttr(player, Attr.NaturalFitness);
            Strength = players.GetAttr(player, Attr.Strength);
            Jumping = players.GetAttr(player, Attr.Jumping);
            Passing = players.GetAttr(player, Attr.Passing);
            Technique = players.GetAttr(player, Attr.Technique);
            FirstTouch = players.GetAttr(player, Attr.FirstTouch);
            Vision = players.GetAttr(player, Attr.Vision);
            Decisions = players.GetAttr(player, Attr.Decisions);
            Composure = players.GetAttr(player, Attr.Composure);
            Anticipation = players.GetAttr(player, Attr.Anticipation);
            Concentration = players.GetAttr(player, Attr.Concentration);
            OffTheBall = players.GetAttr(player, Attr.OffTheBall);
            Positioning = players.GetAttr(player, Attr.Positioning);
            Marking = players.GetAttr(player, Attr.Marking);
            Tackling = players.GetAttr(player, Attr.Tackling);
            Aggression = players.GetAttr(player, Attr.Aggression);
            Bravery = players.GetAttr(player, Attr.Bravery);
            WorkRate = players.GetAttr(player, Attr.WorkRate);
            Teamwork = players.GetAttr(player, Attr.Teamwork);
            Finishing = players.GetAttr(player, Attr.Finishing);
            LongShots = players.GetAttr(player, Attr.LongShots);
            Heading = players.GetAttr(player, Attr.Heading);
            Crossing = players.GetAttr(player, Attr.Crossing);
            Dribbling = players.GetAttr(player, Attr.Dribbling);
            Flair = players.GetAttr(player, Attr.Flair);
            Reflexes = players.GetAttr(player, Attr.Reflexes);
            Handling = players.GetAttr(player, Attr.Handling);
            AerialReach = players.GetAttr(player, Attr.AerialReach);
            CommandOfArea = players.GetAttr(player, Attr.CommandOfArea);
            OneOnOnes = players.GetAttr(player, Attr.OneOnOnes);
            RushingOut = players.GetAttr(player, Attr.RushingOut);
            Kicking = players.GetAttr(player, Attr.Kicking);
            Throwing = players.GetAttr(player, Attr.Throwing);

            PreferredFoot = (Foot)players.Foot[player];
            TraitFlags = players.TraitFlags[player];
            Stamina = players.Condition[player];
            Sharpness = players.Sharpness[player];
            Morale = players.Morale[player];
            Ability = players.CurrentAbility[player];
        }

        public void ResetForMatch()
        {
            Velocity = Vec2.Zero;
            OnPitch = false;
            SentOff = false;
            Hobbling = false;
            Rating = 6.5f;
            MinutesPlayed = 0f;
            DistanceCovered = 0f;
            Goals = 0; Assists = 0; Shots = 0; ShotsOnTarget = 0;
            Passes = 0; PassesCompleted = 0; KeyPasses = 0; Crosses = 0; Dribbles = 0;
            Tackles = 0; TacklesWon = 0; Interceptions = 0; Blocks = 0; Clearances = 0;
            Fouls = 0; FoulsSuffered = 0; Saves = 0; Offsides = 0;
            YellowCards = 0; RedCard = false;
            ExpectedGoals = 0f; ExpectedAssists = 0f;
            MarkTarget = -1;
            Action = PlayerAction.Idle;
            ActionTimer = 0f;
            TimeOnBall = 0f;
            for (int i = 0; i < Heat.Length; i++) Heat[i] = 0;
        }

        public void RecordHeat()
        {
            int column = MathX.Clamp((int)(Pos.X / Pitch.Width * HeatColumns), 0, HeatColumns - 1);
            int row = MathX.Clamp((int)(Pos.Y / Pitch.Length * HeatRows), 0, HeatRows - 1);
            int index = row * HeatColumns + column;
            if (Heat[index] < ushort.MaxValue) Heat[index]++;
        }

        /// <summary>
        /// Adjusts the match rating. Ratings drift towards the mean rather than jumping, so a
        /// single tackle does not swing a performance.
        /// </summary>
        public void AdjustRating(float delta)
        {
            Rating = MathX.Clamp(Rating + delta, 1f, 10f);
        }
    }
}
