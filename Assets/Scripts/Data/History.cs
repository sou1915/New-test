using System;
using System.Collections.Generic;

namespace Dugout.Data
{
    /// <summary>One season at one club, for one player.</summary>
    public struct CareerSpell
    {
        public int Club;
        public short SeasonStartYear;
        public short Apps;
        public short Goals;
        public short Assists;
        public short Ability;        // ability at the end of that season, for the development graph
        public float AverageRating;
        public int Next;             // linked-list index, -1 terminates
    }

    /// <summary>
    /// A player's season-by-season record. Stored as one flat array with a per-player linked list
    /// rather than a List per player: after twenty in-game years most of the 32,000 players have a
    /// handful of entries each, and 32,000 small Lists would be 32,000 managed objects.
    /// </summary>
    public sealed class CareerHistory
    {
        private CareerSpell[] _spells;
        private int _count;

        public CareerHistory(int capacity)
        {
            _spells = new CareerSpell[capacity < 256 ? 256 : capacity];
            _count = 0;
        }

        public int Count { get { return _count; } }

        public CareerSpell Get(int index)
        {
            return _spells[index];
        }

        /// <summary>Prepends a spell, so walking the list yields most-recent-first.</summary>
        public int Add(PlayerTable players, int player, CareerSpell spell)
        {
            if (_count == _spells.Length) Array.Resize(ref _spells, _spells.Length * 2);
            int index = _count++;
            spell.Next = players.HistoryHead[player];
            _spells[index] = spell;
            players.HistoryHead[player] = index;
            return index;
        }

        /// <summary>Fills <paramref name="into"/> with a player's spells, most recent first.</summary>
        public void Collect(PlayerTable players, int player, List<CareerSpell> into)
        {
            into.Clear();
            int cursor = players.HistoryHead[player];
            int guard = 0;
            while (cursor >= 0 && guard++ < 4096)
            {
                into.Add(_spells[cursor]);
                cursor = _spells[cursor].Next;
            }
        }

        public int ClubsPlayedFor(PlayerTable players, int player)
        {
            int cursor = players.HistoryHead[player];
            int distinct = 0;
            int lastClub = -2;
            int guard = 0;
            while (cursor >= 0 && guard++ < 4096)
            {
                if (_spells[cursor].Club != lastClub)
                {
                    distinct++;
                    lastClub = _spells[cursor].Club;
                }
                cursor = _spells[cursor].Next;
            }
            return distinct;
        }
    }

    public struct TitleRecord
    {
        public int Competition;
        public short SeasonStartYear;
        public int Winner;
        public int RunnerUp;
        public int TopScorerPlayer;
        public short TopScorerGoals;
        public int PlayerOfTheSeason;
        public int WinningManager;
    }

    public struct TransferRecord
    {
        public int Player;
        public int FromClub;
        public int ToClub;
        public int Date;
        public long Fee;
        public bool Loan;
    }

    public struct ManagerSpellRecord
    {
        public int Manager;
        public int Club;
        public int StartDate;
        public int EndDate;      // 0 while ongoing
        public int Matches;
        public int Wins;
        public short Trophies;
        public byte EndReason;   // 0 ongoing, 1 sacked, 2 resigned, 3 contract expired, 4 moved on
    }

    /// <summary>
    /// The long memory of the world. Decades of careers means this grows steadily, so everything
    /// here is a flat value-type list — no per-record objects, and a save is three array dumps.
    /// </summary>
    public sealed class HistoryStore
    {
        public readonly List<TitleRecord> Titles = new List<TitleRecord>(256);
        public readonly List<TransferRecord> Transfers = new List<TransferRecord>(1024);
        public readonly List<ManagerSpellRecord> ManagerSpells = new List<ManagerSpellRecord>(256);

        public void RecordTitle(TitleRecord record)
        {
            Titles.Add(record);
        }

        public void RecordTransfer(TransferRecord record)
        {
            Transfers.Add(record);
        }

        public int OpenManagerSpell(int manager, int club, int date)
        {
            ManagerSpellRecord record = new ManagerSpellRecord();
            record.Manager = manager;
            record.Club = club;
            record.StartDate = date;
            ManagerSpells.Add(record);
            return ManagerSpells.Count - 1;
        }

        public void CloseManagerSpell(int index, int date, byte endReason, int matches, int wins, short trophies)
        {
            if (index < 0 || index >= ManagerSpells.Count) return;
            ManagerSpellRecord record = ManagerSpells[index];
            record.EndDate = date;
            record.EndReason = endReason;
            record.Matches = matches;
            record.Wins = wins;
            record.Trophies = trophies;
            ManagerSpells[index] = record;
        }

        public int TitlesWonBy(int club)
        {
            int count = 0;
            for (int i = 0; i < Titles.Count; i++)
            {
                if (Titles[i].Winner == club) count++;
            }
            return count;
        }

        public int TitlesWonBy(int club, int competition)
        {
            int count = 0;
            for (int i = 0; i < Titles.Count; i++)
            {
                if (Titles[i].Winner == club && Titles[i].Competition == competition) count++;
            }
            return count;
        }

        public void CollectTitles(int competition, List<TitleRecord> into)
        {
            into.Clear();
            for (int i = Titles.Count - 1; i >= 0; i--)
            {
                if (Titles[i].Competition == competition) into.Add(Titles[i]);
            }
        }

        /// <summary>Highest fees ever paid, newest-first among equals. Used by the news and records screens.</summary>
        public void CollectRecordTransfers(int howMany, List<TransferRecord> into)
        {
            into.Clear();
            for (int i = 0; i < Transfers.Count; i++)
            {
                if (Transfers[i].Loan) continue;
                into.Add(Transfers[i]);
            }
            into.Sort(CompareFeeDescending);
            if (into.Count > howMany) into.RemoveRange(howMany, into.Count - howMany);
        }

        private static int CompareFeeDescending(TransferRecord a, TransferRecord b)
        {
            return b.Fee.CompareTo(a.Fee);
        }
    }
}
