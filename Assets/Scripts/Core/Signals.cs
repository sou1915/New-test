using System;
using System.Collections.Generic;

namespace Dugout.Core
{
    /// <summary>
    /// Minimal typed event bus. Screens subscribe to what they care about instead of polling the
    /// world every frame, which is most of the reason the management UI can sit idle at ~0% CPU
    /// between the player's taps.
    /// </summary>
    public sealed class Signal
    {
        private readonly List<Action> _handlers = new List<Action>();
        private readonly List<Action> _dispatchCopy = new List<Action>();

        public void Add(Action handler)
        {
            if (handler != null) _handlers.Add(handler);
        }

        public void Remove(Action handler)
        {
            _handlers.Remove(handler);
        }

        public void Clear()
        {
            _handlers.Clear();
        }

        public int Count { get { return _handlers.Count; } }

        public void Raise()
        {
            if (_handlers.Count == 0) return;
            // Copy first: handlers routinely unsubscribe themselves while being invoked.
            _dispatchCopy.Clear();
            _dispatchCopy.AddRange(_handlers);
            for (int i = 0; i < _dispatchCopy.Count; i++)
            {
                _dispatchCopy[i]();
            }
        }
    }

    public sealed class Signal<T>
    {
        private readonly List<Action<T>> _handlers = new List<Action<T>>();
        private readonly List<Action<T>> _dispatchCopy = new List<Action<T>>();

        public void Add(Action<T> handler)
        {
            if (handler != null) _handlers.Add(handler);
        }

        public void Remove(Action<T> handler)
        {
            _handlers.Remove(handler);
        }

        public void Clear()
        {
            _handlers.Clear();
        }

        public int Count { get { return _handlers.Count; } }

        public void Raise(T value)
        {
            if (_handlers.Count == 0) return;
            _dispatchCopy.Clear();
            _dispatchCopy.AddRange(_handlers);
            for (int i = 0; i < _dispatchCopy.Count; i++)
            {
                _dispatchCopy[i](value);
            }
        }
    }
}
