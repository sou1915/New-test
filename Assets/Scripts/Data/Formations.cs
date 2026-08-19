using System;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>
    /// One shirt in a formation: which position it is, and where it sits when the team is settled
    /// and the ball is in a neutral area.
    ///
    /// Coordinates are pitch-relative and always drawn for a team attacking towards Y = 100, so a
    /// formation is defined once and mirrored for the away side. X = 0 is the left touchline.
    /// </summary>
    public struct FormationSlot
    {
        public Position Position;
        public float X;
        public float Y;

        public FormationSlot(Position position, float x, float y)
        {
            Position = position;
            X = x;
            Y = y;
        }
    }

    public sealed class Formation
    {
        public readonly string Name;
        public readonly FormationSlot[] Slots;

        /// <summary>Defenders / midfielders / attackers, for quick shape reasoning by the AI.</summary>
        public readonly int Defenders;
        public readonly int Midfielders;
        public readonly int Attackers;

        public Formation(string name, FormationSlot[] slots)
        {
            Name = name;
            Slots = slots;

            for (int i = 1; i < slots.Length; i++)
            {
                int band = Positions.BandOf(slots[i].Position);
                if (band == 1) Defenders++;
                else if (band == 2) Midfielders++;
                else if (band == 3) Attackers++;
            }
        }

        public const int SlotCount = 11;

        /// <summary>Average Y of the outfield players — how high the shape naturally sits.</summary>
        public float AverageHeight()
        {
            float sum = 0f;
            for (int i = 1; i < Slots.Length; i++) sum += Slots[i].Y;
            return sum / (Slots.Length - 1);
        }

        /// <summary>Spread across the pitch — how naturally wide the shape is.</summary>
        public float AverageWidth()
        {
            float min = 100f;
            float max = 0f;
            for (int i = 1; i < Slots.Length; i++)
            {
                if (Slots[i].X < min) min = Slots[i].X;
                if (Slots[i].X > max) max = Slots[i].X;
            }
            return max - min;
        }
    }

    /// <summary>
    /// Every shape the game ships with. Adding one is a single line here — the match engine reads
    /// slots generically and never names a formation, so nothing else needs to change.
    /// </summary>
    public static class FormationCatalogue
    {
        // Format per slot: POS,X,Y separated by ';'
        private static readonly string[] Source =
        {
            "4-4-2|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;ML,12,50;MC,38,47;MC,62,47;MR,88,50;ST,40,78;ST,60,78",
            "4-3-3|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;MC,30,48;MC,50,44;MC,70,48;AML,15,72;ST,50,80;AMR,85,72",
            "4-2-3-1|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,38,40;DM,62,40;AML,16,63;AMC,50,62;AMR,84,63;ST,50,82",
            "4-3-1-2|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,50,38;MC,28,50;MC,72,50;AMC,50,64;ST,40,80;ST,60,80",
            "4-4-1-1|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;ML,12,48;MC,38,45;MC,62,45;MR,88,48;AMC,50,64;ST,50,80",
            "3-5-2|GK,50,5;DC,30,20;DC,50,17;DC,70,20;WBL,10,45;MC,35,46;MC,50,42;MC,65,46;WBR,90,45;ST,40,78;ST,60,78",
            "3-4-3|GK,50,5;DC,30,20;DC,50,17;DC,70,20;ML,14,48;MC,38,45;MC,62,45;MR,86,48;AML,18,74;ST,50,80;AMR,82,74",
            "3-4-2-1|GK,50,5;DC,30,20;DC,50,17;DC,70,20;ML,14,48;MC,38,45;MC,62,45;MR,86,48;AMC,36,66;AMC,64,66;ST,50,82",
            "5-3-2|GK,50,5;WBL,10,28;DC,30,18;DC,50,15;DC,70,18;WBR,90,28;MC,32,48;MC,50,44;MC,68,48;ST,40,76;ST,60,76",
            "5-4-1|GK,50,5;WBL,10,28;DC,30,18;DC,50,15;DC,70,18;WBR,90,28;ML,16,50;MC,38,46;MC,62,46;MR,84,50;ST,50,76",
            "4-1-4-1|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,50,38;ML,14,55;MC,38,52;MC,62,52;MR,86,55;ST,50,80",
            "4-2-2-2|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,38,40;DM,62,40;AML,22,62;AMR,78,62;ST,40,80;ST,60,80",
            "4-3-2-1|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;MC,30,46;MC,50,42;MC,70,46;AMC,36,66;AMC,64,66;ST,50,84",
            "4-1-2-3|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,50,38;MC,34,52;MC,66,52;AML,15,72;ST,50,80;AMR,85,72",
            "4-2-4|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;MC,38,45;MC,62,45;AML,14,72;ST,40,82;ST,60,82;AMR,86,72",
            "4-5-1|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;ML,12,50;MC,34,47;MC,50,43;MC,66,47;MR,88,50;ST,50,78",
            "3-6-1|GK,50,5;DC,30,20;DC,50,17;DC,70,20;WBL,10,45;MC,30,48;MC,44,43;MC,56,43;MC,70,48;WBR,90,45;ST,50,80",
            "5-2-1-2|GK,50,5;WBL,10,28;DC,30,18;DC,50,15;DC,70,18;WBR,90,28;MC,40,45;MC,60,45;AMC,50,62;ST,40,80;ST,60,80",
            "4-4-2 Diamond|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,50,37;MC,28,50;MC,72,50;AMC,50,63;ST,40,80;ST,60,80",
            "4-2-3-1 Wide|GK,50,5;DL,12,25;DC,36,19;DC,64,19;DR,88,25;DM,38,40;DM,62,40;AML,10,66;AMC,50,60;AMR,90,66;ST,50,82"
        };

        private static readonly Formation[] _formations = Parse();

        public static int Count { get { return _formations.Length; } }

        public static Formation Get(int index)
        {
            if (index < 0 || index >= _formations.Length) return _formations[0];
            return _formations[index];
        }

        public static string NameOf(int index)
        {
            return Get(index).Name;
        }

        public static int IndexOf(string name)
        {
            for (int i = 0; i < _formations.Length; i++)
            {
                if (string.Equals(_formations[i].Name, name, StringComparison.Ordinal)) return i;
            }
            return 0;
        }

        private static Formation[] Parse()
        {
            Formation[] result = new Formation[Source.Length];
            for (int i = 0; i < Source.Length; i++)
            {
                string[] halves = Source[i].Split('|');
                string[] slotText = halves[1].Split(';');

                FormationSlot[] slots = new FormationSlot[slotText.Length];
                for (int s = 0; s < slotText.Length; s++)
                {
                    string[] parts = slotText[s].Split(',');
                    Position position = ParsePosition(parts[0]);
                    float x = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
                    float y = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
                    slots[s] = new FormationSlot(position, x, y);
                }

                result[i] = new Formation(halves[0], slots);
            }
            return result;
        }

        private static Position ParsePosition(string text)
        {
            for (int i = 0; i < Positions.Count; i++)
            {
                if (string.Equals(Positions.Short[i], text, StringComparison.Ordinal)) return (Position)i;
            }
            return Position.MC;
        }

        /// <summary>
        /// A mutable copy of a shipped formation, which is what "custom formation" means: the
        /// player drags slots around and the result is stored on the tactic rather than here.
        /// </summary>
        public static FormationSlot[] CopySlots(int index)
        {
            Formation source = Get(index);
            FormationSlot[] copy = new FormationSlot[source.Slots.Length];
            Array.Copy(source.Slots, copy, source.Slots.Length);
            return copy;
        }

        /// <summary>Mirrors a slot for the away team, which attacks towards Y = 0.</summary>
        public static void Mirror(ref FormationSlot slot)
        {
            slot.X = 100f - slot.X;
            slot.Y = 100f - slot.Y;
        }
    }
}
