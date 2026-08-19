using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// The official. Referees are not neutral machines: each has tendencies that persist for the
    /// whole match, so a card-happy official genuinely changes how aggressive a tactic can be.
    /// </summary>
    public sealed class RefereeAI
    {
        private readonly Rng _rng;

        public string Name = "Referee";

        /// <summary>0 lenient .. 1 strict. Drives how readily contact becomes a foul.</summary>
        public float Strictness;

        /// <summary>0 reluctant .. 1 eager with the cards.</summary>
        public float CardTendency;

        /// <summary>How often play is allowed to continue rather than being pulled back.</summary>
        public float AdvantageTendency;

        /// <summary>Consistency of decisions; low means the same challenge gets different calls.</summary>
        public float Consistency;

        /// <summary>How much home crowd pressure sways marginal decisions.</summary>
        public float HomeBias;

        private float _stoppageAccumulated;
        private float _advantageTimer;
        private MatchPlayer _advantageBeneficiaryFouled;

        public RefereeAI(Rng rng)
        {
            _rng = rng;
        }

        /// <summary>
        /// Picks an official for this fixture. Seeded from the clubs so the same match always draws
        /// the same referee within a save, which keeps replays consistent.
        /// </summary>
        public void AssignForMatch(WorldDatabase db, int homeClub, int awayClub)
        {
            Rng local = _rng.Fork((ulong)(homeClub * 7919 + awayClub * 104729));

            Strictness = MathX.Clamp01(local.Gaussian(0.5f, 0.2f));
            CardTendency = MathX.Clamp01(local.Gaussian(0.5f, 0.22f));
            AdvantageTendency = MathX.Clamp01(local.Gaussian(0.45f, 0.2f));
            Consistency = MathX.Clamp01(local.Gaussian(0.65f, 0.15f));
            HomeBias = MathX.Clamp01(local.Gaussian(0.35f, 0.15f));

            int region = db.Nations.Count > 0 ? db.Nations.NameRegion[db.Clubs.Nation[homeClub]] : 0;
            string[] first = NameData.FirstNames(region);
            string[] last = NameData.LastNames(region);
            Name = first[local.Next(first.Length)] + " " + last[local.Next(last.Length)];

            _stoppageAccumulated = 0f;
            _advantageTimer = 0f;
        }

        public string Style
        {
            get
            {
                if (CardTendency > 0.72f) return "Card-happy";
                if (Strictness > 0.7f) return "Strict";
                if (AdvantageTendency > 0.7f) return "Plays advantage";
                if (Strictness < 0.3f) return "Lenient";
                return "Balanced";
            }
        }

        public void Update(MatchEngine engine, float dt)
        {
            if (_advantageTimer > 0f)
            {
                _advantageTimer -= dt;
                if (_advantageTimer <= 0f)
                {
                    // Advantage did not materialise; the whistle goes after all.
                    if (_advantageBeneficiaryFouled != null)
                    {
                        MatchTeam team = engine.TeamOf(_advantageBeneficiaryFouled.Side);
                        engine.BeginFreeKick(team.Side, _advantageBeneficiaryFouled.Pos, false);
                    }
                    _advantageBeneficiaryFouled = null;
                }
            }
        }

        /// <summary>
        /// Called by the resolver when a challenge goes wrong. Decides foul, advantage, card and
        /// whether it happened inside the area.
        /// </summary>
        public void RegisterFoul(MatchEngine engine, MatchPlayer offender, MatchPlayer victim, Vec2 where)
        {
            MatchTeam offendingTeam = engine.TeamOf(offender.Side);
            MatchTeam victimTeam = engine.TeamOf(victim.Side);

            // A lenient referee waves some of this away entirely.
            float callChance = MathX.Lerp(0.55f, 0.95f, Strictness);
            if (offendingTeam.Side == 0) callChance -= HomeBias * 0.08f;
            else callChance += HomeBias * 0.08f;

            if (!_rng.Chance(MathX.Clamp01(callChance)))
            {
                return;
            }

            offender.Fouls++;
            victim.FoulsSuffered++;
            offendingTeam.Stats.Fouls++;
            offender.Action = PlayerAction.Foul;
            offender.ActionTimer = 0.5f;

            _stoppageAccumulated += _rng.Range(12f, 30f);

            engine.Emit(MatchEventKind.Foul, offender.Side, offender.PlayerId, where);

            // Penalty?
            bool inArea = Pitch.InPenaltyArea(where, victimTeam.AttackingPositiveY);
            if (inArea)
            {
                IssueCards(engine, offender, victim, where, true);
                engine.BeginFreeKick(victimTeam.Side, where, true);
                return;
            }

            // Advantage: only worth playing if the victim's team kept the ball in a useful spot.
            bool advantageous = PlayerBrain.AdvancedY(victimTeam, where) > Pitch.Length * 0.5f;
            if (advantageous && _rng.Chance(AdvantageTendency))
            {
                engine.Emit(MatchEventKind.Advantage, victimTeam.Side, victim.PlayerId, where);
                _advantageTimer = 3f;
                _advantageBeneficiaryFouled = victim;
                IssueCards(engine, offender, victim, where, false);
                return;
            }

            IssueCards(engine, offender, victim, where, false);
            engine.BeginFreeKick(victimTeam.Side, where, false);
        }

        private void IssueCards(MatchEngine engine, MatchPlayer offender, MatchPlayer victim,
            Vec2 where, bool penalty)
        {
            MatchTeam team = engine.TeamOf(offender.Side);
            MatchTeam victimTeam = engine.TeamOf(victim.Side);

            // Base severity from how reckless the challenge was, which correlates with aggression
            // and with the tackling instruction the manager set.
            float severity = MathX.Remap(offender.Aggression, 1f, 20f, 0.1f, 0.45f);
            severity *= team.Model.FoulProbabilityScale;
            severity += team.Model.TacticalFoulChance * 0.35f;
            if (penalty) severity += 0.25f;

            // Denying a clear scoring opportunity is treated far more seriously.
            bool goalScoringChance = Vec2.Distance(where, victimTeam.AttackingGoal) < 25f
                                     && PlayerBrain.AdvancedY(victimTeam, where) > Pitch.Length * 0.7f;
            if (goalScoringChance) severity += 0.3f;

            float cardChance = MathX.Clamp01(severity * MathX.Lerp(0.7f, 1.5f, CardTendency));
            if (!_rng.Chance(cardChance)) return;

            // Straight red for the worst of it, otherwise a booking.
            bool straightRed = goalScoringChance && _rng.Chance(0.30f + CardTendency * 0.2f);

            if (straightRed)
            {
                SendOff(engine, offender, where);
                return;
            }

            offender.YellowCards++;
            team.Stats.YellowCards++;
            engine.Emit(MatchEventKind.YellowCard, offender.Side, offender.PlayerId, where);
            offender.AdjustRating(-0.25f);

            if (offender.YellowCards >= 2)
            {
                SendOff(engine, offender, where);
            }
        }

        private void SendOff(MatchEngine engine, MatchPlayer offender, Vec2 where)
        {
            MatchTeam team = engine.TeamOf(offender.Side);

            offender.RedCard = true;
            offender.SentOff = true;
            offender.OnPitch = false;
            team.Stats.RedCards++;
            offender.AdjustRating(-1.5f);

            if (offender.Slot >= 0 && offender.Slot < Formation.SlotCount)
            {
                team.OnPitch[offender.Slot] = null;
            }

            engine.Emit(MatchEventKind.RedCard, offender.Side, offender.PlayerId, where);

            // Ten men changes everything about how the team should be set up.
            engine.RefreshModels();
        }

        /// <summary>Stoppage time for the period, from the incidents the referee actually saw.</summary>
        public float CalculateAddedTime(MatchEngine engine, int half)
        {
            float baseTime = _stoppageAccumulated;

            // Goals and substitutions eat time too.
            int goals = engine.Home.Score + engine.Away.Score;
            baseTime += goals * 25f;
            baseTime += (engine.Home.SubsUsed + engine.Away.SubsUsed) * 20f;

            // Referees round to whole minutes and rarely go below one.
            float minutes = MathX.Clamp(baseTime / 60f, 1f, 9f);
            minutes = (float)MathX.RoundToInt(minutes);

            _stoppageAccumulated = 0f;
            return minutes * 60f;
        }
    }
}
