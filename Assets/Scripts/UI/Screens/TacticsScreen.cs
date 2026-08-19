using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The tactics screen: shape on the left, instructions on the right.
    ///
    /// All 88 team instructions are reachable here, grouped into eight categories so the manager is
    /// never scrolling through one enormous list. Each control is a stepper rather than a slider —
    /// every option has a small number of discrete steps, and steppers are far easier to hit
    /// accurately with a thumb than a draggable handle.
    /// </summary>
    public sealed class TacticsScreen : UIScreen
    {
        public override string Title { get { return "Tactics"; } }

        private VisualElement _pitchPanel;
        private VisualElement _pitch;
        private VisualElement _instructionPanel;
        private ScrollView _instructionList;
        private Label _formationLabel;
        private Label _summaryLabel;

        private int _category;

        private static readonly string[] CategoryLabels =
        {
            "Shape", "Defend", "Press", "Possess", "Attack", "Transit", "Set", "Manage"
        };

        private TeamTactics Tactics
        {
            get { return Context == null || Context.Career == null ? null : Context.Career.Tactics; }
        }

        protected override void Build()
        {
            VisualElement columns = Widgets.Row();
            columns.style.flexGrow = 1f;
            columns.style.alignItems = Align.Stretch;
            Root.Add(columns);

            _pitchPanel = Widgets.Column();
            _pitchPanel.style.flexGrow = 1.15f;
            _pitchPanel.style.flexBasis = 0f;
            columns.Add(_pitchPanel);

            columns.Add(Widgets.Gap(Theme.Gutter));

            _instructionPanel = Widgets.Column();
            _instructionPanel.style.flexGrow = 1f;
            _instructionPanel.style.flexBasis = 0f;
            columns.Add(_instructionPanel);

            BuildPitchPanel();
            BuildInstructionPanel();
        }

        private void BuildPitchPanel()
        {
            VisualElement header = Widgets.Row(Theme.MinTouchTarget);

            _formationLabel = Widgets.Text("", Theme.FontLarge, Theme.Gold, FontStyle.Bold);
            _formationLabel.style.flexGrow = 1f;
            header.Add(_formationLabel);

            header.Add(Widgets.SecondaryButton("Change Shape", OpenFormationPicker));
            _pitchPanel.Add(header);

            _summaryLabel = Widgets.Text("", Theme.FontTiny, Theme.Muted);
            _summaryLabel.style.whiteSpace = WhiteSpace.Normal;
            _summaryLabel.style.marginBottom = Theme.S(6);
            _pitchPanel.Add(_summaryLabel);

            // The pitch is a plain panel; slot markers are absolutely positioned onto it as a
            // percentage of its size, so it reshapes correctly on any aspect ratio.
            _pitch = new VisualElement();
            _pitch.style.flexGrow = 1f;
            _pitch.style.backgroundColor = new Color(0.086f, 0.196f, 0.114f);
            Widgets.SetBorderRadius(_pitch, 6f);
            Widgets.SetBorderWidth(_pitch, 1f);
            Widgets.SetBorderColor(_pitch, Theme.Line);
            _pitchPanel.Add(_pitch);

            VisualElement presets = Widgets.Row(Theme.MinTouchTarget);
            presets.style.marginTop = Theme.S(8);
            presets.Add(Widgets.SecondaryButton("Presets", OpenPresetPicker));
            presets.Add(Widgets.Gap(6f));
            presets.Add(Widgets.SecondaryButton("Auto-Pick", AutoPick));
            _pitchPanel.Add(presets);
        }

        private void BuildInstructionPanel()
        {
            VisualElement tabs = Widgets.Tabs(CategoryLabels, _category, index =>
            {
                _category = index;
                Refresh();
            });
            _instructionPanel.Add(tabs);

            _instructionList = Widgets.Scroll();
            _instructionPanel.Add(_instructionList);
        }

        public override void Refresh()
        {
            if (Tactics == null) return;

            RefreshPitch();
            RefreshInstructions();
            RefreshTabs();
        }

        private void RefreshTabs()
        {
            // Rebuild the tab bar so the selected underline follows the current category.
            _instructionPanel.RemoveAt(0);
            VisualElement tabs = Widgets.Tabs(CategoryLabels, _category, index =>
            {
                _category = index;
                Refresh();
            });
            _instructionPanel.Insert(0, tabs);
        }

        private void RefreshPitch()
        {
            TeamTactics tactics = Tactics;
            WorldDatabase db = Context.World;

            _formationLabel.text = FormationCatalogue.NameOf(tactics.FormationIndex);
            _summaryLabel.text = DescribeApproach(tactics);

            _pitch.Clear();

            FormationSlot[] slots = tactics.Slots();

            for (int i = 0; i < Formation.SlotCount && i < slots.Length; i++)
            {
                int slot = i;
                FormationSlot definition = slots[i];

                VisualElement marker = Widgets.Column();
                marker.style.position = UnityEngine.UIElements.Position.Absolute;

                // Slot X is 0..100 across the pitch, Y is 0..100 up it. The panel's origin is
                // top-left, so Y is inverted to put the goalkeeper at the bottom.
                marker.style.left = Length.Percent(MathX.Clamp(definition.X - 7f, 0f, 86f));
                marker.style.top = Length.Percent(MathX.Clamp(100f - definition.Y - 8f, 0f, 88f));
                marker.style.width = Length.Percent(14f);
                marker.style.alignItems = Align.Center;

                int playerId = tactics.Selection[i];
                string name = playerId >= 0 ? db.PlayerShortName(playerId) : "Empty";

                VisualElement chip = new VisualElement();
                chip.style.backgroundColor = playerId >= 0 ? Theme.Charcoal : Theme.CharcoalLighter;
                chip.style.minHeight = Theme.S(Theme.MinTouchTarget);
                chip.style.width = Length.Percent(100f);
                chip.style.alignItems = Align.Center;
                chip.style.justifyContent = Justify.Center;
                Widgets.SetBorderRadius(chip, 4f);
                Widgets.SetBorderWidth(chip, 1f);
                Widgets.SetBorderColor(chip, Theme.Gold);

                chip.Add(Widgets.Text(Positions.Name(definition.Position), Theme.FontTiny, Theme.Gold,
                    FontStyle.Bold));

                Label nameLabel = Widgets.Text(name, Theme.FontTiny, Theme.White);
                nameLabel.style.whiteSpace = WhiteSpace.Normal;
                nameLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                chip.Add(nameLabel);

                Label roleLabel = Widgets.Text(Roles.Get(tactics.SlotRole[i]).ShortName,
                    Theme.FontTiny, Theme.Muted);
                chip.Add(roleLabel);

                chip.RegisterCallback<ClickEvent>(_ => OpenSlotEditor(slot));
                marker.Add(chip);

                _pitch.Add(marker);
            }
        }

        /// <summary>
        /// A plain-language summary of what the current settings will actually do, derived from the
        /// tactical model rather than written per formation — so it stays honest when the manager
        /// changes something.
        /// </summary>
        private string DescribeApproach(TeamTactics tactics)
        {
            TacticalModel model = new TacticalModel();
            model.Rebuild(tactics, MatchSituation.Neutral());

            string line = model.DefensiveLineY > 46f ? "a high line"
                : model.DefensiveLineY < 30f ? "a deep line" : "a standard line";

            string press = model.PressingAggression > 0.75f ? "pressing hard"
                : model.PressingAggression < 0.35f ? "sitting off" : "pressing selectively";

            string passing = model.PassLengthMean > 24f ? "going direct"
                : model.PassLengthMean < 13f ? "playing short" : "mixing the passing";

            string focus = model.CentreChannelWeight > 0.45f ? "through the middle"
                : model.LeftChannelWeight > 0.40f ? "down the left"
                : model.RightChannelWeight > 0.40f ? "down the right" : "on both flanks";

            return "Holding " + line + ", " + press + ", " + passing + ", attacking " + focus + ".";
        }

        private void RefreshInstructions()
        {
            _instructionList.Clear();

            TeamTactics tactics = Tactics;
            int[] options = Tactic.InCategory((TacticCategory)_category);

            VisualElement card = Widgets.Card(TacticCategories.Names[_category]);

            for (int i = 0; i < options.Length; i++)
            {
                int option = options[i];
                int value = tactics.Get(option);
                int steps = Tactic.StepsOf(option);

                card.Add(Widgets.Stepper(
                    Tactic.NameOf(option),
                    Tactic.LabelOf(option, value),
                    value > 0,
                    value < steps - 1,
                    () => ChangeOption(option, value - 1),
                    () => ChangeOption(option, value + 1),
                    () => ShowOptionHelp(option)));
            }

            _instructionList.Add(card);
        }

        private void ChangeOption(int option, int value)
        {
            Tactics.Set(option, value);
            Refresh();
        }

        private void ShowOptionHelp(int option)
        {
            TacticOptionDef def = Tactic.Def(option);

            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(56f);
            panel.style.height = Length.Auto();

            panel.Add(Widgets.Title(def.Name));
            panel.Add(Widgets.Gap(6f));

            Label body = Widgets.Text(def.Description, Theme.FontBody, Theme.Muted);
            body.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(body);

            panel.Add(Widgets.Gap(10f));
            panel.Add(Widgets.SectionHeading("Settings"));

            for (int i = 0; i < def.Labels.Length; i++)
            {
                bool current = Tactics.Get(option) == i;
                panel.Add(Widgets.Text((current ? "▸ " : "   ") + def.Labels[i], Theme.FontSmall,
                    current ? Theme.Gold : Theme.Dim));
            }

            panel.Add(Widgets.Gap(12f));
            panel.Add(Widgets.PrimaryButton("Close", Owner.PopOverlay));

            Owner.PushOverlay(panel);
        }

        private void OpenFormationPicker()
        {
            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(64f);

            panel.Add(Widgets.Title("Formation"));
            panel.Add(Widgets.Gap(8f));

            ScrollView list = Widgets.Scroll();
            panel.Add(list);

            for (int i = 0; i < FormationCatalogue.Count; i++)
            {
                int index = i;
                Formation formation = FormationCatalogue.Get(i);
                bool current = Tactics.FormationIndex == i;

                VisualElement row = Widgets.ListRow(i, () =>
                {
                    Tactics.ChangeFormation(index, true);
                    Owner.PopOverlay();
                    Refresh();
                });

                Label name = Widgets.Text(formation.Name, Theme.FontBody,
                    current ? Theme.Gold : Theme.White, current ? FontStyle.Bold : FontStyle.Normal);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(
                    formation.Defenders + "-" + formation.Midfielders + "-" + formation.Attackers,
                    Theme.FontTiny, Theme.Muted));

                list.Add(row);
            }

            panel.Add(Widgets.Gap(8f));
            panel.Add(Widgets.SecondaryButton("Cancel", Owner.PopOverlay));
            Owner.PushOverlay(panel);
        }

        private void OpenPresetPicker()
        {
            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(56f);
            panel.style.height = Length.Auto();

            panel.Add(Widgets.Title("Tactical Approach"));
            panel.Add(Widgets.Text(
                "Applies a coherent set of instructions. Your selected eleven is kept.",
                Theme.FontSmall, Theme.Muted));
            panel.Add(Widgets.Gap(10f));

            for (int i = 0; i < TacticalIdentities.Count; i++)
            {
                int identity = i;
                Button button = Widgets.SecondaryButton(TacticalIdentities.Names[i], () =>
                {
                    int[] selection = (int[])Tactics.Selection.Clone();
                    int[] bench = (int[])Tactics.Bench.Clone();
                    int benchCount = Tactics.BenchCount;

                    Tactics.ApplyPreset(identity);

                    for (int s = 0; s < selection.Length; s++) Tactics.Selection[s] = selection[s];
                    Tactics.Bench = bench;
                    Tactics.BenchCount = benchCount;

                    Owner.PopOverlay();
                    Refresh();
                });
                button.style.marginBottom = Theme.S(4);
                panel.Add(button);
            }

            panel.Add(Widgets.Gap(8f));
            panel.Add(Widgets.SecondaryButton("Cancel", Owner.PopOverlay));
            Owner.PushOverlay(panel);
        }

        private void OpenSlotEditor(int slot)
        {
            WorldDatabase db = Context.World;
            TeamTactics tactics = Tactics;
            Position position = tactics.PositionAt(slot);

            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(72f);

            panel.Add(Widgets.Title(Positions.FullName(position)));
            panel.Add(Widgets.Gap(8f));

            VisualElement columns = Widgets.Row();
            columns.style.flexGrow = 1f;
            columns.style.alignItems = Align.Stretch;
            panel.Add(columns);

            // Player picker.
            VisualElement playerColumn = Widgets.Column();
            playerColumn.style.flexGrow = 1f;
            playerColumn.style.flexBasis = 0f;
            playerColumn.Add(Widgets.SectionHeading("Player"));

            ScrollView playerList = Widgets.Scroll();
            playerColumn.Add(playerList);

            List<int> squad = db.Clubs.Squad[Context.ClubId];
            List<int> ranked = new List<int>(squad);
            ranked.Sort((a, b) => db.Players.EffectiveAbility(b, position)
                .CompareTo(db.Players.EffectiveAbility(a, position)));

            for (int i = 0; i < ranked.Count; i++)
            {
                int player = ranked[i];
                bool selectedElsewhere = tactics.IsSelected(player) && tactics.Selection[slot] != player;

                VisualElement row = Widgets.ListRow(i, () =>
                {
                    int existing = tactics.SlotOfPlayer(player);
                    if (existing >= 0) tactics.Selection[existing] = tactics.Selection[slot];
                    tactics.Selection[slot] = player;
                    Owner.PopOverlay();
                    Refresh();
                });

                Label name = Widgets.Text(db.PlayerName(player), Theme.FontSmall,
                    selectedElsewhere ? Theme.Dim : Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                if (!db.Players.IsAvailable(player))
                {
                    row.Add(Widgets.Badge("OUT", Theme.Negative, Theme.White));
                    row.Add(Widgets.Gap(4f));
                }

                float suitability = Roles.Suitability(db.Players, player, tactics.SlotRole[slot], position);
                row.Add(Widgets.Meter(suitability, Theme.Gold, 44f, 5f));

                playerList.Add(row);
            }

            columns.Add(playerColumn);
            columns.Add(Widgets.Gap(Theme.Gutter));

            // Role picker.
            VisualElement roleColumn = Widgets.Column();
            roleColumn.style.flexGrow = 1f;
            roleColumn.style.flexBasis = 0f;
            roleColumn.Add(Widgets.SectionHeading("Role and Duty"));

            ScrollView roleList = Widgets.Scroll();
            roleColumn.Add(roleList);

            int[] available = Roles.AvailableFor(position);
            for (int i = 0; i < available.Length; i++)
            {
                int role = available[i];
                RoleDef def = Roles.Get(role);
                bool current = tactics.SlotRole[slot] == role;

                VisualElement roleRow = Widgets.Column();
                roleRow.style.marginBottom = Theme.S(6);

                Label name = Widgets.LinkLabel(def.Name, Theme.FontSmall, () =>
                {
                    tactics.SlotRole[slot] = (byte)role;
                    if (!Roles.AllowsDuty(role, (Duty)tactics.SlotDuty[slot]))
                    {
                        tactics.SlotDuty[slot] = (byte)Roles.DefaultDutyFor(position);
                    }
                    Owner.PopOverlay();
                    Refresh();
                }, current ? Theme.Gold : Theme.White);
                roleRow.Add(name);

                Label describe = Widgets.Text(def.Description, Theme.FontTiny, Theme.Muted);
                describe.style.whiteSpace = WhiteSpace.Normal;
                roleRow.Add(describe);

                if (current)
                {
                    VisualElement duties = Widgets.Row();
                    for (int d = 0; d < 3; d++)
                    {
                        Duty duty = (Duty)d;
                        if (!Roles.AllowsDuty(role, duty)) continue;

                        bool activeDuty = tactics.SlotDuty[slot] == d;
                        Button dutyButton = new Button(() =>
                        {
                            tactics.SlotDuty[slot] = (byte)duty;
                            Owner.PopOverlay();
                            Refresh();
                        });
                        dutyButton.text = duty.ToString();
                        dutyButton.style.height = Theme.S(Theme.MinTouchTarget * 0.75f);
                        dutyButton.style.fontSize = Theme.F(Theme.FontTiny);
                        dutyButton.style.backgroundColor = activeDuty ? Theme.Gold : Theme.CharcoalLighter;
                        dutyButton.style.color = activeDuty ? Theme.Black : Theme.White;
                        Widgets.SetBorderWidth(dutyButton, 0f);
                        Widgets.SetBorderRadius(dutyButton, 3f);
                        duties.Add(dutyButton);
                    }
                    roleRow.Add(duties);
                }

                roleList.Add(roleRow);
            }

            columns.Add(roleColumn);

            panel.Add(Widgets.Gap(8f));
            panel.Add(Widgets.SecondaryButton("Close", Owner.PopOverlay));
            Owner.PushOverlay(panel);
        }

        /// <summary>Fills the eleven with the best available player for each slot's position.</summary>
        private void AutoPick()
        {
            WorldDatabase db = Context.World;
            TeamTactics tactics = Tactics;
            List<int> squad = db.Clubs.Squad[Context.ClubId];

            HashSet<int> used = new HashSet<int>();
            FormationSlot[] slots = tactics.Slots();

            for (int i = 0; i < Formation.SlotCount && i < slots.Length; i++)
            {
                Position position = slots[i].Position;

                int best = -1;
                float bestScore = -1f;

                for (int s = 0; s < squad.Count; s++)
                {
                    int player = squad[s];
                    if (used.Contains(player)) continue;
                    if (!db.Players.IsAvailable(player)) continue;

                    float score = db.Players.EffectiveAbility(player, position);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = player;
                    }
                }

                tactics.Selection[i] = best;
                if (best >= 0) used.Add(best);
            }

            // Bench: next best available, keepers first so there is always a spare one.
            tactics.BenchCount = 0;
            for (int s = 0; s < squad.Count && tactics.BenchCount < tactics.Bench.Length; s++)
            {
                int player = squad[s];
                if (used.Contains(player) || !db.Players.IsAvailable(player)) continue;
                tactics.Bench[tactics.BenchCount++] = player;
                used.Add(player);
            }

            Refresh();
        }
    }
}
