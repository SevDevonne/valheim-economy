using System;
using System.Collections.Generic;

namespace ValeriusEconomy
{
    // Keeps save order while providing direct lookup. Duplicate legacy records remain readable.
    internal sealed class RecordIndex<TKey, TRecord> where TRecord : class
    {
        private readonly List<TRecord> _records = new List<TRecord>();
        private readonly Dictionary<TKey, List<TRecord>> _entries;
        private readonly Func<TRecord, TKey> _key;

        internal RecordIndex(Func<TRecord, TKey> key, IEqualityComparer<TKey> comparer = null)
        {
            _key = key;
            _entries = new Dictionary<TKey, List<TRecord>>(comparer);
        }

        internal IEnumerable<TRecord> Records
        {
            get
            {
                foreach (TRecord record in _records)
                    yield return record;
            }
        }

        internal IReadOnlyList<TRecord> Matches(TKey key) =>
            !ReferenceEquals(key, null) && _entries.TryGetValue(key, out List<TRecord> records)
                ? (IReadOnlyList<TRecord>)records : Array.Empty<TRecord>();

        internal TRecord Find(TKey key)
        {
            var records = Matches(key);
            return records.Count == 0 ? null : records[0];
        }

        internal void Add(TRecord record)
        {
            _records.Add(record);
            Index(record);
        }

        private void Index(TRecord record)
        {
            if (record == null)
                return;
            TKey key = _key(record);
            if (ReferenceEquals(key, null))
                return;
            if (!_entries.TryGetValue(key, out List<TRecord> records))
            {
                records = new List<TRecord>();
                _entries.Add(key, records);
            }
            records.Add(record);
        }

        internal int RemoveAll(Predicate<TRecord> match)
        {
            if (match == null)
                throw new ArgumentNullException(nameof(match));
            return _records.RemoveAll(record =>
            {
                if (!match(record))
                    return false;
                RemoveIndex(record);
                return true;
            });
        }

        private void RemoveIndex(TRecord record)
        {
            if (record == null)
                return;
            TKey key = _key(record);
            if (ReferenceEquals(key, null) || !_entries.TryGetValue(key, out var records))
                return;
            records.Remove(record);
            if (records.Count == 0)
                _entries.Remove(key);
        }

        internal void Clear()
        {
            _records.Clear();
            _entries.Clear();
        }

        internal RecordIndex<TKey, TRecord> Copy(Func<TRecord, TRecord> copy) =>
            Import(_records, _key, copy, _entries.Comparer);

        internal TRecord[] Export(Func<TRecord, TRecord> copy)
        {
            var result = new TRecord[_records.Count];
            for (int i = 0; i < result.Length; i++)
                result[i] = _records[i] == null ? null : copy(_records[i]);
            return result;
        }

        internal static RecordIndex<TKey, TRecord> Import(IEnumerable<TRecord> records,
            Func<TRecord, TKey> key, Func<TRecord, TRecord> copy, IEqualityComparer<TKey> comparer = null)
        {
            var index = new RecordIndex<TKey, TRecord>(key, comparer);
            if (records != null)
                foreach (TRecord record in records)
                    index.Add(record == null ? null : copy(record));
            return index;
        }
    }
}
