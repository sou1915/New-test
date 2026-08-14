using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    public enum RelationshipKind : byte
    {
        Acquaintance = 0,
        Friend = 1,
        CloseFriend = 2,
        Rival = 3,
        Feud = 4,
        Mentor = 5
    }

    /// <summary>
    /// A bond between two players. Records are shared — one entry serves both participants — with
    /// a linked-list pointer for each so either can walk his own connections without a search.
    /// </summary>
    public struct Relationship
    {
        public int A;
        public int B;

        /// <summary>-100 hostile to +100 inseparable.</summary>
        public sbyte Strength;
        public byte Kind;

        /// <summary>Next record in A's list, and in B's. -1 terminates.</summary>
        public int NextA;
        public int NextB;

        public int Other(int player)
        {
            return player == A ? B : A;
        }
    }

    /// <summary>
    /// The dressing room.
    ///
    /// Relationships are not decoration: they aggregate into a squad chemistry figure that the match
    /// engine reads, and mentoring bonds accelerate a young player's development. They also form
    /// from things that actually happened — shared nationality, shared time at the club, playing in
    /// the same eleven — rather than being assigned at world generation and left alone.
    ///
    /// Storage follows the same pattern as career history: one flat growable array with a per-player
    /// linked list. Forty thousand players with a handful of bonds each would be forty thousand
    /// small collections otherwise.
    /// </summary>
    public sealed class RelationshipSystem
    {
        private Relationship[] _records;
        private int _count;

        /// <summary>Per-player head index into <see cref="_records"/>. -1 means no relationships.</summary>
        private int[] _head;

        public RelationshipSystem(int playerCapacity)
        {
            _records = new Relationship[1024];
            _count = 0;
            _head = new int[playerCapacity < 64 ? 64 : playerCapacity];
            for (int i = 0; i < _head.Length; i++) _head[i] = -1;
        }

        public int Count { get { return _count; } }

        public Relationship Get(int index)
        {
            return _records[index];
        }

        private void EnsurePlayerCapacity(int player)
        {
            if (player < _head.Length) return;

            int size = _head.Length;
            while (size <= player) size *= 2;

            int previous = _head.Length;
            System.Array.Resize(ref _head, size);
            for (int i = previous; i < size; i++) _head[i] = -1;
        }

        /// <summary>Existing record index between two players, or -1.</summary>
        public int Find(int a, int b)
        {
            if (a >= _head.Length || a < 0) return -1;

            int cursor = _head[a];
            int guard = 0;

            while (cursor >= 0 && guard++ < 512)
            {
                Relationship r = _records[cursor];
                if (r.Other(a) == b) return cursor;
                cursor = r.A == a ? r.NextA : r.NextB;
            }

            return -1;
        }

        /// <summary>
        /// Moves the bond between two players by <paramref name="delta"/>, creating it if needed.
        /// The kind is re-derived from the resulting strength, so a friendship that sours becomes
        /// a rivalry without anything having to decide that separately.
        /// </summary>
        public void Adjust(int a, int b, int delta)
        {
            if (a == b || a < 0 || b < 0) return;

            EnsurePlayerCapacity(a);
            EnsurePlayerCapacity(b);

            int index = Find(a, b);

            if (index < 0)
            {
                if (_count == _records.Length) System.Array.Resize(ref _records, _records.Length * 2);

                Relationship created = new Relationship();
                created.A = a;
                created.B = b;
                created.Strength = 0;
                created.NextA = _head[a];
                created.NextB = _head[b];

                index = _count++;
                _records[index] = created;
                _head[a] = index;
                _head[b] = index;
            }

            Relationship r = _records[index];
            r.Strength = (sbyte)MathX.Clamp(r.Strength + delta, -100, 100);
            r.Kind = (byte)KindFor(r.Strength, (RelationshipKind)r.Kind);
            _records[index] = r;
        }

        /// <summary>Marks a mentoring bond, which development reads directly.</summary>
        public void SetMentor(int mentor, int protege)
        {
            Adjust(mentor, protege, 20);

            int index = Find(mentor, protege);
            if (index < 0) return;

            Relationship r = _records[index];
            // Order matters for mentoring: A mentors B, not the other way round.
            r.A = mentor;
            r.B = protege;
            r.Kind = (byte)RelationshipKind.Mentor;
            _records[index] = r;
        }

        private static RelationshipKind KindFor(int strength, RelationshipKind current)
        {
            // A mentoring bond stays one unless it turns actively sour.
            if (current == RelationshipKind.Mentor && strength > -20) return RelationshipKind.Mentor;

            if (strength >= 70) return RelationshipKind.CloseFriend;
            if (strength >= 30) return RelationshipKind.Friend;
            if (strength <= -60) return RelationshipKind.Feud;
            if (strength <= -25) return RelationshipKind.Rival;
            return RelationshipKind.Acquaintance;
        }

        /// <summary>Every relationship a player has, appended to the caller's list.</summary>
        public void Collect(int player, List<int> into)
        {
            into.Clear();
            if (player < 0 || player >= _head.Length) return;

            int cursor = _head[player];
            int guard = 0;

            while (cursor >= 0 && guard++ < 512)
            {
                into.Add(cursor);
                Relationship r = _records[cursor];
                cursor = r.A == player ? r.NextA : r.NextB;
            }
        }

        /// <summary>The mentor a young player has, or -1.</summary>
        public int MentorOf(int protege)
        {
            if (protege < 0 || protege >= _head.Length) return -1;

            int cursor = _head[protege];
            int guard = 0;

            while (cursor >= 0 && guard++ < 512)
            {
                Relationship r = _records[cursor];
                if (r.Kind == (byte)RelationshipKind.Mentor && r.B == protege && r.Strength > 0)
                {
                    return r.A;
                }
                cursor = r.A == protege ? r.NextA : r.NextB;
            }

            return -1;
        }

        // ---- weekly evolution ------------------------------------------------------

        /// <summary>
        /// Runs a week of dressing-room life for one squad. Bonds form between players who have
        /// things in common and play together; they fray when people are unhappy or competing for
        /// the same shirt.
        /// </summary>
        public void RunWeek(WorldDatabase db, Rng rng, int club)
        {
            List<int> squad = db.Clubs.Squad[club];
            if (squad == null || squad.Count < 2) return;

            // Sample pairs rather than every combination: a 25-man squad is 300 pairs, and doing
            // that for two thousand clubs every week would dominate the simulation.
            int samples = MathX.Min(squad.Count, 10);

            for (int i = 0; i < samples; i++)
            {
                int a = squad[rng.Next(squad.Count)];
                int b = squad[rng.Next(squad.Count)];
                if (a == b) continue;

                Adjust(a, b, PairDrift(db, rng, a, b));
            }

            FormMentorships(db, rng, club, squad);
        }

        private int PairDrift(WorldDatabase db, Rng rng, int a, int b)
        {
            int drift = 0;

            // Shared background is the strongest natural bond in a dressing room.
            if (db.Players.Nation[a] == db.Players.Nation[b]) drift += 3;

            // Sociable personalities pull people together; difficult ones push them apart.
            int socialA = db.Players.GetAttr(a, Attr.Teamwork) + db.Players.GetHidden(a, Hidden.Temperament);
            int socialB = db.Players.GetAttr(b, Attr.Teamwork) + db.Players.GetHidden(b, Hidden.Temperament);
            drift += MathX.RoundToInt(MathX.Remap(socialA + socialB, 4f, 80f, -3f, 4f));

            if (db.Players.HasTrait(a, Trait.Individualist)) drift -= 1;
            if (db.Players.HasTrait(b, Trait.Individualist)) drift -= 1;
            if (db.Players.HasTrait(a, Trait.TeamPlayer)) drift += 1;
            if (db.Players.HasTrait(b, Trait.TeamPlayer)) drift += 1;

            // Unhappy players are difficult company.
            if (db.Players.Unhappiness[a] > 60 || db.Players.Unhappiness[b] > 60) drift -= 3;

            // Two players of similar ability in the same position are competing for a shirt, and
            // that is where most dressing-room friction actually comes from.
            if (db.Players.BestPosition(a) == db.Players.BestPosition(b))
            {
                int gap = MathX.Abs(db.Players.CurrentAbility[a] - db.Players.CurrentAbility[b]);
                int minutesGap = MathX.Abs(db.Players.SeasonMinutes[a] - db.Players.SeasonMinutes[b]);

                // Close in ability but far apart in minutes: one of them is aggrieved.
                if (gap < 15 && minutesGap > 600) drift -= 4;
            }

            return drift + rng.Range(-1, 2);
        }

        /// <summary>
        /// Established professionals take young players under their wing. The bond then feeds the
        /// development system, so a good senior pro is worth something beyond his own performances.
        /// </summary>
        private void FormMentorships(WorldDatabase db, Rng rng, int club, List<int> squad)
        {
            if (!rng.Chance(0.08f)) return;

            int protege = squad[rng.Next(squad.Count)];
            if (db.Players.Age(protege, db.Today) > 21) return;
            if (MentorOf(protege) >= 0) return;

            int best = -1;
            float bestScore = 0f;

            for (int i = 0; i < squad.Count; i++)
            {
                int candidate = squad[i];
                if (candidate == protege) continue;
                if (db.Players.Age(candidate, db.Today) < 27) continue;

                float score = db.Players.GetAttr(candidate, Attr.Leadership) * 0.4f
                              + db.Players.GetHidden(candidate, Hidden.Professionalism) * 0.4f
                              + db.Players.GetAttr(candidate, Attr.Teamwork) * 0.2f;

                if (db.Players.HasTrait(candidate, Trait.Mentor)) score += 6f;
                if (db.Players.Nation[candidate] == db.Players.Nation[protege]) score += 3f;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            // Only a genuinely good professional takes the role on.
            if (best >= 0 && bestScore > 12f) SetMentor(best, protege);
        }

        // ---- chemistry --------------------------------------------------------------

        /// <summary>
        /// How well a squad gets on, 0 (poisonous) to 1 (excellent), with 0.5 as neutral.
        ///
        /// The match engine reads this, so a dressing room that has fallen apart genuinely plays
        /// worse — which is the point of modelling any of it.
        /// </summary>
        public float Chemistry(WorldDatabase db, int club)
        {
            List<int> squad = db.Clubs.Squad[club];
            if (squad == null || squad.Count < 2) return 0.5f;

            int total = 0;
            int counted = 0;

            List<int> scratch = new List<int>(16);

            for (int i = 0; i < squad.Count; i++)
            {
                Collect(squad[i], scratch);

                for (int r = 0; r < scratch.Count; r++)
                {
                    Relationship record = _records[scratch[r]];
                    int other = record.Other(squad[i]);

                    // Only bonds with current team-mates count towards this squad's mood.
                    if (db.Players.Club[other] != club) continue;

                    total += record.Strength;
                    counted++;
                }
            }

            // Each bond is counted from both ends, which is harmless for an average.
            if (counted == 0) return 0.5f;

            float average = (float)total / counted;

            // Morale is part of the room's temperature too.
            float moraleAverage = 0f;
            for (int i = 0; i < squad.Count; i++) moraleAverage += db.Players.Morale[squad[i]];
            moraleAverage /= squad.Count;

            float bondPart = MathX.Remap(average, -60f, 60f, 0f, 1f);
            float moralePart = MathX.Clamp01(moraleAverage / 100f);

            return MathX.Clamp01(bondPart * 0.6f + moralePart * 0.4f);
        }

        /// <summary>A short human description of the dressing room, for the squad screen.</summary>
        public static string DescribeChemistry(float chemistry)
        {
            if (chemistry >= 0.78f) return "Excellent — the squad is genuinely tight.";
            if (chemistry >= 0.62f) return "Good — the dressing room is settled.";
            if (chemistry >= 0.45f) return "Ordinary — no obvious problems.";
            if (chemistry >= 0.30f) return "Strained — there is friction in the squad.";
            return "Poisonous — the dressing room has turned.";
        }

        public static string KindName(RelationshipKind kind)
        {
            switch (kind)
            {
                case RelationshipKind.CloseFriend: return "Close friend";
                case RelationshipKind.Friend: return "Friend";
                case RelationshipKind.Rival: return "Rivalry";
                case RelationshipKind.Feud: return "Feud";
                case RelationshipKind.Mentor: return "Mentoring";
                default: return "Knows";
            }
        }

        // ---- events ------------------------------------------------------------------

        /// <summary>Playing together builds familiarity. Called after a match for the eleven used.</summary>
        public void PlayedTogether(List<int> eleven, Rng rng)
        {
            if (eleven.Count < 2) return;

            // A couple of pairs per match is enough to accumulate meaningfully over a season.
            for (int i = 0; i < 3; i++)
            {
                int a = eleven[rng.Next(eleven.Count)];
                int b = eleven[rng.Next(eleven.Count)];
                if (a != b) Adjust(a, b, 1);
            }
        }

        /// <summary>Selling a popular player upsets his friends.</summary>
        public void PlayerLeft(WorldDatabase db, int player, int club)
        {
            List<int> scratch = new List<int>(16);
            Collect(player, scratch);

            for (int i = 0; i < scratch.Count; i++)
            {
                Relationship r = _records[scratch[i]];
                int friend = r.Other(player);

                if (db.Players.Club[friend] != club) continue;
                if (r.Strength < 40) continue;

                // Losing a close friend is a real morale hit.
                int hit = r.Strength >= 70 ? 12 : 6;
                db.Players.Morale[friend] = (byte)MathX.Clamp(
                    db.Players.Morale[friend] - hit, 0f, 100f);
                db.Players.Unhappiness[friend] = (byte)MathX.Clamp(
                    db.Players.Unhappiness[friend] + hit * 0.5f, 0f, 100f);
            }
        }

        // ---- persistence ---------------------------------------------------------------

        public void Write(SaveWriter w)
        {
            w.Int(_count);
            for (int i = 0; i < _count; i++)
            {
                Relationship r = _records[i];
                w.Int(r.A);
                w.Int(r.B);
                w.Byte(unchecked((byte)r.Strength));
                w.Byte(r.Kind);
            }
        }

        /// <summary>
        /// Rebuilds from a save. The linked lists are reconstructed by re-inserting rather than
        /// stored, which keeps the format smaller and makes it impossible to load a corrupt chain.
        /// </summary>
        public static RelationshipSystem Read(SaveReader r, int playerCapacity)
        {
            RelationshipSystem system = new RelationshipSystem(playerCapacity);
            int count = r.Int();

            for (int i = 0; i < count; i++)
            {
                int a = r.Int();
                int b = r.Int();
                sbyte strength = unchecked((sbyte)r.Byte());
                byte kind = r.Byte();

                system.EnsurePlayerCapacity(a);
                system.EnsurePlayerCapacity(b);

                if (system._count == system._records.Length)
                {
                    System.Array.Resize(ref system._records, system._records.Length * 2);
                }

                Relationship record = new Relationship();
                record.A = a;
                record.B = b;
                record.Strength = strength;
                record.Kind = kind;
                record.NextA = system._head[a];
                record.NextB = system._head[b];

                int index = system._count++;
                system._records[index] = record;
                system._head[a] = index;
                system._head[b] = index;
            }

            return system;
        }
    }
}
