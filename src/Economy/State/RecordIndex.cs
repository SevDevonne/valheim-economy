using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    // Contributions share a key across players.
    internal sealed class GroupedRecordIndex<TKey, TRecord> where TRecord : class
    {
        private readonly Dictionary<TKey, List<TRecord>> _entries;
        private readonly Func<TRecord, TKey> _key;
        internal IEnumerable<TRecord> Records => _entries.Values.SelectMany(records => records);

        internal GroupedRecordIndex(Func<TRecord, TKey> key)
        {
            _key = key;
            _entries = new Dictionary<TKey, List<TRecord>>();
        }

        internal IReadOnlyList<TRecord> Matches(TKey key) => _entries.TryGetValue(key, out var records)
            ? (IReadOnlyList<TRecord>)records : Array.Empty<TRecord>();

        internal void Add(TRecord record)
        {
            TKey key = _key(record);
            if (!_entries.TryGetValue(key, out var records))
            {
                _entries.Add(key, records = new List<TRecord>());
            }

            records.Add(record);
        }

        internal void Remove(TRecord record)
        {
            TKey key = _key(record);
            var records = _entries[key];
            records.Remove(record);
            if (records.Count == 0)
            {
                _entries.Remove(key);
            }
        }

        internal void RemoveAll(Predicate<TRecord> match)
        {
            foreach (var records in _entries.Values)
            {
                records.RemoveAll(match);
            }

            foreach (var key in _entries.Where(pair => pair.Value.Count == 0).Select(pair => pair.Key).ToArray())
            {
                _entries.Remove(key);
            }
        }

        internal void Clear() => _entries.Clear();
        internal GroupedRecordIndex<TKey, TRecord> Copy(Func<TRecord, TRecord> copy)
        {
            var index = new GroupedRecordIndex<TKey, TRecord>(_key);
            foreach (var pair in _entries)
            {
                index._entries.Add(pair.Key, pair.Value.Select(copy).ToList());
            }

            return index;
        }
        internal TRecord[] Export(Func<TRecord, TRecord> copy) => Records.Select(copy).ToArray();

        internal static GroupedRecordIndex<TKey, TRecord> Import(IEnumerable<TRecord> records,
            Func<TRecord, TKey> key, Func<TRecord, TRecord> copy)
        {
            var index = new GroupedRecordIndex<TKey, TRecord>(key);
            if (records != null)
            {

                foreach (var record in records)
                {

                    if (record != null)
                    {

                        index.Add(copy(record));
                    }
                }
            }

            return index;
        }
    }

    // Stock, completed trades, assignments and market entries have unique keys.
    internal sealed class RecordIndex<TKey, TRecord> where TRecord : class
    {
        private readonly Dictionary<TKey, TRecord> _entries;
        private readonly Func<TRecord, TKey> _key;
        internal IEnumerable<TRecord> Records => _entries.Values;

        internal RecordIndex(Func<TRecord, TKey> key, IEqualityComparer<TKey> comparer = null)
        {
            _key = key;
            _entries = new Dictionary<TKey, TRecord>(comparer);
        }

        internal TRecord Find(TKey key) => _entries.TryGetValue(key, out var record) ? record : null;
        internal void Add(TRecord record) => _entries.Add(_key(record), record);
        internal void Set(TRecord record) => _entries[_key(record)] = record;
        internal void Remove(TKey key) => _entries.Remove(key);
        internal void Clear() => _entries.Clear();

        internal int RemoveAll(Predicate<TRecord> match)
        {
            var keys = _entries.Where(pair => match(pair.Value)).Select(pair => pair.Key).ToArray();
            foreach (var key in keys)
            {
                _entries.Remove(key);
            }

            return keys.Length;
        }

        internal RecordIndex<TKey, TRecord> Copy(Func<TRecord, TRecord> copy)
        {
            var index = new RecordIndex<TKey, TRecord>(_key, _entries.Comparer);
            foreach (var pair in _entries)
            {
                index._entries.Add(pair.Key, copy(pair.Value));
            }

            return index;
        }

        internal TRecord[] Export(Func<TRecord, TRecord> copy) => Records.Select(copy).ToArray();

        internal static RecordIndex<TKey, TRecord> Import(IEnumerable<TRecord> records,
            Func<TRecord, TKey> key, Func<TRecord, TRecord> copy, IEqualityComparer<TKey> comparer = null)
        {
            var index = new RecordIndex<TKey, TRecord>(key, comparer);
            if (records != null)
            {

                foreach (var record in records)
                {

                    if (record != null)
                    {

                        index.Add(copy(record));
                    }
                }
            }

            return index;
        }
    }
}
