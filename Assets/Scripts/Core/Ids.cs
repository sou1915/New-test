using System;

namespace Dugout.Core
{
    /// <summary>
    /// Typed handles into the world tables. These are int indices, not object references — a
    /// 32,000-player world holds no per-entity managed objects, so the GC never walks it and a
    /// save is a straight array dump. Wrapping the int in a struct stops a ClubId being passed
    /// where a PlayerId belongs, which is the one bug this architecture would otherwise invite.
    /// </summary>
    public struct PlayerId : IEquatable<PlayerId>
    {
        public int Index;
        public PlayerId(int index) { Index = index; }
        public static readonly PlayerId None = new PlayerId(-1);
        public bool IsValid { get { return Index >= 0; } }
        public bool Equals(PlayerId other) { return Index == other.Index; }
        public override bool Equals(object o) { return o is PlayerId && Equals((PlayerId)o); }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return "P" + Index; }
        public static bool operator ==(PlayerId a, PlayerId b) { return a.Index == b.Index; }
        public static bool operator !=(PlayerId a, PlayerId b) { return a.Index != b.Index; }
    }

    public struct ClubId : IEquatable<ClubId>
    {
        public int Index;
        public ClubId(int index) { Index = index; }
        public static readonly ClubId None = new ClubId(-1);
        public bool IsValid { get { return Index >= 0; } }
        public bool Equals(ClubId other) { return Index == other.Index; }
        public override bool Equals(object o) { return o is ClubId && Equals((ClubId)o); }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return "C" + Index; }
        public static bool operator ==(ClubId a, ClubId b) { return a.Index == b.Index; }
        public static bool operator !=(ClubId a, ClubId b) { return a.Index != b.Index; }
    }

    public struct LeagueId : IEquatable<LeagueId>
    {
        public int Index;
        public LeagueId(int index) { Index = index; }
        public static readonly LeagueId None = new LeagueId(-1);
        public bool IsValid { get { return Index >= 0; } }
        public bool Equals(LeagueId other) { return Index == other.Index; }
        public override bool Equals(object o) { return o is LeagueId && Equals((LeagueId)o); }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return "L" + Index; }
        public static bool operator ==(LeagueId a, LeagueId b) { return a.Index == b.Index; }
        public static bool operator !=(LeagueId a, LeagueId b) { return a.Index != b.Index; }
    }

    public struct NationId : IEquatable<NationId>
    {
        public int Index;
        public NationId(int index) { Index = index; }
        public static readonly NationId None = new NationId(-1);
        public bool IsValid { get { return Index >= 0; } }
        public bool Equals(NationId other) { return Index == other.Index; }
        public override bool Equals(object o) { return o is NationId && Equals((NationId)o); }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return "N" + Index; }
        public static bool operator ==(NationId a, NationId b) { return a.Index == b.Index; }
        public static bool operator !=(NationId a, NationId b) { return a.Index != b.Index; }
    }

    public struct StaffId : IEquatable<StaffId>
    {
        public int Index;
        public StaffId(int index) { Index = index; }
        public static readonly StaffId None = new StaffId(-1);
        public bool IsValid { get { return Index >= 0; } }
        public bool Equals(StaffId other) { return Index == other.Index; }
        public override bool Equals(object o) { return o is StaffId && Equals((StaffId)o); }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return "S" + Index; }
        public static bool operator ==(StaffId a, StaffId b) { return a.Index == b.Index; }
        public static bool operator !=(StaffId a, StaffId b) { return a.Index != b.Index; }
    }

    public struct CompetitionId : IEquatable<CompetitionId>
    {
        public int Index;
        public CompetitionId(int index) { Index = index; }
        public static readonly CompetitionId None = new CompetitionId(-1);
        public bool IsValid { get { return Index >= 0; } }
        public bool Equals(CompetitionId other) { return Index == other.Index; }
        public override bool Equals(object o) { return o is CompetitionId && Equals((CompetitionId)o); }
        public override int GetHashCode() { return Index; }
        public override string ToString() { return "K" + Index; }
        public static bool operator ==(CompetitionId a, CompetitionId b) { return a.Index == b.Index; }
        public static bool operator !=(CompetitionId a, CompetitionId b) { return a.Index != b.Index; }
    }
}
