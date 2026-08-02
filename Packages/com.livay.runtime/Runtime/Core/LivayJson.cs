// One serializer for the whole runtime.
//
// Definition and state parsing must agree with the contract byte for byte in
// MEANING, so every entry point goes through these settings rather than whatever
// defaults a caller happens to have configured.

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Livay.Runtime
{
    public static class LivayJson
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            // A definition written against a newer schema minor must not crash an older
            // runtime on an unknown field; the Loader's reference check is what reports
            // real faults (B7).
            MissingMemberHandling = MissingMemberHandling.Ignore,
            // Absent optional ledgers stay absent — presence is carried by the state
            // class's own attributes, not by a global rule.
            NullValueHandling = NullValueHandling.Include,
            DateParseHandling = DateParseHandling.None,
            FloatParseHandling = FloatParseHandling.Double,
        };

        public static readonly JsonSerializer Serializer = JsonSerializer.Create(Settings);

        public static T Parse<T>(string json)
        {
            return JsonConvert.DeserializeObject<T>(json, Settings);
        }

        public static string Write(object value)
        {
            return JsonConvert.SerializeObject(value, Settings);
        }

        public static JObject ToJObject(object value)
        {
            return JObject.FromObject(value, Serializer);
        }

        /// The reference's `{ ...state, ...def.initialState }`: only the keys the campaign
        /// file actually carries override the computed setup, and they override wholesale.
        /// Done at the JSON level because that is the level the spread operates on.
        public static GameState Overlay(GameState state, JObject overlay)
        {
            var merged = ToJObject(state);
            foreach (var prop in overlay.Properties()) merged[prop.Name] = prop.Value.DeepClone();
            return merged.ToObject<GameState>(Serializer);
        }
    }
}
