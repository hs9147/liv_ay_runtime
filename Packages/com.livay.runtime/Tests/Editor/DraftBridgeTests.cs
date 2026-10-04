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
            var bridgeType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("GameBridge")).First(t => t != null);
            var go = new GameObject("BridgeTest");
            var bridge = go.AddComponent(bridgeType);
            var fixtures = ConformanceRunner.FindFixtures(Directory.GetCurrentDirectory());
            Assert.That(fixtures, Is.Not.Null);
            var json = File.ReadAllText(Path.Combine(fixtures, "tic-tac-toe", "definition.json"));
            var launch = bridgeType.GetMethod("LaunchDraft");
            Assert.That(launch, Is.Not.Null);
            for (var i = 0; i < 2; i++)
            {
                LogAssert.Expect(LogType.Log, "[GameBridge] SendToFlutter: {\"type\":\"ready\",\"message\":\"tic-tac-toe\"}");
                launch.Invoke(bridge, new object[] { json });
                var controllers = go.GetComponentsInChildren<GameController>();
                Assert.That(controllers.Length, Is.EqualTo(1));
                Assert.That(controllers[0].LegalMoves().Count, Is.EqualTo(9));
                controllers[0].Apply(TableReadout.ToCommand(controllers[0].LegalMoves()[0]));
                Assert.That(controllers[0].LegalMoves().Count, Is.EqualTo(8));
            }
            LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("\\[GameBridge\\] SendToFlutter: .*error.*draft failed"));
            launch.Invoke(bridge, new object[] { "{}" });
            Assert.That(go.GetComponentsInChildren<GameController>(), Is.Empty);
            LogAssert.Expect(LogType.Log, "[GameBridge] SendToFlutter: {\"type\":\"quit\",\"message\":\"\"}");
            bridgeType.GetMethod("QuitGame").Invoke(bridge, new object[] { "" });
            UnityEngine.Object.Destroy(go);
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
