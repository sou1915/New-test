using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Simulation
{
    public enum TimelineKind : byte
    {
        Goal = 0,
        FormationChange = 1,
        InstructionChange = 2,
        Substitution = 3,
        MentalityShift = 4,
        OpponentChange = 5,
        RedCard = 6,
        PressingShift = 7
    }

    public struct TimelineEntry
    {
        public float Time;
        public TimelineKind Kind;
        public int Side;
        public string Text;

        /// <summary>Team stats at the moment of the change, used to measure what it did.</summary>
        public float HomeExpectedGoals;
        public float AwayExpectedGoals;
        public int HomeShots;
        public int AwayShots;
        public float HomePossession;
        public float AwayPossession;

        public int Minute { get { return (int)(Time / 60f) + 1; } }
    }

    /// <summary>
    /// Records the tactical story of the match and, afterwards, tries to explain it.
    ///
    /// Each entry snapshots both teams' numbers at the moment it happened, so the analysis can say
    /// what actually changed after a decision rather than asserting a generic platitude.
    /// </summary>
    public sealed class TacticalTimeline
    {
        public readonly List<TimelineEntry> Entries = new List<TimelineEntry>(64);

        private MatchEngine _engine;

        public void Attach(MatchEngine engine)
        {
            _engine = engine;
        }

        public void Clear()
        {
            Entries.Clear();
        }

        private TimelineEntry Snapshot(float time, TimelineKind kind, int side, string text)
        {
            TimelineEntry entry = new TimelineEntry();
            entry.Time = time;
            entry.Kind = kind;
            entry.Side = side;
            entry.Text = text;

            if (_engine != null)
            {
                entry.HomeExpectedGoals = _engine.Home.Stats.ExpectedGoals;
                entry.AwayExpectedGoals = _engine.Away.Stats.ExpectedGoals;
                entry.HomeShots = _engine.Home.Stats.Shots;
                entry.AwayShots = _engine.Away.Stats.Shots;
                entry.HomePossession = _engine.Home.Stats.PossessionSeconds;
                entry.AwayPossession = _engine.Away.Stats.PossessionSeconds;
            }

            return entry;
        }

        public void RecordGoal(float time, int side, int homeScore, int awayScore)
        {
            Entries.Add(Snapshot(time, TimelineKind.Goal, side,
                "Goal — " + homeScore + "-" + awayScore));
        }

        public void RecordFormationChange(float time, int side, string from, string to)
        {
            Entries.Add(Snapshot(time, TimelineKind.FormationChange, side,
                "Switched from " + from + " to " + to));
        }

        public void RecordInstructionChange(float time, int side, string option, string value)
        {
            Entries.Add(Snapshot(time, TimelineKind.InstructionChange, side,
                option + " set to " + value));
        }

        public void RecordSubstitution(float time, int side, string off, string on)
        {
            Entries.Add(Snapshot(time, TimelineKind.Substitution, side,
                on + " replaced " + off));
        }

        public void RecordRedCard(float time, int side, string player)
        {
            Entries.Add(Snapshot(time, TimelineKind.RedCard, side, player + " sent off"));
        }

        public void RecordOpponentChange(float time, int side, string description)
        {
            Entries.Add(Snapshot(time, TimelineKind.OpponentChange, side, description));
        }

        /// <summary>
        /// Builds the post-match "what if" notes.
        ///
        /// For each decision the manager made, this compares the twenty minutes before it with the
        /// twenty minutes after and reports the difference in chance creation and territory. It is
        /// deliberately conservative: if nothing measurable changed, it says so rather than
        /// inventing a narrative.
        /// </summary>
        public void BuildAnalysis(int perspectiveSide, List<string> into)
        {
            into.Clear();
            if (_engine == null || Entries.Count == 0) return;

            float fullTime = _engine.Clock;

            for (int i = 0; i < Entries.Count; i++)
            {
                TimelineEntry entry = Entries[i];
                if (entry.Side != perspectiveSide) continue;
                if (entry.Kind != TimelineKind.FormationChange
                    && entry.Kind != TimelineKind.InstructionChange
                    && entry.Kind != TimelineKind.Substitution
                    && entry.Kind != TimelineKind.MentalityShift) continue;

                // Not enough match left after the change to say anything meaningful.
                if (fullTime - entry.Time < 8f * 60f) continue;

                float beforeWindow = MathX.Min(20f * 60f, entry.Time);
                if (beforeWindow < 5f * 60f) continue;

                TimelineEntry before = FindEntryBefore(entry.Time - beforeWindow);

                float ownXgAfter = OwnExpectedGoals(perspectiveSide, FinalSnapshot()) - OwnExpectedGoals(perspectiveSide, entry);
                float ownXgBefore = OwnExpectedGoals(perspectiveSide, entry) - OwnExpectedGoals(perspectiveSide, before);
                int ownShotsAfter = OwnShots(perspectiveSide, FinalSnapshot()) - OwnShots(perspectiveSide, entry);
                int ownShotsBefore = OwnShots(perspectiveSide, entry) - OwnShots(perspectiveSide, before);

                float afterMinutes = (fullTime - entry.Time) / 60f;
                float beforeMinutes = beforeWindow / 60f;
                if (afterMinutes < 1f || beforeMinutes < 1f) continue;

                float afterRate = ownShotsAfter / afterMinutes;
                float beforeRate = ownShotsBefore / beforeMinutes;

                float opponentXgAfter = OwnExpectedGoals(1 - perspectiveSide, FinalSnapshot())
                                        - OwnExpectedGoals(1 - perspectiveSide, entry);
                float opponentXgBefore = OwnExpectedGoals(1 - perspectiveSide, entry)
                                         - OwnExpectedGoals(1 - perspectiveSide, before);

                string verdict = Describe(entry, afterRate, beforeRate, ownXgAfter, ownXgBefore,
                    opponentXgAfter / afterMinutes, opponentXgBefore / beforeMinutes);

                if (verdict != null) into.Add(entry.Minute + "' " + verdict);
            }

            if (into.Count == 0)
            {
                into.Add("No tactical change produced a measurable swing in this match.");
            }
        }

        private string Describe(TimelineEntry entry, float afterRate, float beforeRate,
            float xgAfter, float xgBefore, float concededAfterRate, float concededBeforeRate)
        {
            float shotDelta = afterRate - beforeRate;
            float concededDelta = concededAfterRate - concededBeforeRate;

            bool createdMore = shotDelta > 0.06f;
            bool createdLess = shotDelta < -0.06f;
            bool concededMore = concededDelta > 0.006f;
            bool concededLess = concededDelta < -0.006f;

            if (!createdMore && !createdLess && !concededMore && !concededLess) return null;

            string what = entry.Text;

            if (createdMore && concededLess)
            {
                return what + " — chance creation rose and the opposition's threat fell. The clearest win of the match.";
            }
            if (createdMore && concededMore)
            {
                return what + " — more chances at both ends. It opened the game up rather than winning it.";
            }
            if (createdMore)
            {
                return what + " — your team created roughly " +
                       Percent(shotDelta, beforeRate) + " more often afterwards.";
            }
            if (createdLess && concededLess)
            {
                return what + " — the game tightened. Fewer chances conceded, but fewer created too.";
            }
            if (createdLess)
            {
                return what + " — attacking output dropped afterwards; the change cost you territory.";
            }
            if (concededMore)
            {
                return what + " — the opposition found more space after this. Worth watching for next time.";
            }
            return what + " — solidity improved without costing you going forward.";
        }

        private static string Percent(float delta, float basis)
        {
            if (basis < 0.01f) return "noticeably";
            int percent = MathX.RoundToInt(MathX.Abs(delta) / basis * 100f);
            percent = MathX.Clamp(percent, 5, 400);
            return percent + "%";
        }

        private TimelineEntry FindEntryBefore(float time)
        {
            TimelineEntry best = new TimelineEntry();
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].Time <= time) best = Entries[i];
                else break;
            }
            return best;
        }

        private TimelineEntry FinalSnapshot()
        {
            return Snapshot(_engine.Clock, TimelineKind.Goal, 0, string.Empty);
        }

        private static float OwnExpectedGoals(int side, TimelineEntry entry)
        {
            return side == 0 ? entry.HomeExpectedGoals : entry.AwayExpectedGoals;
        }

        private static int OwnShots(int side, TimelineEntry entry)
        {
            return side == 0 ? entry.HomeShots : entry.AwayShots;
        }
    }
}
