// Studio supplies a validated draft directly; the rules and presentation are
// the same runtime components used by NetworkBoot. No package is published.
using UnityEngine;
using Livay.Runtime;
using Livay.Runtime.Presentation;

public class DraftBoot : MonoBehaviour
{
    // Called inside GameBridge's try/catch so every boot failure reaches the host.
    // Drafts deliberately use synchronous primitive pieces, not Addressables.
    public void Initialize(GameDefinition definition)
    {
        var initial = Engine.CreateInitialState(definition);
        var boardGo = Child("BoardRenderer");
        boardGo.AddComponent<BoardRenderer>().Render(definition, initial);
        // Boardless definitions still need a camera for the readout.
        if (Camera.main == null)
        {
            var cameraGo = Child("Draft Camera");
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.11f, 0.13f);
        }
        var spawner = Child("PieceSpawner").AddComponent<PieceSpawner>();
        // Drafts have no published asset package; the runtime's primitive pieces
        // still show the actual positions and can be played through the same input.
        var spawn = spawner.SpawnInitial(definition, initial);
        // No KindMap/address means there must be no asynchronous work to await.
        // Fail explicitly if that invariant changes instead of skipping yields.
        if (spawn.MoveNext())
            throw new System.InvalidOperationException("Draft primitive spawning must be synchronous");

        var ctrl = Child("GameController").AddComponent<GameController>();
        ctrl.Spawner = spawner;
        ctrl.Viewer = ""; // author hotseat view, including hidden information
        ctrl.Init(definition);
        var readout = Child("TableReadout").AddComponent<TableReadoutView>();
        readout.Controller = ctrl;
        if (definition.Board != null)
        {
            var highlights = Child("HighlightManager").AddComponent<HighlightManager>();
            var input = Child("InputController").AddComponent<InputController>();
            input.Controller = ctrl;
            input.Highlights = highlights;
        }
    }

    GameObject Child(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform);
        return go;
    }
}
