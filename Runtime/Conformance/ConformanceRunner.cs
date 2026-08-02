// Golden Replay conformance harness (contract docs/conformance-suite-v1.0.md).
//
// This is the completion criterion for the whole engine (U3/B3): not "a testbed
// game runs", but every fixture in the contract reproducing the snapshots the
// TypeScript reference recorded. The fixtures are read from the contract
// repository — they are never copied here, because a vendored copy is exactly how
// two implementations start drifting.

using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Livay.Runtime
{
    public class FixtureOutcome
    {
        [JsonProperty("status")] public string Status;
        [JsonProperty("winner")] public string Winner;
    }

    public class FixtureEntry
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("definition")] public string Definition;
        /// Absent for definition-only fixtures, which only assert that a definition loads.
        [JsonProperty("replay")] public string Replay;
        [JsonProperty("commands")] public int? Commands;
        [JsonProperty("snapshots")] public int? Snapshots;
        [JsonProperty("outcome")] public FixtureOutcome Outcome;
    }

    public class Manifest
    {
        [JsonProperty("protocolVersion")] public string ProtocolVersion;
        [JsonProperty("fixtures")] public List<FixtureEntry> Fixtures;
    }

    public class ReplayFile
    {
        [JsonProperty("commands")] public List<Command> Commands;
        [JsonProperty("snapshots")] public List<JToken> Snapshots;
    }

    public class Drift
    {
        public string Id;
        public string Detail;
        public override string ToString() { return Id + ": " + Detail; }
    }

    public class ConformanceResult
    {
        public string ProtocolVersion;
        public int Fixtures;
        public int Replays;
        public int Commands;
        public List<Drift> Drift = new List<Drift>();
        public bool Passed { get { return Drift.Count == 0; } }
    }

    public static class ConformanceRunner
    {
        /// Bumped when the harness protocol changes, not when fixtures are added.
        public const string ProtocolVersion = "1.0.0";

        /// Where the contract's fixtures live. `LIVAY_FIXTURES` wins; otherwise walk up
        /// from `start` looking for a sibling checkout. Returns null when there is none,
        /// which callers report as "not checked out" rather than as a failure — the suite
        /// cannot be faked from inside this repository.
        public static string FindFixtures(string start)
        {
            var configured = Environment.GetEnvironmentVariable("LIVAY_FIXTURES");
            if (!string.IsNullOrEmpty(configured))
            {
                return Directory.Exists(configured) ? configured : null;
            }
            var dir = new DirectoryInfo(string.IsNullOrEmpty(start) ? Directory.GetCurrentDirectory() : start);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "liv_ay_contract", "fixtures");
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            return null;
        }

        public static Manifest LoadManifest(string fixturesDir)
        {
            var path = Path.Combine(fixturesDir, "manifest.json");
            return LivayJson.Parse<Manifest>(File.ReadAllText(path));
        }

        public static ConformanceResult Run(string fixturesDir)
        {
            var manifest = LoadManifest(fixturesDir);
            var result = new ConformanceResult
            {
                ProtocolVersion = manifest.ProtocolVersion,
                Fixtures = manifest.Fixtures.Count
            };
            if (manifest.ProtocolVersion != ProtocolVersion)
            {
                result.Drift.Add(new Drift
                {
                    Id = "(manifest)",
                    Detail = "protocol " + manifest.ProtocolVersion + " recorded, this harness implements " + ProtocolVersion
                });
                return result;
            }

            foreach (var entry in manifest.Fixtures)
            {
                GameDefinition def;
                try
                {
                    def = LivayJson.Parse<GameDefinition>(File.ReadAllText(Path.Combine(fixturesDir, entry.Definition)));
                }
                catch (Exception e)
                {
                    result.Drift.Add(new Drift { Id = entry.Id, Detail = "definition failed to load: " + e.Message });
                    continue;
                }
                if (def == null || def.SchemaVersion == null)
                {
                    result.Drift.Add(new Drift { Id = entry.Id, Detail = "definition has no schemaVersion" });
                    continue;
                }
                if (entry.Replay == null) continue;

                ReplayFile file;
                try
                {
                    file = LivayJson.Parse<ReplayFile>(File.ReadAllText(Path.Combine(fixturesDir, entry.Replay)));
                }
                catch (Exception e)
                {
                    result.Drift.Add(new Drift { Id = entry.Id, Detail = "replay failed to load: " + e.Message });
                    continue;
                }

                result.Replays++;
                result.Commands += file.Commands.Count;

                List<GameState> derived;
                try
                {
                    derived = Engine.Replay(def, file.Commands);
                }
                catch (Exception e)
                {
                    result.Drift.Add(new Drift { Id = entry.Id, Detail = "engine threw: " + e.GetType().Name + " " + e.Message });
                    continue;
                }

                if (derived.Count != file.Snapshots.Count)
                {
                    result.Drift.Add(new Drift
                    {
                        Id = entry.Id,
                        Detail = file.Snapshots.Count + " snapshots recorded, " + derived.Count + " derived"
                    });
                    continue;
                }
                var mismatch = -1;
                for (var i = 0; i < derived.Count; i++)
                {
                    if (!StructurallyEqual(LivayJson.ToJObject(derived[i]), file.Snapshots[i]))
                    {
                        mismatch = i;
                        break;
                    }
                }
                if (mismatch >= 0)
                {
                    result.Drift.Add(new Drift
                    {
                        Id = entry.Id,
                        Detail = "snapshot " + mismatch + " differs from the recorded state\n"
                                 + "        derived:  " + LivayJson.ToJObject(derived[mismatch]).ToString(Formatting.None) + "\n"
                                 + "        recorded: " + file.Snapshots[mismatch].ToString(Formatting.None)
                    });
                    continue;
                }
                // The manifest's one-line summary is part of the contract too.
                if (entry.Outcome != null)
                {
                    var last = derived[derived.Count - 1];
                    if (last.Status != entry.Outcome.Status || last.Winner != entry.Outcome.Winner)
                    {
                        result.Drift.Add(new Drift
                        {
                            Id = entry.Id,
                            Detail = "outcome " + last.Status + "/" + (last.Winner ?? "null")
                                     + " does not match the recorded " + entry.Outcome.Status + "/" + (entry.Outcome.Winner ?? "null")
                        });
                    }
                }
            }
            return result;
        }

        /// Structural equality, ignoring object key order — the comparison rule the
        /// protocol mandates, because a second implementation in another language cannot
        /// be expected to reproduce JavaScript's key insertion order. ARRAY order is
        /// content and is compared strictly: a hand's order is a rule. A key holding null
        /// is NOT the same as an absent key.
        public static bool StructurallyEqual(JToken a, JToken b)
        {
            if (a == null || b == null) return a == null && b == null;

            if (a.Type == JTokenType.Object || b.Type == JTokenType.Object)
            {
                if (a.Type != JTokenType.Object || b.Type != JTokenType.Object) return false;
                var ao = (JObject)a;
                var bo = (JObject)b;
                if (ao.Count != bo.Count) return false;
                foreach (var prop in ao.Properties())
                {
                    var other = bo.Property(prop.Name);
                    if (other == null) return false;
                    if (!StructurallyEqual(prop.Value, other.Value)) return false;
                }
                return true;
            }
            if (a.Type == JTokenType.Array || b.Type == JTokenType.Array)
            {
                if (a.Type != JTokenType.Array || b.Type != JTokenType.Array) return false;
                var aa = (JArray)a;
                var ba = (JArray)b;
                if (aa.Count != ba.Count) return false;
                for (var i = 0; i < aa.Count; i++) if (!StructurallyEqual(aa[i], ba[i])) return false;
                return true;
            }
            var aNull = a.Type == JTokenType.Null;
            var bNull = b.Type == JTokenType.Null;
            if (aNull || bNull) return aNull && bNull;
            if (a.Type == JTokenType.Integer && b.Type == JTokenType.Integer)
            {
                return a.Value<long>() == b.Value<long>();
            }
            return JToken.DeepEquals(a, b);
        }
    }
}
