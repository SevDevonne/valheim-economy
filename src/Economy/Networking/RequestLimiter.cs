using System;
using System.Collections.Generic;

namespace ValeriusEconomy
{
    internal sealed class RequestLimiter
    {
        internal const int MaximumRequests = 120;
        internal const long WindowTicks = TimeSpan.TicksPerSecond * 10;
        private const long ExpiryTicks = WindowTicks * 6;
        private readonly Dictionary<long, Window> _windows = new Dictionary<long, Window>();
        private long _nextCleanup;

        private sealed class Window
        {
            internal long Started;
            internal int Count;
        }

        /// <summary>
        /// Consumes a peer's request allowance within the current time window.
        /// </summary>
        internal bool Allow(long peer, long now)
        {
            if (now >= _nextCleanup)
            {
                var expired = new List<long>();
                foreach (var entry in _windows)
                    if (now - entry.Value.Started >= ExpiryTicks)
                        expired.Add(entry.Key);
                foreach (long key in expired)
                    _windows.Remove(key);
                _nextCleanup = now + ExpiryTicks;
            }
            if (!_windows.TryGetValue(peer, out Window window))
            {
                window = new Window { Started = now };
                _windows.Add(peer, window);
            }
            if (now < window.Started || now - window.Started >= WindowTicks)
            {
                window.Started = now;
                window.Count = 0;
            }
            if (window.Count >= MaximumRequests)
                return false;
            window.Count++;
            return true;
        }

        internal void Clear()
        {
            _windows.Clear();
            _nextCleanup = 0;
        }
    }
}
