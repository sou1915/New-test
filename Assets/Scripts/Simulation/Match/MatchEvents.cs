using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Simulation
{
    public enum MatchEventKind : byte
    {
        KickOff = 0,
        Pass = 1,
        LongPass = 2,
        ThroughBall = 3,
        Cross = 4,
        Shot = 5,
        ShotOnTarget = 6,
        Goal = 7,
        Save = 8,
        Block = 9,
        Post = 10,
        Tackle = 11,
        Interception = 12,
        Clearance = 13,
        Dribble = 14,
        Foul = 15,
        FreeKick = 16,
        Penalty = 17,
        YellowCard = 18,
        RedCard = 19,
        Offside = 20,
        Corner = 21,
        ThrowIn = 22,
        GoalKick = 23,
        Substitution = 24,
        Injury = 25,
        HalfTime = 26,
        FullTime = 27,
        TacticalChange = 28,
        Header = 29,
        Assist = 30,
        PossessionLost = 31,
        Advantage = 32
    }

    /// <summary>
    /// One thing that happened, emitted by the simulation and consumed by the presentation layer,
    /// the commentary feed and the statistics.
    ///
    /// The simulation never touches a GameObject, a sound or an animation — it produces these. The
    /// renderer turns them into a player animation, a camera cut and a crowd reaction. That split
    /// is what lets the same engine run a visible match at 60fps and a background match instantly.
    /// </summary>
    public struct MatchEvent
    {
        public MatchEventKind Kind;
        public float Time;          // seconds of match time
        public byte Side;           // 0 home, 1 away
        public int Player;          // PlayerTable index, -1 if not applicable
        public int SecondaryPlayer; // assister, fouled player, replaced player
        public Vec2 Position;
        public Vec2 Target;
        public float Value;         // xG for shots, severity for injuries, etc.
        public bool Success;

        public int Minute
        {
            get { return (int)(Time / 60f) + 1; }
        }
    }

    /// <summary>
    /// Ring buffer of match events. Bounded so a long match with extra time cannot grow without
    /// limit, and so the renderer can drain it without allocating.
    /// </summary>
    public sealed class MatchEventQueue
    {
        private readonly MatchEvent[] _events;
        private int _head;
        private int _tail;
        private int _count;

        /// <summary>Everything that happened, kept for the post-match report and timeline.</summary>
        public readonly List<MatchEvent> Log = new List<MatchEvent>(512);

        public MatchEventQueue(int capacity)
        {
            _events = new MatchEvent[capacity];
        }

        public int PendingCount { get { return _count; } }

        public void Push(MatchEvent e)
        {
            Log.Add(e);

            if (_count == _events.Length)
            {
                // Renderer has fallen behind — drop the oldest pending event rather than block the
                // simulation. The full record is still in Log.
                _head = (_head + 1) % _events.Length;
                _count--;
            }

            _events[_tail] = e;
            _tail = (_tail + 1) % _events.Length;
            _count++;
        }

        public bool TryPop(out MatchEvent e)
        {
            if (_count == 0)
            {
                e = default(MatchEvent);
                return false;
            }

            e = _events[_head];
            _head = (_head + 1) % _events.Length;
            _count--;
            return true;
        }

        public void Clear()
        {
            _head = 0;
            _tail = 0;
            _count = 0;
            Log.Clear();
        }
    }

    /// <summary>Which restart the match is waiting on, or that it is simply running.</summary>
    public enum MatchPhase : byte
    {
        PreMatch = 0,
        KickOff = 1,
        InPlay = 2,
        ThrowIn = 3,
        GoalKick = 4,
        Corner = 5,
        FreeKick = 6,
        Penalty = 7,
        GoalCelebration = 8,
        HalfTime = 9,
        FullTime = 10,
        InjuryStoppage = 11
    }
}
