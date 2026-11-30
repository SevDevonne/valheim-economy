using System;
using System.Collections.Generic;

namespace ValeriusEconomy
{
    internal sealed class SnapshotCache
    {
        private const int Capacity = 32;
        private readonly Dictionary<long, byte[]> _snapshots = new Dictionary<long, byte[]>();
        private int _revision;

        /// <summary>
        /// Caches serialized player snapshots until the economy revision changes.
        /// </summary>
        internal byte[] Get(int revision, long player, Func<long, byte[]> build)
        {
            if (_revision != revision)
            {
                Clear();
                _revision = revision;
            }
            if (_snapshots.TryGetValue(player, out byte[] snapshot))
                return snapshot;
            snapshot = build(player);
            if (_snapshots.Count >= Capacity)
                Clear();
            _snapshots.Add(player, snapshot);
            return snapshot;
        }

        // Revision numbers restart when a world opens, so the owner also clears on session changes.
        internal void Clear() => _snapshots.Clear();
    }

    internal static class RevisionOrder
    {
        // Revisions use a signed 32-bit counter on the wire; subtraction handles rollover.
        /// <summary>
        /// Compares revisions correctly across signed integer rollover.
        /// </summary>
        internal static bool IsNewer(int candidate, int current) => unchecked(candidate - current) > 0;
    }
}
