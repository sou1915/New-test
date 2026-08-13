using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Everything a manager can do during a match. The UI calls only these methods, which keeps
    /// the rule that a tactical change always rebuilds the model and always lands on the timeline —
    /// there is no way to change a tactic without the pitch and the post-match analysis knowing.
    /// </summary>
    public sealed class MatchControl
    {
        private readonly MatchEngine _engine;
        private readonly WorldDatabase _db;

        public MatchControl(MatchEngine engine)
        {
            _engine = engine;
            _db = engine.Database;
        }

        public bool ChangeFormation(int side, int formationIndex)
        {
            MatchTeam team = _engine.TeamOf(side);
            string from = FormationCatalogue.NameOf(team.Tactics.FormationIndex);
            string to = FormationCatalogue.NameOf(formationIndex);
            if (from == to) return false;

            team.Tactics.ChangeFormation(formationIndex, true);
            ReassignSlotsAfterShapeChange(team);
            _engine.RefreshModels();

            _engine.Timeline.RecordFormationChange(_engine.Clock, side, from, to);
            _engine.Emit(MatchEventKind.TacticalChange, side, -1, _engine.BallPos);
            return true;
        }

        public bool ChangeInstruction(int side, int option, int value)
        {
            MatchTeam team = _engine.TeamOf(side);
            if (team.Tactics.Get(option) == value) return false;

            team.Tactics.Set(option, value);
            _engine.RefreshModels();

            _engine.Timeline.RecordInstructionChange(_engine.Clock, side,
                Tactic.NameOf(option), Tactic.LabelOf(option, value));
            _engine.Emit(MatchEventKind.TacticalChange, side, -1, _engine.BallPos);
            return true;
        }

        public bool ChangeRole(int side, int slot, int role, Duty duty)
        {
            MatchTeam team = _engine.TeamOf(side);
            Position position = team.Tactics.PositionAt(slot);
            if (!Roles.Allows(role, position)) return false;

            team.Tactics.SlotRole[slot] = (byte)role;
            team.Tactics.SlotDuty[slot] = (byte)duty;

            MatchPlayer p = team.OnPitch[slot];
            if (p != null)
            {
                p.Role = role;
                p.Duty = duty;
            }

            _engine.RefreshModels();
            _engine.Timeline.RecordInstructionChange(_engine.Clock, side,
                "Role at " + Positions.Name(position), Roles.NameOf(role));
            return true;
        }

        public bool ChangeIndividualInstruction(int side, int slot, int instruction, int value)
        {
            MatchTeam team = _engine.TeamOf(side);
            team.Tactics.SetIndividual(slot, instruction, value);
            _engine.RefreshModels();
            return true;
        }

        /// <summary>
        /// Brings a substitute on. Fails, rather than silently doing nothing, when the player is
        /// unavailable or the team has used its allocation.
        /// </summary>
        public bool Substitute(int side, int playerOff, int playerOn, out string reason)
        {
            MatchTeam team = _engine.TeamOf(side);

            if (team.SubsUsed >= team.SubsAllowed)
            {
                reason = "No substitutions remaining.";
                return false;
            }

            MatchPlayer off = team.FindByPlayerId(playerOff);
            MatchPlayer on = team.FindByPlayerId(playerOn);

            if (off == null || !off.OnPitch)
            {
                reason = "That player is not on the pitch.";
                return false;
            }

            if (on == null || on.OnPitch)
            {
                reason = "That player is not available on the bench.";
                return false;
            }

            int slot = off.Slot;
            if (slot < 0 || slot >= Formation.SlotCount)
            {
                reason = "Could not find a shirt for the substitution.";
                return false;
            }

            off.OnPitch = false;
            on.OnPitch = true;
            on.Slot = slot;
            on.Position = team.Tactics.PositionAt(slot);
            on.Role = team.Tactics.SlotRole[slot];
            on.Duty = (Duty)team.Tactics.SlotDuty[slot];
            on.IsGoalkeeper = on.Position == Position.GK;
            on.Pos = off.Pos;
            on.Target = off.Target;
            on.Velocity = Vec2.Zero;

            team.OnPitch[slot] = on;
            team.Tactics.Selection[slot] = playerOn;
            team.SubsUsed++;

            // A fresh pair of legs is exactly that: the substitute starts on full condition.
            on.Stamina = MathX.Max(on.Stamina, 92f);

            MatchEvent e = new MatchEvent();
            e.Kind = MatchEventKind.Substitution;
            e.Side = (byte)side;
            e.Player = playerOn;
            e.SecondaryPlayer = playerOff;
            e.Position = on.Pos;
            _engine.Emit(e);

            _engine.Timeline.RecordSubstitution(_engine.Clock, side,
                _db.PlayerName(playerOff), _db.PlayerName(playerOn));

            _engine.RefreshModels();
            reason = null;
            return true;
        }

        /// <summary>Applies a whole preset mid-match, e.g. switching to an all-out press.</summary>
        public void ApplyPreset(int side, int identity)
        {
            MatchTeam team = _engine.TeamOf(side);
            int[] previousSelection = (int[])team.Tactics.Selection.Clone();
            int previousFormation = team.Tactics.FormationIndex;

            team.Tactics.ApplyPreset(identity);

            // A preset must not wipe the eleven the manager picked.
            for (int i = 0; i < previousSelection.Length; i++)
            {
                team.Tactics.Selection[i] = previousSelection[i];
            }

            ReassignSlotsAfterShapeChange(team);
            _engine.RefreshModels();

            _engine.Timeline.RecordInstructionChange(_engine.Clock, side, "Approach",
                TacticalIdentities.Names[MathX.Clamp(identity, 0, TacticalIdentities.Count - 1)]);

            if (previousFormation != team.Tactics.FormationIndex)
            {
                _engine.Timeline.RecordFormationChange(_engine.Clock, side,
                    FormationCatalogue.NameOf(previousFormation),
                    FormationCatalogue.NameOf(team.Tactics.FormationIndex));
            }
        }

        /// <summary>
        /// After a shape change the same eleven occupy different positions. Each player's cached
        /// position and role are refreshed so the change reaches the pitch on the next tick.
        /// </summary>
        private void ReassignSlotsAfterShapeChange(MatchTeam team)
        {
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;

                p.Position = team.Tactics.PositionAt(slot);
                p.Role = team.Tactics.SlotRole[slot];
                p.Duty = (Duty)team.Tactics.SlotDuty[slot];
                p.IsGoalkeeper = p.Position == Position.GK;
            }
        }

        /// <summary>
        /// Swaps two players' shirts without a substitution — the cheapest tactical tweak there is,
        /// and one managers reach for constantly.
        /// </summary>
        public void SwapPositions(int side, int slotA, int slotB)
        {
            MatchTeam team = _engine.TeamOf(side);
            if (slotA == slotB) return;

            MatchPlayer a = team.OnPitch[slotA];
            MatchPlayer b = team.OnPitch[slotB];

            team.OnPitch[slotA] = b;
            team.OnPitch[slotB] = a;
            team.Tactics.SwapSlots(slotA, slotB);

            if (a != null) a.Slot = slotB;
            if (b != null) b.Slot = slotA;

            ReassignSlotsAfterShapeChange(team);
            _engine.RefreshModels();
        }

        /// <summary>
        /// The AI manager's in-match thinking. Deliberately modest: it reacts to the scoreline and
        /// to obvious problems rather than pretending to out-think the player.
        /// </summary>
        public void RunAiManager(int side, Rng rng)
        {
            MatchTeam team = _engine.TeamOf(side);
            MatchTeam opponent = _engine.Opponent(team);
            int minute = (int)(_engine.Clock / 60f);

            if (minute < 55) return;

            int goalDifference = team.Score - opponent.Score;

            // Chasing the game: push the line up and commit more bodies.
            if (goalDifference < 0 && minute >= 65)
            {
                if (team.Tactics.Get(Tactic.Mentality) < 4 && rng.Chance(0.35f))
                {
                    ChangeInstruction(side, Tactic.Mentality, team.Tactics.Get(Tactic.Mentality) + 1);
                }
                if (minute >= 75 && team.Tactics.Get(Tactic.DefensiveLine) < 4 && rng.Chance(0.25f))
                {
                    ChangeInstruction(side, Tactic.DefensiveLine, team.Tactics.Get(Tactic.DefensiveLine) + 1);
                }
            }

            // Protecting a lead.
            if (goalDifference > 0 && minute >= 75)
            {
                if (team.Tactics.Get(Tactic.Mentality) > 0 && rng.Chance(0.3f))
                {
                    ChangeInstruction(side, Tactic.Mentality, team.Tactics.Get(Tactic.Mentality) - 1);
                }
                if (team.Tactics.Get(Tactic.TimeWasting) < 4 && rng.Chance(0.4f))
                {
                    ChangeInstruction(side, Tactic.TimeWasting, team.Tactics.Get(Tactic.TimeWasting) + 1);
                }
            }

            // Tired legs get replaced.
            if (team.SubsUsed < team.SubsAllowed && rng.Chance(0.3f))
            {
                MatchPlayer weakest = null;
                for (int slot = 0; slot < Formation.SlotCount; slot++)
                {
                    MatchPlayer p = team.OnPitch[slot];
                    if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                    if (weakest == null || p.Stamina < weakest.Stamina) weakest = p;
                }

                if (weakest != null && weakest.Stamina < 55f)
                {
                    MatchPlayer replacement = FindBenchReplacement(team, weakest.Position);
                    if (replacement != null)
                    {
                        string reason;
                        Substitute(side, weakest.PlayerId, replacement.PlayerId, out reason);
                    }
                }
            }
        }

        private MatchPlayer FindBenchReplacement(MatchTeam team, Position position)
        {
            MatchPlayer best = null;
            float bestRating = -1f;

            for (int i = 0; i < team.Squad.Count; i++)
            {
                MatchPlayer p = team.Squad[i];
                if (p.OnPitch || p.SentOff) continue;
                if (p.IsGoalkeeper != (position == Position.GK)) continue;

                float rating = _db.Players.EffectiveAbility(p.PlayerId, position);
                if (rating > bestRating)
                {
                    bestRating = rating;
                    best = p;
                }
            }

            return best;
        }
    }
}
