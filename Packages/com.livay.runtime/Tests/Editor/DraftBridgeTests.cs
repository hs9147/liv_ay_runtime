using System;
using System.Collections;
using System.IO;
using System.Linq;
using Livay.Runtime.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Livay.Runtime.Tests
{
    public class DraftBridgeTests
    {
        [UnityTest]
        public IEnumerator DraftLaunchReplaceRejectAndQuit()
        {
            yield return new EnterPlayMode();
            // The editor may have a scene with a host camera open. Isolate the
            // draft-owned camera path; exiting Play Mode restores that scene.
            foreach (var camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                camera.gameObject.SetActive(false);
            var bridgeType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("GameBridge")).First(t => t != null);
            var go = new GameObject("BridgeTest");
            var bridge = go.AddComponent(bridgeType);
            var fixtures = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            Assert.That(fixtures, Is.Not.Null);
            var json = File.ReadAllText(Path.Combine(fixtures, "tic-tac-toe", "definition.json"));
            var launch = bridgeType.GetMethod("LaunchDraft");
            Assert.That(launch, Is.Not.Null);
            Camera previousCamera = null;
            for (var i = 0; i < 2; i++)
            {
                LogAssert.Expect(LogType.Log, "[GameBridge] SendToFlutter: {\"type\":\"ready\",\"message\":\"tic-tac-toe\"}");
                launch.Invoke(bridge, new object[] { json });
                var controllers = go.GetComponentsInChildren<GameController>();
                Assert.That(controllers.Length, Is.EqualTo(1));
                var cameras = go.GetComponentsInChildren<Camera>();
                Assert.That(cameras.Length, Is.EqualTo(1));
                if (previousCamera != null)
                {
                    Assert.That(previousCamera.gameObject.activeInHierarchy, Is.False);
                    Assert.That(cameras[0], Is.Not.SameAs(previousCamera));
                }
                previousCamera = cameras[0];
                Assert.That(controllers[0].LegalMoves().Count, Is.EqualTo(9));
                controllers[0].Apply(TableReadout.ToCommand(controllers[0].LegalMoves()[0]));
                Assert.That(controllers[0].LegalMoves().Count, Is.EqualTo(8));
            }
            foreach (var id in new[] { "splendor-mini", "ludo-mini" })
            {
                LogAssert.Expect(LogType.Log, "[GameBridge] SendToFlutter: {\"type\":\"ready\",\"message\":\"" + id + "\"}");
                launch.Invoke(bridge, new object[] { File.ReadAllText(Path.Combine(fixtures, id, "definition.json")) });
                var controllers = go.GetComponentsInChildren<GameController>();
                Assert.That(controllers.Length, Is.EqualTo(1));
                Assert.That(go.GetComponentsInChildren<Camera>().Length, Is.EqualTo(1));
                Assert.That(go.GetComponentsInChildren<TableReadoutView>().Length, Is.EqualTo(1));
                var ctrl = controllers[0];
                Assert.That(ctrl.Viewer, Is.Empty);
                ctrl.Apply(TableReadout.ToCommand(ctrl.LegalMoves()[0]));
                if (id == "ludo-mini")
                {
                    var move = ctrl.LegalMoves()[0];
                    Assert.That(move.Rule, Is.EqualTo("trackMove"));
                    ctrl.Apply(TableReadout.ToCommand(move));
                    Assert.That(ctrl.State.Pieces[move.Piece], Is.EqualTo(move.To));
                }
            }
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("\\[GameBridge\\] SendToFlutter: .*error.*draft failed"));
            launch.Invoke(bridge, new object[] { "{}" });
            Assert.That(go.GetComponentsInChildren<GameController>(), Is.Empty);
            Assert.That(go.GetComponentsInChildren<Camera>(), Is.Empty);
            LogAssert.Expect(LogType.Log, "[GameBridge] SendToFlutter: {\"type\":\"quit\",\"message\":\"\"}");
            bridgeType.GetMethod("QuitGame").Invoke(bridge, new object[] { "" });
            UnityEngine.Object.Destroy(go);
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
