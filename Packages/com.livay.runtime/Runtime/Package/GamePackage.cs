// Layer 1 — what the backend hands over, and the gate it goes through.
//
// The spec's layer 1 is "receive a Game Package" (unity-runtime-impl-final §2).
// Until now the only way into the runtime was a definition file sitting next to
// the process, which is fine for the conformance harness and useless for a
// player: the games live on the server.
//
// A package is a PUBLISHED version, never a draft. The draft keeps changing under
// the author's hands; a package does not. That is what lets a saved game or a
// replay name what it was played under and still reproduce — the property B4 and
// the whole Golden Replay scheme rest on.
//
// Deliberately free of UnityEngine so the parse and the gate can be tested outside
// the editor. GamePackageClient does the fetching, and that is the only part that
// needs Unity.

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Livay.Runtime.Package
{
    public class GamePackage
    {
        [JsonProperty("game_id")]
        public string GameId;

        [JsonProperty("version")]
        public int Version;

        [JsonProperty("name")]
        public string Name;

        /// The contract release the SERVER validated this package against. It is not a
        /// gate here — Load() re-validates against the schema this build vendored, which
        /// is the only schema this runtime can honestly claim to implement. Carried so a
        /// mismatch is visible in a bug report rather than inferred from behaviour.
        [JsonProperty("contract_version")]
        public string ContractVersion;

        [JsonProperty("definition")]
        public JToken Definition;

        /// Where a package lives. `version` 0 means "whatever is latest"; anything else
        /// pins the version, which is what a saved game or a replay must do — following
        /// "latest" would replay yesterday's commands against today's rules.
        public static string Endpoint(string baseUrl, string gameId, int version)
        {
            var root = (baseUrl ?? "").TrimEnd('/') + "/api/v1/boardgames/" + gameId;
            return version > 0 ? root + "/versions/" + version : root;
        }

        /// Parse the server's response. Does NOT validate the definition — Load does.
        public static GamePackage Parse(string json)
        {
            var package = LivayJson.Parse<GamePackage>(json);
            if (package == null || package.Definition == null)
            {
                throw new EngineError("INVALID_PACKAGE", "package carries no definition");
            }
            if (package.Version <= 0)
            {
                // A draft would arrive with no version. Refusing here is cheaper than
                // discovering mid-session that the rules changed under the game.
                throw new EngineError("INVALID_PACKAGE", "package has no published version");
            }
            return package;
        }

        /// The definition, through the Loader's gate.
        ///
        /// The server checked the schema at publish time; it does not check references,
        /// and it validated against ITS vendored schema, not this build's. So the gate
        /// runs again here. This is the U6 first line of defence, and it is the reason
        /// a package that reached the device is still allowed to be refused.
        public GameDefinition Load()
        {
            return DefinitionLoader.Assert(Definition.ToString(Formatting.None));
        }
    }
}
