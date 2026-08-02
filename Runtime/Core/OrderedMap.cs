// Insertion-ordered string map.
//
// The reference engine is written in TypeScript, where a plain object preserves
// key insertion order and the engine relies on it: `nodeToPiece` is built by
// walking `state.pieces`, so with stacked pieces the LAST one written to a node
// wins. A .NET Dictionary makes no such promise, so the port would silently
// disagree with the reference on stacking games. This map keeps insertion order
// explicitly, which also makes serialization reproducible.

using System;
using System.Collections;
using System.Collections.Generic;

namespace Livay.Runtime
{
    public class OrderedMap<TValue> : IDictionary<string, TValue>
    {
        private readonly List<string> _keys = new List<string>();
        private readonly Dictionary<string, TValue> _values = new Dictionary<string, TValue>(StringComparer.Ordinal);

        public OrderedMap() { }

        public OrderedMap(OrderedMap<TValue> source)
        {
            if (source == null) return;
            foreach (var key in source._keys)
            {
                _keys.Add(key);
                _values[key] = source._values[key];
            }
        }

        /// Shallow copy — the TypeScript `{ ...map }` spread, which shares nested values.
        public OrderedMap<TValue> Clone()
        {
            return new OrderedMap<TValue>(this);
        }

        public TValue this[string key]
        {
            get { return _values[key]; }
            set
            {
                if (!_values.ContainsKey(key)) _keys.Add(key);
                _values[key] = value;
            }
        }

        /// The `map[key] ?? fallback` reading the engine does constantly.
        public TValue GetOr(string key, TValue fallback)
        {
            TValue found;
            return key != null && _values.TryGetValue(key, out found) ? found : fallback;
        }

        public ICollection<string> Keys { get { return _keys.ToArray(); } }

        public ICollection<TValue> Values
        {
            get
            {
                var list = new List<TValue>(_keys.Count);
                foreach (var key in _keys) list.Add(_values[key]);
                return list;
            }
        }

        public int Count { get { return _keys.Count; } }
        public bool IsReadOnly { get { return false; } }

        public void Add(string key, TValue value)
        {
            if (_values.ContainsKey(key)) throw new ArgumentException("duplicate key: " + key);
            _keys.Add(key);
            _values[key] = value;
        }

        public void Add(KeyValuePair<string, TValue> item) { Add(item.Key, item.Value); }

        public void Clear()
        {
            _keys.Clear();
            _values.Clear();
        }

        public bool Contains(KeyValuePair<string, TValue> item)
        {
            TValue found;
            return _values.TryGetValue(item.Key, out found) && EqualityComparer<TValue>.Default.Equals(found, item.Value);
        }

        public bool ContainsKey(string key) { return key != null && _values.ContainsKey(key); }

        public void CopyTo(KeyValuePair<string, TValue>[] array, int arrayIndex)
        {
            foreach (var pair in this) array[arrayIndex++] = pair;
        }

        public bool Remove(string key)
        {
            if (!_values.Remove(key)) return false;
            _keys.Remove(key);
            return true;
        }

        public bool Remove(KeyValuePair<string, TValue> item) { return Remove(item.Key); }

        public bool TryGetValue(string key, out TValue value)
        {
            if (key == null)
            {
                value = default(TValue);
                return false;
            }
            return _values.TryGetValue(key, out value);
        }

        public IEnumerator<KeyValuePair<string, TValue>> GetEnumerator()
        {
            foreach (var key in _keys) yield return new KeyValuePair<string, TValue>(key, _values[key]);
        }

        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }

    public static class OrderedMapExtensions
    {
        /// `state.map?.[key] ?? fallback` where the map itself may be absent.
        public static TValue GetOrDefault<TValue>(this OrderedMap<TValue> map, string key, TValue fallback)
        {
            return map == null ? fallback : map.GetOr(key, fallback);
        }
    }
}
