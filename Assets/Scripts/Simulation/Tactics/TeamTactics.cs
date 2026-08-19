using System;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Per-player instruction slots. Each is stored as a byte where
    /// <see cref="PlayerInstr.UseTeamDefault"/> means "inherit whatever the team is doing", which
    /// is how the tactics screen can show an individual override without duplicating team state.
    /// </summary>
    public static class PlayerInstr
    {
        public const byte UseTeamDefault = 255;

        public const int ClosingDown = 0;
        public const int Tackling = 1;
        public const int PassLength = 2;
        public const int Dribbling = 3;
        public const int Shooting = 4;
        public const int Crossing = 5;
        public const int Roam = 6;
        public const int HoldPosition = 7;
        public const int GetForward = 8;
        public const int MoveIntoChannels = 9;
        public const int StayWide = 10;
        public const int CutInside = 11;
        public const int TightMark = 12;
        public const int RunWithBall = 13;
        public const int ThroughBalls = 14;
        public const int MarkOpponentSlot = 15;
        public const int PressMore = 16;
        public const int EaseOffTackles = 17;

        public const int Count = 18;

        public static readonly string[] Names =
        {
            "Closing Down", "Tackling", "Pass Length", "Dribbling", "Shooting", "Crossing",
            "Roam From Position", "Hold Position", "Get Forward", "Move Into Channels",
            "Stay Wide", "Cut Inside", "Tight Marking", "Run With Ball", "Try Through Balls",
            "Mark Opponent", "Press More", "Ease Off Tackles"
        };

        private static readonly string[] ThreeStep = { "Less", "Default", "More" };
        private static readonly string[] OffOn = { "Off", "On" };
        private static readonly string[] FiveStep = { "Much Less", "Less", "Default", "More", "Much More" };

        public static string[] LabelsFor(int instruction)
        {
            switch (instruction)
            {
                case ClosingDown: return FiveStep;
                case Tackling:
                case PassLength:
                case Dribbling:
                case Shooting:
                case Crossing:
                case RunWithBall:
                case ThroughBalls: return ThreeStep;
                case MarkOpponentSlot: return null; // opponent picker, not a stepper
                default: return OffOn;
            }
        }

        public static int StepsFor(int instruction)
        {
            string[] labels = LabelsFor(instruction);
            return labels == null ? 12 : labels.Length;
        }
    }

    /// <summary>
    /// Everything a manager has decided: shape, eleven names, roles, duties, team instructions and
    /// individual instructions. One of these exists per team per match, and the match engine reads
    /// it live — changing a value mid-match changes behaviour on the next tick, which is the whole
    /// point of the tactical layer.
    /// </summary>
    public sealed class TeamTactics
    {
        public int FormationIndex;

        /// <summary>Non-null only when the manager has dragged slots into a custom shape.</summary>
        public FormationSlot[] CustomSlots;

        public readonly byte[] Settings = new byte[Tactic.Count];

        /// <summary>Player ids for the starting eleven, indexed by formation slot.</summary>
        public readonly int[] Selection = new int[Formation.SlotCount];

        public readonly byte[] SlotRole = new byte[Formation.SlotCount];
        public readonly byte[] SlotDuty = new byte[Formation.SlotCount];

        /// <summary>Slot-major individual instructions: slot * PlayerInstr.Count + instruction.</summary>
        public readonly byte[] Individual = new byte[Formation.SlotCount * PlayerInstr.Count];

        public int[] Bench = new int[9];
        public int BenchCount;

        public int Captain = -1;
        public int PenaltyTaker = -1;
        public int CornerTaker = -1;
        public int FreeKickTaker = -1;

        public TeamTactics()
        {
            ResetToDefaults();
        }

        public void ResetToDefaults()
        {
            for (int i = 0; i < Tactic.Count; i++) Settings[i] = Tactic.DefaultOf(i);
            for (int i = 0; i < Formation.SlotCount; i++) Selection[i] = -1;
            for (int i = 0; i < Individual.Length; i++) Individual[i] = PlayerInstr.UseTeamDefault;
            for (int i = 0; i < Bench.Length; i++) Bench[i] = -1;
            BenchCount = 0;
            FormationIndex = 0;
            CustomSlots = null;
            ApplyDefaultRoles();
        }

        public void ApplyDefaultRoles()
        {
            FormationSlot[] slots = Slots();
            for (int i = 0; i < Formation.SlotCount && i < slots.Length; i++)
            {
                SlotRole[i] = (byte)Roles.DefaultFor(slots[i].Position);
                SlotDuty[i] = (byte)Roles.DefaultDutyFor(slots[i].Position);
            }
        }

        /// <summary>The shape currently in use, custom slots taking precedence.</summary>
        public FormationSlot[] Slots()
        {
            return CustomSlots ?? FormationCatalogue.Get(FormationIndex).Slots;
        }

        public Position PositionAt(int slot)
        {
            FormationSlot[] slots = Slots();
            if (slot < 0 || slot >= slots.Length) return Position.MC;
            return slots[slot].Position;
        }

        public byte Get(int option)
        {
            return Settings[option];
        }

        public void Set(int option, int value)
        {
            Settings[option] = (byte)MathX.Clamp(value, 0, Tactic.StepsOf(option) - 1);
        }

        public bool IsOn(int option)
        {
            return Settings[option] != 0;
        }

        /// <summary>Value normalised to 0..1 across the option's range, which is what the model wants.</summary>
        public float Normalised(int option)
        {
            int steps = Tactic.StepsOf(option);
            if (steps <= 1) return 0f;
            return Settings[option] / (float)(steps - 1);
        }

        /// <summary>Value centred on 0, running -1..+1. Used for options with a neutral middle.</summary>
        public float Centred(int option)
        {
            return Normalised(option) * 2f - 1f;
        }

        public byte GetIndividual(int slot, int instruction)
        {
            return Individual[slot * PlayerInstr.Count + instruction];
        }

        public void SetIndividual(int slot, int instruction, int value)
        {
            Individual[slot * PlayerInstr.Count + instruction] = (byte)value;
        }

        public void ClearIndividual(int slot, int instruction)
        {
            Individual[slot * PlayerInstr.Count + instruction] = PlayerInstr.UseTeamDefault;
        }

        public bool HasIndividual(int slot, int instruction)
        {
            return Individual[slot * PlayerInstr.Count + instruction] != PlayerInstr.UseTeamDefault;
        }

        /// <summary>
        /// Resolves an individual instruction to a concrete value, falling back to the team-wide
        /// equivalent when the player has no override.
        /// </summary>
        public int ResolveIndividual(int slot, int instruction, int teamFallback)
        {
            byte value = GetIndividual(slot, instruction);
            return value == PlayerInstr.UseTeamDefault ? teamFallback : value;
        }

        public void ChangeFormation(int formationIndex, bool keepRoles)
        {
            FormationIndex = formationIndex;
            CustomSlots = null;
            if (!keepRoles) ApplyDefaultRoles();
            else ReconcileRoles();
        }

        /// <summary>
        /// After a shape change, any role that no longer fits its slot's position is swapped for
        /// that position's default. Without this a 4-3-3 to 5-3-2 switch would leave a winger's
        /// role attached to a centre back.
        /// </summary>
        public void ReconcileRoles()
        {
            FormationSlot[] slots = Slots();
            for (int i = 0; i < Formation.SlotCount && i < slots.Length; i++)
            {
                Position position = slots[i].Position;
                if (!Roles.Allows(SlotRole[i], position))
                {
                    SlotRole[i] = (byte)Roles.DefaultFor(position);
                }
                if (!Roles.AllowsDuty(SlotRole[i], (Duty)SlotDuty[i]))
                {
                    SlotDuty[i] = (byte)Roles.DefaultDutyFor(position);
                }
            }
        }

        public int SlotOfPlayer(int player)
        {
            for (int i = 0; i < Formation.SlotCount; i++)
            {
                if (Selection[i] == player) return i;
            }
            return -1;
        }

        public bool IsSelected(int player)
        {
            return SlotOfPlayer(player) >= 0;
        }

        public bool IsOnBench(int player)
        {
            for (int i = 0; i < BenchCount; i++)
            {
                if (Bench[i] == player) return true;
            }
            return false;
        }

        public void SwapSlots(int slotA, int slotB)
        {
            int tmp = Selection[slotA];
            Selection[slotA] = Selection[slotB];
            Selection[slotB] = tmp;
        }

        public TeamTactics Clone()
        {
            TeamTactics copy = new TeamTactics();
            copy.FormationIndex = FormationIndex;
            copy.CustomSlots = CustomSlots == null ? null : (FormationSlot[])CustomSlots.Clone();
            Array.Copy(Settings, copy.Settings, Settings.Length);
            Array.Copy(Selection, copy.Selection, Selection.Length);
            Array.Copy(SlotRole, copy.SlotRole, SlotRole.Length);
            Array.Copy(SlotDuty, copy.SlotDuty, SlotDuty.Length);
            Array.Copy(Individual, copy.Individual, Individual.Length);
            copy.Bench = (int[])Bench.Clone();
            copy.BenchCount = BenchCount;
            copy.Captain = Captain;
            copy.PenaltyTaker = PenaltyTaker;
            copy.CornerTaker = CornerTaker;
            copy.FreeKickTaker = FreeKickTaker;
            return copy;
        }

        /// <summary>Number of team settings that differ from the shipped defaults.</summary>
        public int ChangedFromDefaultCount()
        {
            int count = 0;
            for (int i = 0; i < Tactic.Count; i++)
            {
                if (Settings[i] != Tactic.DefaultOf(i)) count++;
            }
            return count;
        }

        // ---- presets ----------------------------------------------------------

        /// <summary>
        /// Applies a coherent starting point. Presets exist so a manager is never staring at 88
        /// sliders with no idea where to begin, and so AI clubs can express a tactical identity.
        /// </summary>
        public void ApplyPreset(int identity)
        {
            ResetToDefaults();

            switch (identity)
            {
                case TacticalIdentities.Possession:
                    FormationIndex = FormationCatalogue.IndexOf("4-3-3");
                    Set(Tactic.PassingDirectness, 1);
                    Set(Tactic.Tempo, 2);
                    Set(Tactic.PossessionFocus, 4);
                    Set(Tactic.DefensiveLine, 3);
                    Set(Tactic.LineOfEngagement, 3);
                    Set(Tactic.PressingIntensity, 3);
                    Set(Tactic.CounterPress, 1);
                    Set(Tactic.PlayOutOfDefence, 1);
                    Set(Tactic.BuildFromGoalkeeper, 2);
                    Set(Tactic.WorkBallIntoBox, 1);
                    Set(Tactic.AttackingApproach, 2);
                    Set(Tactic.AttackingWidth, 3);
                    break;

                case TacticalIdentities.CounterAttack:
                    FormationIndex = FormationCatalogue.IndexOf("4-4-2");
                    Set(Tactic.DefensiveLine, 1);
                    Set(Tactic.LineOfEngagement, 1);
                    Set(Tactic.DefensiveBlock, 0);
                    Set(Tactic.PressingIntensity, 1);
                    Set(Tactic.PassingDirectness, 4);
                    Set(Tactic.Tempo, 3);
                    Set(Tactic.CounterAttackTrigger, 4);
                    Set(Tactic.CounterAttackSpeed, 4);
                    Set(Tactic.AttackingApproach, 0);
                    Set(Tactic.Compactness, 4);
                    Set(Tactic.DefensiveTransition, 0);
                    break;

                case TacticalIdentities.HighPress:
                    FormationIndex = FormationCatalogue.IndexOf("4-2-3-1");
                    Set(Tactic.PressingIntensity, 4);
                    Set(Tactic.PressingTrigger, 4);
                    Set(Tactic.PressingLine, 2);
                    Set(Tactic.CounterPress, 1);
                    Set(Tactic.PressTheGoalkeeper, 1);
                    Set(Tactic.HuntTheBall, 1);
                    Set(Tactic.DefensiveLine, 4);
                    Set(Tactic.LineOfEngagement, 4);
                    Set(Tactic.OffsideTrap, 1);
                    Set(Tactic.DefensiveTransition, 2);
                    Set(Tactic.Tempo, 3);
                    break;

                case TacticalIdentities.Defensive:
                    FormationIndex = FormationCatalogue.IndexOf("5-4-1");
                    Set(Tactic.Mentality, 1);
                    Set(Tactic.DefensiveLine, 1);
                    Set(Tactic.LineOfEngagement, 0);
                    Set(Tactic.DefensiveBlock, 0);
                    Set(Tactic.Compactness, 4);
                    Set(Tactic.DefensiveWidth, 1);
                    Set(Tactic.PressingIntensity, 1);
                    Set(Tactic.HoldShapeInAttack, 1);
                    Set(Tactic.ProtectTheLead, 2);
                    Set(Tactic.RegroupOnLoss, 1);
                    break;

                case TacticalIdentities.DirectPhysical:
                    FormationIndex = FormationCatalogue.IndexOf("4-4-2");
                    Set(Tactic.PassingDirectness, 4);
                    Set(Tactic.BuildFromGoalkeeper, 0);
                    Set(Tactic.TargetMan, 1);
                    Set(Tactic.CrossFrequency, 4);
                    Set(Tactic.CrossType, 2);
                    Set(Tactic.Aggression, 4);
                    Set(Tactic.TacklingIntensity, 2);
                    Set(Tactic.LongThrows, 1);
                    Set(Tactic.AttackingApproach, 3);
                    break;

                case TacticalIdentities.WingPlay:
                    FormationIndex = FormationCatalogue.IndexOf("4-2-3-1 Wide");
                    Set(Tactic.AttackingWidth, 4);
                    Set(Tactic.TeamWidth, 4);
                    Set(Tactic.CrossFrequency, 4);
                    Set(Tactic.HugTouchline, 1);
                    Set(Tactic.OverlapLeft, 1);
                    Set(Tactic.OverlapRight, 1);
                    Set(Tactic.FinalThirdFocus, 0);
                    Set(Tactic.PlayDownLeft, 1);
                    Set(Tactic.PlayDownRight, 1);
                    Set(Tactic.SwitchPlay, 2);
                    break;

                default:
                    FormationIndex = FormationCatalogue.IndexOf("4-2-3-1");
                    break;
            }

            ApplyDefaultRoles();
        }
    }
}
