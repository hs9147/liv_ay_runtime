// A string map that enumerates the way a JavaScript object does.
//
// The reference engine is written in TypeScript and its key order is load-bearing:
// `nodeToPiece` is built by walking `state.pieces`, so with stacked pieces the LAST
// one written to a node wins, and that decides which piece a capture removes.
//
// Insertion order alone is NOT enough to match it. JavaScript enumerates an object's
// integer-like keys first, in ascending numeric order, and only then the remaining
// keys in creation order. Piece ids are free-form strings, so a definition using
// "10" and "2" enumerates as 2, 10 there and as 10, 2 under plain insertion order —
// and the two engines then capture different pieces. This map reproduces the
// JavaScript rule so that cannot happen.

using System;
using System.Collections;
using System.Collections.Generic;

namespace Livay.Runtime
{
    public class OrderedMap<TValue> : IDictionary<string, TValue>
    {
        /// Array-index keys, ascending — the ones JavaScript hoists to the front.
        private readonly List<string> _indexKeys = new List<string>();
        /// Everything else, in insertion order.
        private readonly List<string> _plainKeys = new List<string>();
        private readonly Dictionary<string, TValue> _values = new Dictionary<string, TValue>(StringComparer.Ordinal);

        public OrderedMap() { }

        public OrderedMap(OrderedMap<TValue> source)
        {
            if (source == null) return;
            _indexKeys.AddRange(source._indexKeys);
            _plainKeys.AddRange(source._plainKeys);
            foreach (var entry in source._values) _values[entry.Key] = entry.Value;
        }

        /// An ECMAScript "array index": the canonical decimal form of an integer in
        /// [0, 2^32-2]. "10" qualifies, "01" and "4294967295" do not — getting this
        /// wrong would trade one ordering bug for another.
        internal static bool IsArrayIndex(string key, out uint index)
        {
            index = 0;
            if (string.IsNullOrEmpty(key) || key.Length > 10) return false;
            if (key.Length > 1 && key[0] == '0') return false; // no leading zeros
            ulong value = 0;
            foreach (var c in key)
            {
                if (c < '0' || c > '9') return false;
                value = value * 10 + (ulong)(c - '0');
            }
            if (value >= 4294967295UL) return false; // 2^32-1 is not a valid index
            index = (uint)value;
            return true;
        }

        private void Register(string key)
        {
            uint index;
            if (!IsArrayIndex(key, out index))
            {
                _plainKeys.Add(key);
                return;
            }
            // Keep the index keys sorted numerically, which is the order JavaScript
            // hands them back regardless of when they were added.
            var at = _indexKeys.Count;
            while (at > 0)
            {
                uint other;
                IsArrayIndex(_indexKeys[at - 1], out other);
                if (other < index) break;
                at--;
            }
            _indexKeys.Insert(at, key);
        }

        private IEnumerable<string> OrderedKeys()
        {
            foreach (var key in _indexKeys) yield return key;
            foreach (var key in _plainKeys) yield return key;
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
                if (!_values.ContainsKey(key)) Register(key);
                _values[key] = value;
            }
        }

        /// The `map[key] ?? fallback` reading the engine does constantly.
        public TValue GetOr(string key, TValue fallback)
        {
            TValue found;
            return key != null && _values.TryGetValue(key, out found) ? found : fallback;
        }

        public ICollection<string> Keys { get { return new List<string>(OrderedKeys()); } }

        public ICollection<TValue> Values
        {
            get
            {
                var list = new List<TValue>(_values.Count);
                foreach (var key in OrderedKeys()) list.Add(_values[key]);
                return list;
            }
        }

        public int Count { get { return _values.Count; } }
        public bool IsReadOnly { get { return false; } }

        public void Add(string key, TValue value)
        {
            if (_values.ContainsKey(key)) throw new ArgumentException("duplicate key: " + key);
            Register(key);
            _values[key] = value;
        }

        public void Add(KeyValuePair<string, TValue> item) { Add(item.Key, item.Value); }

        public void Clear()
        {
            _indexKeys.Clear();
            _plainKeys.Clear();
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
            if (!_indexKeys.Remove(key)) _plainKeys.Remove(key);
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
            foreach (var key in OrderedKeys()) yield return new KeyValuePair<string, TValue>(key, _values[key]);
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
