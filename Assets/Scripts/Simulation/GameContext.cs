using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Everything one career consists of, in one place.
    ///
    /// Screens take a context rather than a pile of separate references, which is what keeps the
    /// UI from needing to know how the simulation is wired together — and makes loading a save a
    /// matter of swapping one object.
    /// </summary>
    public sealed class GameContext
    {
        public WorldDatabase World;
        public WorldSimulation Simulation;
        public CareerState Career;
        public Rng Rng;

        /// <summary>Raised whenever the calendar advances, so screens can refresh themselves.</summary>
        public readonly Signal OnDayAdvanced = new Signal();

        /// <summary>Raised when the player's club changes, including at career start.</summary>
        public readonly Signal OnClubChanged = new Signal();

        public int ClubId
        {
            get { return Career == null ? -1 : Career.ClubId; }
        }

        public int ManagerId
        {
            get { return Career == null ? -1 : Career.ManagerStaffId; }
        }

        public NewsSystem News
        {
            get { return Simulation == null ? null : Simulation.News; }
        }

        public TransferMarket Transfers
        {
            get { return Simulation == null ? null : Simulation.Transfers; }
        }

        public RelationshipSystem Relationships
        {
            get { return Simulation == null ? null : Simulation.Relationships; }
        }

        public GameDate Today
        {
            get { return World == null ? new GameDate(0) : World.Today; }
        }

        public string ClubName
        {
            get { return World == null ? "—" : World.ClubName(ClubId); }
        }

        /// <summary>
        /// Advances the world by a day and tells the interface. Kept here rather than in the UI so
        /// that "continue" means exactly the same thing however it is triggered.
        /// </summary>
        public void AdvanceDay()
        {
            if (Simulation == null) return;

            Simulation.AdvanceDay();

            if (Simulation.IsSeasonComplete() && World.Today.Month >= 6)
            {
                Simulation.RolloverSeason();
                if (Career != null) Career.SeasonsManaged++;
            }

            OnDayAdvanced.Raise();
        }

        /// <summary>
        /// Advances until something needs the manager's attention: his club's next fixture, or
        /// important news. This is the "continue" button's real behaviour.
        /// </summary>
        public int AdvanceUntilNextEvent(int maxDays)
        {
            int advanced = 0;

            for (int i = 0; i < maxDays; i++)
            {
                int next = World.NextFixtureFor(ClubId);
                if (next >= 0 && World.Fixtures[next].Date == World.Today.Day) break;

                AdvanceDay();
                advanced++;

                if (News != null && News.Items.Count > 0 && News.Items[0].Important) break;
            }

            return advanced;
        }

        /// <summary>The player's club's next match, or -1 if the season has finished.</summary>
        public int NextFixtureIndex()
        {
            return World == null ? -1 : World.NextFixtureFor(ClubId);
        }
    }
}
