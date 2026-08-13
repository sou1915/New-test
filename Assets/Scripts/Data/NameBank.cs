using System;
using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>
    /// Every string in the world — player names, club names, stadium names — lives here once and
    /// is referenced by int elsewhere.
    ///
    /// A 32,000-player world draws from a few thousand distinct forenames and surnames, so storing
    /// a string field per player would keep tens of thousands of duplicate string objects alive.
    /// This keeps one instance each and turns name comparison into an int compare.
    /// </summary>
    public sealed class NameBank
    {
        private string[] _strings;
        private int _count;
        private readonly Dictionary<string, int> _lookup;

        public NameBank(int capacity)
        {
            _strings = new string[capacity < 64 ? 64 : capacity];
            _lookup = new Dictionary<string, int>(capacity < 64 ? 64 : capacity, StringComparer.Ordinal);
            _count = 0;
            Intern(string.Empty);
        }

        public int Count { get { return _count; } }

        public int Intern(string value)
        {
            if (value == null) value = string.Empty;
            int existing;
            if (_lookup.TryGetValue(value, out existing)) return existing;

            if (_count == _strings.Length) Array.Resize(ref _strings, _strings.Length * 2);
            int index = _count++;
            _strings[index] = value;
            _lookup[value] = index;
            return index;
        }

        public string Get(int index)
        {
            if (index < 0 || index >= _count) return string.Empty;
            return _strings[index];
        }

        public void Write(SaveWriter w)
        {
            w.Int(_count);
            for (int i = 0; i < _count; i++) w.String(_strings[i]);
        }

        public static NameBank Read(SaveReader r)
        {
            int count = r.Int();
            NameBank bank = new NameBank(count + 16);
            // Index 0 is already the empty string from the constructor; re-interning is idempotent
            // and preserves the original ordering because the source was written in index order.
            for (int i = 0; i < count; i++) bank.Intern(r.String());
            return bank;
        }
    }
}
