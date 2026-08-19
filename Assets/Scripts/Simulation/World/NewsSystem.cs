using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    public enum NewsCategory : byte
    {
        General = 0,
        Transfer = 1,
        Match = 2,
        Injury = 3,
        Board = 4,
        Media = 5,
        Youth = 6,
        Competition = 7,
        Manager = 8
    }

    public struct NewsItem
    {
        public NewsCategory Category;
        public int Date;
        public string Headline;
        public string Body;
        public int Player;
        public int Club;
        public int SecondaryClub;
        public bool Read;
        public bool Important;
    }

    /// <summary>
    /// Generates the game's news from things that actually happened.
    ///
    /// Nothing here is scripted: every item is produced at the moment a simulated event occurs and
    /// carries the ids involved, so a headline about a young midfielder links straight through to
    /// that player's profile.
    /// </summary>
    public sealed class NewsSystem
    {
        private readonly WorldDatabase _db;

        /// <summary>Newest first. Bounded so a twenty-season career does not accumulate forever.</summary>
        public readonly List<NewsItem> Items = new List<NewsItem>(256);

        public const int MaxItems = 300;

        public NewsSystem(WorldDatabase db)
        {
            _db = db;
        }

        public int UnreadCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Items.Count; i++)
                {
                    if (!Items[i].Read) count++;
                }
                return count;
            }
        }

        public void Push(NewsCategory category, string headline, string body, int club, int player,
            bool important)
        {
            NewsItem item = new NewsItem();
            item.Category = category;
            item.Date = _db.Today.Day;
            item.Headline = headline;
            item.Body = body;
            item.Club = club;
            item.Player = player;
            item.SecondaryClub = -1;
            item.Important = important;

            Items.Insert(0, item);
            if (Items.Count > MaxItems) Items.RemoveRange(MaxItems, Items.Count - MaxItems);
        }

        public void MarkAllRead()
        {
            for (int i = 0; i < Items.Count; i++)
            {
                NewsItem item = Items[i];
                item.Read = true;
                Items[i] = item;
            }
        }

        public void MarkRead(int index)
        {
            if (index < 0 || index >= Items.Count) return;
            NewsItem item = Items[index];
            item.Read = true;
            Items[index] = item;
        }

        /// <summary>Items relevant to the player's club or of world significance.</summary>
        public void CollectFor(int playerClub, NewsCategory? filter, int limit, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < Items.Count && into.Count < limit; i++)
            {
                if (filter.HasValue && Items[i].Category != filter.Value) continue;
                into.Add(i);
            }
        }

        // ---- generators --------------------------------------------------------

        /// <summary>
        /// Decides whether a completed match is worth reporting. Most are not: only the player's
        /// own matches, thrashings, upsets and derbies make the feed.
        /// </summary>
        public void ConsiderMatchStory(Fixture f, int playerClub)
        {
            bool involvesPlayer = f.InvolvesClub(playerClub);
            int margin = MathX.Abs(f.HomeGoals - f.AwayGoals);
            int total = f.HomeGoals + f.AwayGoals;
            bool derby = _db.Clubs.AreRivals(f.Home, f.Away);

            bool upset = false;
            int homeRep = _db.Clubs.Reputation[f.Home];
            int awayRep = _db.Clubs.Reputation[f.Away];
            if (f.HomeGoals > f.AwayGoals && awayRep - homeRep > 35) upset = true;
            if (f.AwayGoals > f.HomeGoals && homeRep - awayRep > 35) upset = true;

            if (!involvesPlayer && margin < 4 && total < 7 && !upset && !derby) return;

            string score = _db.ClubName(f.Home) + " " + f.HomeGoals + "-" + f.AwayGoals + " "
                           + _db.ClubName(f.Away);
            string competition = _db.CompetitionName(f.Competition);

            string headline;
            if (upset) headline = "Upset in the " + competition;
            else if (margin >= 4) headline = "Rout in the " + competition;
            else if (derby) headline = "Derby day: " + score;
            else headline = score;

            Push(NewsCategory.Match, headline, score + " — " + competition + ".",
                involvesPlayer ? playerClub : f.Home, -1, involvesPlayer);
        }

        public void PlayerReturnsFromInjury(int player, int playerClub)
        {
            int club = _db.Players.Club[player];
            if (club != playerClub) return;

            Push(NewsCategory.Injury, _db.PlayerName(player) + " is available again",
                _db.PlayerName(player) + " has recovered and is available for selection.",
                club, player, false);
        }

        public void PlayerInjured(int player, int playerClub, InjuryType type, int days)
        {
            int club = _db.Players.Club[player];
            if (club != playerClub) return;

            Push(NewsCategory.Injury,
                _db.PlayerName(player) + " out for " + DescribeDuration(days),
                _db.PlayerName(player) + " has picked up a " + Injuries.Name(type).ToLowerInvariant()
                + " and is expected to be out for " + DescribeDuration(days) + ".",
                club, player, days > 28);
        }

        public void TransferCompleted(int player, int fromClub, int toClub, long fee, int playerClub)
        {
            bool relevant = fromClub == playerClub || toClub == playerClub;
            bool major = fee > 25000000L;
            if (!relevant && !major) return;

            string headline = fee <= 0
                ? _db.PlayerName(player) + " joins " + _db.ClubName(toClub) + " on a free"
                : _db.PlayerName(player) + " signs for " + _db.ClubName(toClub);

            Push(NewsCategory.Transfer, headline,
                _db.ClubName(toClub) + " have completed the signing of " + _db.PlayerName(player)
                + " from " + _db.ClubName(fromClub)
                + (fee > 0 ? " for " + Money.Format(fee) + "." : " on a free transfer."),
                toClub, player, relevant || fee > 60000000L);
        }

        public void ManagerDismissed(int manager, int club, int playerClub)
        {
            bool relevant = club == playerClub || _db.Clubs.Reputation[club] > 150;
            if (!relevant) return;

            Push(NewsCategory.Manager, _db.StaffName(manager) + " dismissed by " + _db.ClubName(club),
                _db.ClubName(club) + " have parted company with " + _db.StaffName(manager)
                + " after a run of poor results.", club, -1, club == playerClub);
        }

        public void YouthIntake(int club, int count, int bestPlayer, int playerClub)
        {
            if (club != playerClub) return;

            string body = count + " young players have joined the academy.";
            if (bestPlayer >= 0)
            {
                body += " " + _db.PlayerName(bestPlayer) + " is the pick of them.";
            }

            Push(NewsCategory.Youth, "Youth intake arrives at " + _db.ClubName(club), body,
                club, bestPlayer, true);
        }

        public void TitleWon(int club, int competition, int playerClub)
        {
            bool relevant = club == playerClub
                            || _db.Competitions.Reputation[competition] >= 150;
            if (!relevant) return;

            Push(NewsCategory.Competition,
                _db.ClubName(club) + " win the " + _db.CompetitionName(competition),
                _db.ClubName(club) + " are champions.", club, -1, club == playerClub);
        }

        public void PlayerRetires(int player, int playerClub)
        {
            int club = _db.Players.Club[player];
            bool relevant = club == playerClub || _db.Players.Reputation[player] > 150;
            if (!relevant) return;

            Push(NewsCategory.General, _db.PlayerName(player) + " announces retirement",
                _db.PlayerName(player) + " has retired after "
                + _db.Players.CareerApps[player] + " career appearances and "
                + _db.Players.CareerGoals[player] + " goals.",
                club, player, false);
        }

        public void TransferRequest(int player, int club, int playerClub)
        {
            if (club != playerClub) return;

            Push(NewsCategory.Transfer, _db.PlayerName(player) + " hands in a transfer request",
                _db.PlayerName(player) + " has asked to leave the club.", club, player, true);
        }

        public void InterestInPlayer(int player, int interestedClub, int playerClub)
        {
            if (_db.Players.Club[player] != playerClub) return;

            Push(NewsCategory.Transfer,
                _db.ClubName(interestedClub) + " interested in " + _db.PlayerName(player),
                _db.ClubName(interestedClub) + " are reported to be monitoring "
                + _db.PlayerName(player) + ".", playerClub, player, false);
        }

        public void BoardMessage(int club, string headline, string body, bool important)
        {
            Push(NewsCategory.Board, headline, body, club, -1, important);
        }

        private static string DescribeDuration(int days)
        {
            if (days <= 7) return days + " day" + (days == 1 ? "" : "s");
            int weeks = days / 7;
            if (weeks < 8) return weeks + " week" + (weeks == 1 ? "" : "s");
            int months = days / 30;
            return months + " month" + (months == 1 ? "" : "s");
        }
    }

    /// <summary>Money formatting shared by the news feed, transfer screens and finances.</summary>
    public static class Money
    {
        public static string Format(long amount)
        {
            if (amount >= 1000000000L) return "$" + (amount / 100000000L / 10f).ToString("0.0") + "bn";
            if (amount >= 1000000L) return "$" + (amount / 100000L / 10f).ToString("0.0") + "m";
            if (amount >= 1000L) return "$" + (amount / 1000L) + "k";
            return "$" + amount;
        }

        public static string FormatWeekly(long amount)
        {
            return Format(amount) + "/wk";
        }
    }
}
