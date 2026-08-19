using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Keeps the football world turning while the player is elsewhere.
    ///
    /// The tiering here is the load-bearing performance decision of the whole project. A day in
    /// which 400 fixtures are played across 130 leagues costs roughly the same as a day with four,
    /// because only the competitions near the player get per-player bookkeeping; the rest get a
    /// scoreline and a table update.
    /// </summary>
    public sealed class WorldSimulation
    {
        private readonly WorldDatabase _db;
        private readonly Rng _rng;

        public readonly NewsSystem News;
        public readonly TransferMarket Transfers;
        public RelationshipSystem Relationships { get; private set; }

        /// <summary>The club the human manages. Everything tiers outward from this.</summary>
        public int PlayerClub = -1;

        /// <summary>Set while the player's own fixture is being played live, so it is not resolved twice.</summary>
        public int SuppressedFixture = -1;

        private readonly List<int> _todaysFixtures = new List<int>(512);
        private readonly List<int> _scratch = new List<int>(64);

        /// <summary>
        /// Cups with a result recorded since the brackets were last advanced. Advancing a cup means
        /// scanning the fixture list for its current round, so doing it for all ninety cups every day
        /// would cost millions of iterations a season for nothing — a bracket can only move on a day
        /// one of its matches was played.
        /// </summary>
        private readonly List<int> _cupsAwaitingProgress = new List<int>(8);

        public WorldSimulation(WorldDatabase db, Rng rng)
        {
            _db = db;
            _rng = rng;
            News = new NewsSystem(db);
            Transfers = new TransferMarket(db, rng, News);
            Relationships = new RelationshipSystem(db.Players.Count + 4096);
            Transfers.Relationships = Relationships;
        }

        /// <summary>Replaces the dressing room with one restored from a save.</summary>
        public void AdoptRelationships(RelationshipSystem relationships)
        {
            if (relationships == null) return;
            Relationships = relationships;
            Transfers.Relationships = relationships;
        }

        /// <summary>
        /// Recomputes which competitions deserve which level of detail. Called when the player
        /// changes club and at each season rollover.
        /// </summary>
        public void RecomputeTiers()
        {
            int playerNation = PlayerClub >= 0 ? _db.Clubs.Nation[PlayerClub] : -1;
            int playerConfederation = playerNation >= 0 ? _db.Nations.Confederation[playerNation] : -1;

            _scratch.Clear();
            if (PlayerClub >= 0) _db.CollectCompetitions(PlayerClub, _scratch);

            for (int c = 0; c < _db.Competitions.Count; c++)
            {
                SimulationTier tier;

                if (_scratch.Contains(c))
                {
                    // Anything the player is actually entered in.
                    tier = SimulationTier.Detailed;
                }
                else if (_db.Competitions.Nation[c] == playerNation && playerNation >= 0)
                {
                    // The rest of the player's country: he will read these tables.
                    tier = SimulationTier.Detailed;
                }
                else if (_db.Competitions.Confederation[c] == playerConfederation
                         && (_db.Competitions.Kind[c] == (byte)CompetitionKind.Continental
                             || _db.Competitions.Reputation[c] >= 150))
                {
                    tier = SimulationTier.Medium;
                }
                else
                {
                    tier = SimulationTier.Background;
                }

                _db.Competitions.SimTier[c] = (byte)tier;
            }
        }

        /// <summary>
        /// Advances the world by one day. Order matters: matches resolve before recovery, so a
        /// player who played today starts tomorrow tired.
        /// </summary>
        public void AdvanceDay()
        {
            GameDate today = _db.Today;

            PlayFixturesOn(today);
            ProgressCups(today);

            DailyRecovery();
            DailyInjuryCountdown();
            ContractCountdown(today);

            if (today.DayOfWeek == 2) // Monday
            {
                WeeklyTraining();
                WeeklyRelationships();
                WeeklyMorale();
                WeeklyFinances();
                Transfers.RunWeeklyAiActivity(IsTransferWindowOpen(today));
                BoardReview();
            }

            if (today.DayOfMonth == 1)
            {
                MonthlyDevelopment();
            }

            _db.Today = today.AddDays(1);
            SeasonScheduler.AdvanceCursor(_db, _db.Today);
        }

        public bool IsTransferWindowOpen(GameDate date)
        {
            int month = date.Month;
            return month == 7 || month == 8 || month == 1;
        }

        // ---- matches ----------------------------------------------------------

        private void PlayFixturesOn(GameDate today)
        {
            SeasonScheduler.CollectFixturesOn(_db, today, _todaysFixtures);

            for (int i = 0; i < _todaysFixtures.Count; i++)
            {
                int index = _todaysFixtures[i];
                if (index == SuppressedFixture) continue;

                Fixture f = _db.Fixtures[index];
                if (f.Played) continue;

                SimulationTier tier = (SimulationTier)_db.Competitions.SimTier[f.Competition];
                QuickResult result = QuickMatch.Play(_db, _rng, f.Home, f.Away, tier, f.Competition);

                ApplyResult(index, result, tier);
            }
        }

        /// <summary>
        /// Records a result. Used both by the background simulation and by the live match engine,
        /// so a watched match updates the table by exactly the same path as a simulated one.
        /// </summary>
        public void ApplyResult(int fixtureIndex, QuickResult result, SimulationTier tier)
        {
            Fixture f = _db.Fixtures[fixtureIndex];

            f.Played = true;
            f.HomeGoals = (byte)MathX.Clamp(result.HomeGoals, 0, 255);
            f.AwayGoals = (byte)MathX.Clamp(result.AwayGoals, 0, 255);

            // A continental group match is played under a knockout competition but is allowed to end
            // level, so the shoot-out is gated on the fixture rather than on the competition.
            if (_db.NeedsDecisiveResult(f.Competition, f.Round) && f.HomeGoals == f.AwayGoals)
            {
                f.PenaltyWinner = result.PenaltyWinner >= 0
                    ? result.PenaltyWinner
                    : QuickMatch.ShootOut(_db, _rng, f.Home, f.Away);
            }

            _db.Fixtures[fixtureIndex] = f;

            LeagueStandings table = _db.StandingsFor(f.Competition);
            if (table == null)
            {
                CupState cup = _db.CupFor(f.Competition);
                if (cup != null && cup.IsGroupFixture(f.Round)) table = cup.GroupTableFor(f.Home);
            }

            if (table != null)
            {
                table.ApplyResult(f.Home, f.Away, f.HomeGoals, f.AwayGoals);
            }

            UpdateManagerRecord(f);

            if (_db.Competitions.IsKnockout(f.Competition)
                && !_cupsAwaitingProgress.Contains(f.Competition))
            {
                _cupsAwaitingProgress.Add(f.Competition);
            }

            if (tier != SimulationTier.Background)
            {
                News.ConsiderMatchStory(f, PlayerClub);
            }
        }

        private void UpdateManagerRecord(Fixture f)
        {
            RecordFor(f.Home, f.HomeGoals, f.AwayGoals);
            RecordFor(f.Away, f.AwayGoals, f.HomeGoals);
        }

        private void RecordFor(int club, int scored, int conceded)
        {
            int manager = _db.Clubs.ManagerId[club];
            if (manager < 0) return;

            _db.Staff.MatchesManaged[manager]++;
            if (scored > conceded) _db.Staff.Wins[manager]++;
            else if (scored == conceded) _db.Staff.Draws[manager]++;
            else _db.Staff.Losses[manager]++;
        }

        private void ProgressCups(GameDate today)
        {
            if (_db.Cups == null) { _cupsAwaitingProgress.Clear(); return; }

            for (int i = 0; i < _cupsAwaitingProgress.Count; i++)
            {
                int c = _cupsAwaitingProgress[i];
                if (c < 0 || c >= _db.Cups.Length || _db.Cups[c] == null) continue;
                SeasonScheduler.AdvanceCupRound(_db, c, today, _rng);
            }

            _cupsAwaitingProgress.Clear();
        }

        // ---- daily ------------------------------------------------------------

        private void DailyRecovery()
        {
            PlayerTable players = _db.Players;

            for (int p = 0; p < players.Count; p++)
            {
                if (players.State[p] != (byte)PlayerStatus.Active) continue;

                // Natural fitness governs how quickly a player comes back from a hard game.
                float recovery = 6f + players.GetAttr(p, Attr.NaturalFitness) * 0.55f;
                if (players.Injury[p] != (byte)InjuryType.None) recovery *= 0.45f;

                players.Condition[p] = (byte)MathX.Clamp(players.Condition[p] + recovery, 0f, 100f);

                // Sharpness decays without matches, which is why a long injury costs more than the
                // lay-off alone.
                if (players.Sharpness[p] > 0) players.Sharpness[p]--;
            }
        }

        private void DailyInjuryCountdown()
        {
            PlayerTable players = _db.Players;

            for (int p = 0; p < players.Count; p++)
            {
                if (players.InjuryDays[p] <= 0)
                {
                    if (players.Injury[p] != (byte)InjuryType.None)
                    {
                        players.Injury[p] = (byte)InjuryType.None;
                        News.PlayerReturnsFromInjury(p, PlayerClub);
                    }
                    continue;
                }

                players.InjuryDays[p]--;
            }
        }

        private void ContractCountdown(GameDate today)
        {
            // Only run the expensive pass at the start of each month.
            if (today.DayOfMonth != 1) return;

            PlayerTable players = _db.Players;

            for (int p = 0; p < players.Count; p++)
            {
                if (players.State[p] != (byte)PlayerStatus.Active) continue;
                if (players.Club[p] < 0) continue;

                int daysLeft = players.ContractExpiry[p] - today.Day;
                if (daysLeft > 180) continue;

                // Players in the last six months get restless, more so if they are ambitious.
                float unrest = MathX.Remap(daysLeft, 180f, 0f, 0.2f, 2.5f);
                unrest *= MathX.Remap(players.GetHidden(p, Hidden.Loyalty), 20f, 1f, 0.6f, 1.5f);

                players.Unhappiness[p] = (byte)MathX.Clamp(players.Unhappiness[p] + unrest, 0f, 100f);
            }
        }

        // ---- weekly -----------------------------------------------------------

        private void WeeklyTraining()
        {
            for (int club = 0; club < _db.Clubs.Count; club++)
            {
                if (club != PlayerClub) ChooseAiTraining(club);
                TrainingSystem.RunWeek(_db, _rng, club);
            }
        }

        /// <summary>
        /// AI clubs pick their own training. They respond to the same pressures the player does:
        /// a tired squad gets a recovery week, a youth-focused club develops its young players, and
        /// everyone else trains to their philosophy.
        /// </summary>
        private void ChooseAiTraining(int club)
        {
            List<int> squad = _db.Clubs.Squad[club];
            if (squad == null || squad.Count == 0) return;

            int tired = 0;
            for (int i = 0; i < squad.Count; i++)
            {
                if (_db.Players.Condition[squad[i]] < 65) tired++;
            }

            if (tired > squad.Count / 3)
            {
                _db.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Recovery;
                _db.Clubs.TrainingIntensity[club] = 1;
                return;
            }

            switch ((ClubPhilosophy)_db.Clubs.Philosophy[club])
            {
                case ClubPhilosophy.YouthFirst:
                case ClubPhilosophy.Developmental:
                    _db.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.YouthDevelopment;
                    _db.Clubs.TrainingIntensity[club] = 3;
                    break;

                case ClubPhilosophy.BuyBig:
                    _db.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Tactical;
                    _db.Clubs.TrainingIntensity[club] = 2;
                    break;

                default:
                    _db.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Balanced;
                    _db.Clubs.TrainingIntensity[club] = 2;
                    break;
            }
        }

        /// <summary>
        /// Dressing-room life. Only the player's own club and a sample of others are run: squad
        /// chemistry is only ever read for clubs in a live match, so simulating every dressing room
        /// in the world every week would be paying for something nobody looks at.
        /// </summary>
        private void WeeklyRelationships()
        {
            if (PlayerClub >= 0) Relationships.RunWeek(_db, _rng, PlayerClub);

            int sample = MathX.Max(4, _db.Clubs.Count / 40);
            for (int i = 0; i < sample; i++)
            {
                int club = _rng.Next(_db.Clubs.Count);
                if (club != PlayerClub) Relationships.RunWeek(_db, _rng, club);
            }
        }

        private void WeeklyMorale()
        {
            PlayerTable players = _db.Players;

            for (int club = 0; club < _db.Clubs.Count; club++)
            {
                List<int> squad = _db.Clubs.Squad[club];
                if (squad == null) continue;

                float clubMood = _db.Clubs.BoardConfidence[club] / 100f;

                for (int i = 0; i < squad.Count; i++)
                {
                    int p = squad[i];

                    // Playing time is the single biggest driver of how a footballer feels.
                    float expected = ExpectedMinutesShare((SquadStatus)players.Status[p]);
                    float actual = players.SeasonApps[p] + players.SeasonSubApps[p] * 0.4f;
                    float target = MathX.Max(1f, expected * 12f);
                    float satisfaction = MathX.Clamp01(actual / target);

                    float drift = (satisfaction - 0.5f) * 4f + (clubMood - 0.5f) * 2f;
                    drift *= MathX.Remap(players.GetHidden(p, Hidden.Temperament), 20f, 1f, 0.6f, 1.6f);

                    players.Morale[p] = (byte)MathX.Clamp(players.Morale[p] + drift, 0f, 100f);

                    if (players.Morale[p] < 30)
                    {
                        players.Unhappiness[p] = (byte)MathX.Clamp(players.Unhappiness[p] + 3f, 0f, 100f);
                    }
                    else if (players.Unhappiness[p] > 0)
                    {
                        players.Unhappiness[p]--;
                    }

                    // Form follows recent ratings back towards the middle.
                    float rating = players.AverageRating(p);
                    if (rating > 0.5f)
                    {
                        float formTarget = MathX.Remap(rating, 5.5f, 8f, 30f, 95f);
                        players.Form[p] = (byte)MathX.Lerp(players.Form[p], formTarget, 0.25f);
                    }
                }
            }
        }

        private static float ExpectedMinutesShare(SquadStatus status)
        {
            switch (status)
            {
                case SquadStatus.Star: return 0.90f;
                case SquadStatus.Important: return 0.75f;
                case SquadStatus.Rotation: return 0.45f;
                case SquadStatus.Squad: return 0.25f;
                case SquadStatus.Fringe: return 0.08f;
                default: return 0.05f;
            }
        }

        private void WeeklyFinances()
        {
            for (int club = 0; club < _db.Clubs.Count; club++)
            {
                FinanceSystem.RunWeek(_db, club);
            }
        }

        private void BoardReview()
        {
            for (int club = 0; club < _db.Clubs.Count; club++)
            {
                BoardSystem.Review(_db, _rng, club, News, PlayerClub);
            }
        }

        // ---- monthly ----------------------------------------------------------

        private void MonthlyDevelopment()
        {
            for (int club = 0; club < _db.Clubs.Count; club++)
            {
                List<int> squad = _db.Clubs.Squad[club];
                if (squad == null) continue;

                for (int i = 0; i < squad.Count; i++)
                {
                    DevelopmentSystem.Step(_db, _rng, squad[i], club, Relationships);
                }
            }
        }

        // ---- season rollover ---------------------------------------------------

        /// <summary>
        /// End of season: crown champions, promote and relegate, age everyone a year, retire the
        /// finished and bring through the young. Called once when the calendar reaches the summer.
        /// </summary>
        public void RolloverSeason()
        {
            SeasonRollover.Run(_db, _rng, News, PlayerClub);
            SeasonScheduler.BuildSeason(_db, _rng);
            RecomputeTiers();
        }

        /// <summary>True once every league fixture has been played.</summary>
        public bool IsSeasonComplete()
        {
            for (int i = 0; i < _db.Fixtures.Count; i++)
            {
                Fixture f = _db.Fixtures[i];
                if (f.Played) continue;
                if (_db.Competitions.IsLeague(f.Competition)) return false;
            }
            return true;
        }
    }
}
