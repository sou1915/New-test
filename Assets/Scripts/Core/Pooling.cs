using System;
using System.Collections.Generic;

namespace Dugout.Core
{
    /// <summary>
    /// A plain object pool for simulation-side scratch objects. The match engine runs at a fixed
    /// tick and must not allocate: every candidate list, pass option and event record comes from
    /// here and goes straight back.
    /// </summary>
    public sealed class Pool<T> where T : class
    {
        private readonly Stack<T> _free;
        private readonly Func<T> _factory;
        private readonly Action<T> _reset;
        private int _created;

        public Pool(Func<T> factory, Action<T> reset, int prewarm)
        {
            if (factory == null) throw new ArgumentNullException("factory");
            _factory = factory;
            _reset = reset;
            _free = new Stack<T>(prewarm > 0 ? prewarm : 8);
            for (int i = 0; i < prewarm; i++)
            {
                _free.Push(_factory());
                _created++;
            }
        }

        /// <summary>Total instances this pool has ever built — a useful leak signal in the profiler.</summary>
        public int Created { get { return _created; } }

        public int Available { get { return _free.Count; } }

        public T Rent()
        {
            if (_free.Count > 0) return _free.Pop();
            _created++;
            return _factory();
        }

        public void Return(T item)
        {
            if (item == null) return;
            if (_reset != null) _reset(item);
            _free.Push(item);
        }
    }

    /// <summary>
    /// A growable array with direct access to the backing store. List&lt;T&gt; hides its array, which
    /// forces a copy every time the match engine wants to sort or scan candidates; this doesn't.
    /// Named FastList rather than Buffer so it can never be confused with System.Buffer, which
    /// this namespace also uses for block copies.
    /// </summary>
    public sealed class FastList<T>
    {
        public T[] Items;
        public int Count;

        public FastList(int capacity)
        {
            Items = new T[capacity < 4 ? 4 : capacity];
            Count = 0;
        }

        public T this[int index]
        {
            get { return Items[index]; }
            set { Items[index] = value; }
        }

        public void Add(T item)
        {
            if (Count == Items.Length) Array.Resize(ref Items, Items.Length * 2);
            Items[Count++] = item;
        }

        public void Clear()
        {
            Count = 0;
        }

        /// <summary>Clears and also drops references, for buffers holding managed objects between matches.</summary>
        public void ClearAndRelease()
        {
            Array.Clear(Items, 0, Count);
            Count = 0;
        }

        public void RemoveAtSwapBack(int index)
        {
            Count--;
            Items[index] = Items[Count];
            Items[Count] = default(T);
        }

        public void EnsureCapacity(int capacity)
        {
            if (Items.Length >= capacity) return;
            int next = Items.Length;
            while (next < capacity) next *= 2;
            Array.Resize(ref Items, next);
        }

        public void Sort(IComparer<T> comparer)
        {
            Array.Sort(Items, 0, Count, comparer);
        }
    }
}
