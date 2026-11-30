using System;

namespace ValeriusEconomy
{
    // Owns the loaded state and its save lifecycle, independently of Unity and RPCs.
    internal sealed class WorldSession<T> where T : class
    {
        internal T State
        {
            get; private set;
        }
        internal long HostUid
        {
            get; private set;
        }
        internal int Revision { get; private set; } = 1;
        internal bool SavePending
        {
            get; private set;
        }
        private bool _saveWarned;

        internal void Open(long uid, T state)
        {
            Clear();
            HostUid = uid;
            State = state;
        }

        /// <summary>
        /// Replaces the local session with a received snapshot.
        /// </summary>
        internal void Accept(T snapshot)
        {
            Clear();
            State = snapshot;
        }

        /// <summary>
        /// Replaces the live state with a transaction checkpoint.
        /// </summary>
        internal void Restore(T checkpoint) => State = checkpoint;

        internal void Clear()
        {
            State = null;
            HostUid = 0;
            Revision = 1;
            SavePending = false;
            _saveWarned = false;
        }

        internal bool IsHost(long uid) => State != null && HostUid != 0 && HostUid == uid;

        internal void AdvanceRevision()
        {
            unchecked
            {
                Revision++;
            }
        }

        /// <summary>
        /// Writes host state and publishes a new revision only after a successful save.
        /// </summary>
        internal bool TrySave(Action<long, T> write, Action<Exception> report, bool publish = true)
        {
            if (!IsHost(HostUid))
                return false;
            try
            {
                write(HostUid, State);
            }
            catch (Exception error)
            {
                SavePending = true;
                if (!_saveWarned)
                    report(error);
                _saveWarned = true;
                return false;
            }
            // A previous failure may have left visible changes waiting to be saved.
            if (publish || SavePending)
                AdvanceRevision();
            SavePending = false;
            _saveWarned = false;
            return true;
        }
    }
}
