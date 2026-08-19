using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Hiring and firing the backroom staff.
    ///
    /// Staff already drive training quality, scouting accuracy and youth development; this is the
    /// layer that lets the manager change them. Every refusal returns a reason rather than silently
    /// failing, so the interface can say why.
    /// </summary>
    public static class StaffMarket
    {
        /// <summary>How much a candidate wants to join, factoring club standing and his own.</summary>
        public static int WageDemand(WorldDatabase db, int staff, int club)
        {
            int current = db.Staff.Wage[staff];
            int clubReputation = db.Clubs.Reputation[club];
            int ownReputation = db.Staff.Reputation[staff];

            // Joining a bigger club is its own reward; dropping down needs compensating.
            float step = MathX.Remap(clubReputation - ownReputation, -60f, 60f, 1.45f, 1.05f);
            return MathX.Max(400, MathX.RoundToInt(current * step));
        }

        /// <summary>
        /// Whether a candidate would accept. Reputation is the gate: a well-regarded coach will not
        /// drop several divisions, however good the wage.
        /// </summary>
        public static bool WouldAccept(WorldDatabase db, Rng rng, int staff, int club, out string reason)
        {
            if (db.Staff.Club[staff] == club)
            {
                reason = "He already works here.";
                return false;
            }

            if (db.Staff.IsHuman[staff] != 0)
            {
                reason = "That is you.";
                return false;
            }

            int gap = db.Staff.Reputation[staff] - db.Clubs.Reputation[club];
            if (gap > 45)
            {
                reason = "He is out of our league — he would not consider us.";
                return false;
            }

            int wage = WageDemand(db, staff, club);
            long room = db.Clubs.WageBudget[club] - db.Clubs.WageSpend[club] - StaffWageBill(db, club);

            if (wage > room)
            {
                reason = "We cannot fit his wages into the budget.";
                return false;
            }

            // A candidate already in a job needs more persuading than a free agent.
            if (db.Staff.Club[staff] >= 0 && !rng.Chance(0.55f))
            {
                reason = "He has decided to stay where he is.";
                return false;
            }

            reason = null;
            return true;
        }

        public static bool Hire(WorldDatabase db, Rng rng, int staff, int club, out string reason)
        {
            if (!WouldAccept(db, rng, staff, club, out reason)) return false;

            int previous = db.Staff.Club[staff];
            if (previous >= 0 && db.Clubs.ManagerId[previous] == staff)
            {
                db.Clubs.ManagerId[previous] = -1;
            }

            db.Staff.Club[staff] = club;
            db.Staff.Wage[staff] = WageDemand(db, staff, club);
            db.Staff.ContractExpiry[staff] = GameDate.FromYmd(db.Today.Year + 3, 6, 30).Day;

            if (db.Staff.Role[staff] == (byte)StaffRole.Manager)
            {
                db.Clubs.ManagerId[club] = staff;
            }

            reason = null;
            return true;
        }

        /// <summary>
        /// Dismisses a member of staff. The club pays out the remainder of the contract, which is
        /// what stops churning through coaches being free.
        /// </summary>
        public static bool Dismiss(WorldDatabase db, int staff, int club, out string reason, out long payoff)
        {
            payoff = 0;

            if (db.Staff.Club[staff] != club)
            {
                reason = "He does not work here.";
                return false;
            }

            if (db.Staff.IsHuman[staff] != 0)
            {
                reason = "You cannot dismiss yourself.";
                return false;
            }

            int weeksRemaining = MathX.Max(0, (db.Staff.ContractExpiry[staff] - db.Today.Day) / 7);
            payoff = (long)db.Staff.Wage[staff] * MathX.Min(weeksRemaining, 52);

            if (payoff > db.Clubs.Balance[club])
            {
                reason = "We cannot afford to pay off his contract.";
                return false;
            }

            db.Clubs.Balance[club] -= payoff;
            db.Staff.Club[staff] = -1;

            if (db.Clubs.ManagerId[club] == staff) db.Clubs.ManagerId[club] = -1;

            reason = null;
            return true;
        }

        /// <summary>Weekly wage bill for a club's non-playing staff.</summary>
        public static long StaffWageBill(WorldDatabase db, int club)
        {
            long total = 0;
            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] == club) total += db.Staff.Wage[s];
            }
            return total;
        }

        /// <summary>
        /// Candidates for a role. Free agents first, then employed staff a club of this standing
        /// could realistically approach.
        /// </summary>
        public static void Candidates(WorldDatabase db, int club, StaffRole role, int limit,
            List<int> into)
        {
            into.Clear();
            int clubReputation = db.Clubs.Reputation[club];

            for (int s = 0; s < db.Staff.Count && into.Count < limit; s++)
            {
                if (db.Staff.Role[s] != (byte)role) continue;
                if (db.Staff.Club[s] == club) continue;
                if (db.Staff.IsHuman[s] != 0) continue;
                if (db.Staff.Reputation[s] - clubReputation > 45) continue;

                into.Add(s);
            }

            // Best first, so the shortlist is useful without sorting on the screen.
            into.Sort((a, b) => Rating(db, b, role).CompareTo(Rating(db, a, role)));
        }

        /// <summary>A single number for how good someone is at the job being filled.</summary>
        public static float Rating(WorldDatabase db, int staff, StaffRole role)
        {
            switch (role)
            {
                case StaffRole.Coach:
                    return Average(db, staff, StaffAttr.Technical, StaffAttr.Tactical, StaffAttr.Mental);
                case StaffRole.FitnessCoach:
                    return Average(db, staff, StaffAttr.Fitness, StaffAttr.Determination, StaffAttr.Motivating);
                case StaffRole.GoalkeepingCoach:
                    return Average(db, staff, StaffAttr.GoalkeeperCoaching, StaffAttr.Technical, StaffAttr.Mental);
                case StaffRole.YouthCoach:
                    return Average(db, staff, StaffAttr.WorkingWithYouth, StaffAttr.Technical, StaffAttr.Motivating);
                case StaffRole.Scout:
                    return Average(db, staff, StaffAttr.JudgingAbility, StaffAttr.JudgingPotential, StaffAttr.Adaptability);
                case StaffRole.Physio:
                    return Average(db, staff, StaffAttr.Physiotherapy, StaffAttr.Fitness, StaffAttr.Determination);
                case StaffRole.Analyst:
                    return Average(db, staff, StaffAttr.Analysis, StaffAttr.Tactical, StaffAttr.Mental);
                case StaffRole.AssistantManager:
                    return Average(db, staff, StaffAttr.Tactical, StaffAttr.ManManagement, StaffAttr.JudgingAbility);
                case StaffRole.DirectorOfFootball:
                    return Average(db, staff, StaffAttr.Negotiating, StaffAttr.JudgingAbility, StaffAttr.ManManagement);
                default:
                    return Average(db, staff, StaffAttr.Tactical, StaffAttr.ManManagement, StaffAttr.Motivating);
            }
        }

        private static float Average(WorldDatabase db, int staff, int a, int b, int c)
        {
            return (db.Staff.GetAttr(staff, a) + db.Staff.GetAttr(staff, b)
                    + db.Staff.GetAttr(staff, c)) / 3f;
        }

        /// <summary>The attributes worth showing for a given role, in the order to show them.</summary>
        public static int[] KeyAttributesFor(StaffRole role)
        {
            switch (role)
            {
                case StaffRole.Coach:
                    return new[] { StaffAttr.Technical, StaffAttr.Tactical, StaffAttr.Mental, StaffAttr.Attacking, StaffAttr.Defending };
                case StaffRole.FitnessCoach:
                    return new[] { StaffAttr.Fitness, StaffAttr.Determination, StaffAttr.Motivating };
                case StaffRole.GoalkeepingCoach:
                    return new[] { StaffAttr.GoalkeeperCoaching, StaffAttr.Technical, StaffAttr.Mental };
                case StaffRole.YouthCoach:
                    return new[] { StaffAttr.WorkingWithYouth, StaffAttr.Technical, StaffAttr.Motivating };
                case StaffRole.Scout:
                    return new[] { StaffAttr.JudgingAbility, StaffAttr.JudgingPotential, StaffAttr.Adaptability };
                case StaffRole.Physio:
                    return new[] { StaffAttr.Physiotherapy, StaffAttr.Fitness };
                case StaffRole.Analyst:
                    return new[] { StaffAttr.Analysis, StaffAttr.Tactical };
                case StaffRole.AssistantManager:
                    return new[] { StaffAttr.Tactical, StaffAttr.ManManagement, StaffAttr.JudgingAbility, StaffAttr.Motivating };
                default:
                    return new[] { StaffAttr.Tactical, StaffAttr.ManManagement, StaffAttr.Negotiating };
            }
        }
    }
}
