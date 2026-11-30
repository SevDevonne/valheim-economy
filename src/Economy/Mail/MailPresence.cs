namespace ValeriusEconomy
{
    internal sealed class MailPresence
    {
        internal int Ready { get; private set; } = -1;
        internal int Count { get; private set; } = -1;
        internal bool Waiting
        {
            get; private set;
        }
        internal bool ArrivalPending
        {
            get; private set;
        }
        internal bool ShouldShow => Ready > 0 && !Waiting;

        /// <summary>
        /// Tracks deliveries independently of older uncollected parcels and the local raven visual.
        /// </summary>
        internal bool Observe(int ready, int count)
        {
            bool arrived = Ready >= 0 && (ready > Ready || count - ready < Count - Ready);
            if (ready == 0)
            {
                ArrivalPending = false;
            }
            else if (arrived)
            {
                Waiting = false;
                ArrivalPending = true;
            }
            bool changed = ready != Ready || count != Count;
            Ready = ready;
            Count = count;
            return changed;
        }

        internal void Dispatch()
        {
            Waiting = true;
            ArrivalPending = false;
        }

        internal void MarkShown() => ArrivalPending = false;

        internal void Reset()
        {
            Ready = Count = -1;
            Waiting = false;
            ArrivalPending = false;
        }
    }
}
