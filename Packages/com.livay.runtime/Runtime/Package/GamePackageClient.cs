// Layer 1 — fetching a published package.
//
// Everything interesting is in GamePackage; this is the transport. It holds no
// state, decides nothing about the game, and hands back either a loaded
// GameDefinition or the reason it refused one.
//
// It does NOT authenticate. The endpoint requires a signed-in user, and whichever
// shell embeds this SDK already has that token — a rules-engine package minting
// its own credentials would be a second identity to keep in sync with the app's.

using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace Livay.Runtime.Package
{
    public class GamePackageClient : MonoBehaviour
    {
        [Tooltip("Backend app-api root, e.g. https://<host>. No trailing path.")]
        public string BaseUrl;

        [Tooltip("Firebase ID token of the signed-in user. Set by the embedding app.")]
        public string AuthToken;

        [Tooltip("Seconds before a fetch is abandoned.")]
        public int TimeoutSeconds = 20;

        /// Fetch a package and load its definition.
        ///
        /// `version` 0 takes the latest. `onLoaded` receives a definition that has already
        /// been through the Loader; `onError` receives one line saying what went wrong —
        /// a transport failure and a definition this build refuses are different problems
        /// and the caller is told which.
        public IEnumerator Fetch(string gameId, int version,
                                 Action<GamePackage, GameDefinition> onLoaded,
                                 Action<string> onError)
        {
            if (string.IsNullOrEmpty(BaseUrl))
            {
                onError("BaseUrl is not set");
                yield break;
            }

            using (var request = UnityWebRequest.Get(GamePackage.Endpoint(BaseUrl, gameId, version)))
            {
                request.timeout = TimeoutSeconds;
                if (!string.IsNullOrEmpty(AuthToken))
                {
                    request.SetRequestHeader("Authorization", "Bearer " + AuthToken);
                }
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    onError("fetch failed (" + request.responseCode + "): " + request.error);
                    yield break;
                }

                GamePackage package;
                GameDefinition definition;
                try
                {
                    package = GamePackage.Parse(request.downloadHandler.text);
                    definition = package.Load();
                }
                catch (EngineError e)
                {
                    // The package reached the device and is still refused. Saying so plainly
                    // is the point of the Loader: the alternative is a game that starts and
                    // then behaves wrongly in a way nobody can trace back here.
                    onError(e.Message);
                    yield break;
                }

                onLoaded(package, definition);
            }
        }
    }
}
