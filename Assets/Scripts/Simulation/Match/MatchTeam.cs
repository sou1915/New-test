using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>Team totals for one match. Everything the analysis screen shows comes from here.</summary>
    public sealed class MatchStats
    {
        public float PossessionSeconds;
        public int Passes;
        public int PassesCompleted;
        public int Shots;
        public int ShotsOnTarget;
        public int ShotsBlocked;
        public float ExpectedGoals;
        public int Corners;
        public int Offsides;
        public int Fouls;
        public int YellowCards;
        public int RedCards;
        public int Tackles;
        public int TacklesWon;
        public int Interceptions;
        public int Clearances;
        public int Blocks;
        public int Saves;
        public int Crosses;
        public int CrossesCompleted;
        public int Dribbles;
        public int DribblesCompleted;
        public float DistanceCovered;
        public int BigChances;
        public int BigChancesMissed;

        /// <summary>Time spent with the ball in the attacking third — a good proxy for territory.</summary>
        public float FinalThirdSeconds;

        public void Reset()
        {
            PossessionSeconds = 0f;
            Passes = 0; PassesCompleted = 0;
            Shots = 0; ShotsOnTarget = 0; ShotsBlocked = 0;
            ExpectedGoals = 0f;
            Corners = 0; Offsides = 0; Fouls = 0;
            YellowCards = 0; RedCards = 0;
            Tackles = 0; TacklesWon = 0; Interceptions = 0;
            Clearances = 0; Blocks = 0; Saves = 0;
            Crosses = 0; CrossesCompleted = 0;
            Dribbles = 0; DribblesCompleted = 0;
            DistanceCovered = 0f;
            BigChances = 0; BigChancesMissed = 0;
            FinalThirdSeconds = 0f;
        }

        public float PassAccuracy
        {
            get { return Passes <= 0 ? 0f : (float)PassesCompleted / Passes; }
        }
    }

    /// <summary>
    /// One side in a match: its eleven, its bench, its tactics and the model derived from them.
    /// Holds no rendering state whatsoever.
    /// </summary>
    public sealed class MatchTeam
    {
        public int Side;
        public int ClubId;
        public string Name;

        public TeamTactics Tactics;
        public readonly TacticalModel Model = new TacticalModel();

        /// <summary>Eleven on the pitch, indexed by formation slot. Entries may be null before setup.</summary>
        public readonly MatchPlayer[] OnPitch = new MatchPlayer[Formation.SlotCount];

        /// <summary>Everyone available, starters and substitutes alike.</summary>
        public readonly List<MatchPlayer> Squad = new List<MatchPlayer>(20);

        public readonly MatchStats Stats = new MatchStats();

        public int Score;
        public int SubsUsed;
        public int SubsAllowed = 5;

        /// <summary>
        /// Dressing-room chemistry, 0 to 1 with 0.5 neutral. Supplied by the caller so the match
        /// engine stays independent of the relationship system; it only consumes the number.
        /// </summary>
        public float Chemistry = 0.5f;

        /// <summary>True while the team is attacking towards Y = Pitch.Length.</summary>
        public bool AttackingPositiveY;

        public MatchSituation Situation;

        /// <summary>Set while the team is in a counter-attacking transition.</summary>
        public float CounterAttackTimer;

        /// <summary>Seconds since possession was lost, for counter-pressing windows.</summary>
        public float TimeSinceLoss = 999f;

        public int PlayersOnPitch
        {
            get
            {
                int count = 0;
                for (int i = 0; i < OnPitch.Length; i++)
                {
                    if (OnPitch[i] != null && OnPitch[i].OnPitch) count++;
                }
                return count;
            }
        }

        public MatchPlayer Goalkeeper
        {
            get
            {
                for (int i = 0; i < OnPitch.Length; i++)
                {
                    MatchPlayer p = OnPitch[i];
                    if (p != null && p.OnPitch && p.IsGoalkeeper) return p;
                }
                return null;
            }
        }

        /// <summary>The goal this team is attacking.</summary>
        public Vec2 AttackingGoal
        {
            get { return Pitch.GoalCentre(AttackingPositiveY); }
        }

        /// <summary>The goal this team is defending.</summary>
        public Vec2 DefendingGoal
        {
            get { return Pitch.GoalCentre(!AttackingPositiveY); }
        }

        /// <summary>
        /// Converts a tactical Y (always measured from the team's own goal) into pitch space,
        /// which is what lets one formation definition serve both sides.
        /// </summary>
        public float ToPitchY(float ownHalfY)
        {
            return AttackingPositiveY ? ownHalfY : Pitch.Length - ownHalfY;
        }

        public float ToPitchX(float slotX)
        {
            return AttackingPositiveY ? slotX : Pitch.Width - slotX;
        }

        public Vec2 ToPitch(Vec2 tacticalPosition)
        {
            return new Vec2(ToPitchX(tacticalPosition.X), ToPitchY(tacticalPosition.Y));
        }

        /// <summary>How far up the pitch this team's deepest outfield player is, in pitch space.</summary>
        public float DefensiveLinePitchY()
        {
            float extreme = AttackingPositiveY ? float.MaxValue : float.MinValue;
            bool found = false;

            for (int i = 0; i < OnPitch.Length; i++)
            {
                MatchPlayer p = OnPitch[i];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                found = true;
                if (AttackingPositiveY) extreme = MathX.Min(extreme, p.Pos.Y);
                else extreme = MathX.Max(extreme, p.Pos.Y);
            }

            if (!found) return AttackingPositiveY ? 20f : Pitch.Length - 20f;
            return extreme;
        }

        public void ResetForMatch()
        {
            Score = 0;
            SubsUsed = 0;
            Stats.Reset();
            CounterAttackTimer = 0f;
            TimeSinceLoss = 999f;
            Situation = MatchSituation.Neutral();

            for (int i = 0; i < Squad.Count; i++) Squad[i].ResetForMatch();
        }

        public MatchPlayer FindBySlot(int slot)
        {
            if (slot < 0 || slot >= OnPitch.Length) return null;
            return OnPitch[slot];
        }

        public MatchPlayer FindByPlayerId(int playerId)
        {
            for (int i = 0; i < Squad.Count; i++)
            {
                if (Squad[i].PlayerId == playerId) return Squad[i];
            }
            return null;
        }

        /// <summary>Rebuilds the tactical model — called on any tactical change and when the score moves.</summary>
        public void RefreshModel(int minutesPlayed, int goalDifference)
        {
            Situation.MinutesPlayed = minutesPlayed;
            Situation.GoalDifference = goalDifference;
            Situation.PlayersOnPitch = PlayersOnPitch;
            Model.Rebuild(Tactics, Situation);
        }
    }
}
