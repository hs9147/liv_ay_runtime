// Studio supplies a validated draft directly; the rules and presentation are
// the same runtime components used by NetworkBoot. No package is published.
using System.Collections;
using UnityEngine;
using Livay.Runtime;
using Livay.Runtime.Presentation;

public class DraftBoot : MonoBehaviour
{
    public GameDefinition Definition;
    public System.Action<string> OnFailure;

    IEnumerator Start()
    {
        GameState initial = null;
        string failure = null;
        try { initial = Engine.CreateInitialState(Definition); }
        catch (System.Exception e) { failure = e.Message; }
        if (failure != null) { OnFailure?.Invoke(failure); yield break; }

        var boardGo = Child("BoardRenderer");
        boardGo.AddComponent<BoardRenderer>().Render(Definition, initial);
        var spawner = Child("PieceSpawner").AddComponent<PieceSpawner>();
        // Drafts have no published asset package; the runtime's primitive pieces
        // still show the actual positions and can be played through the same input.
        yield return StartCoroutine(spawner.SpawnInitial(Definition, initial));

        var ctrl = Child("GameController").AddComponent<GameController>();
        ctrl.Spawner = spawner;
        ctrl.Viewer = ""; // author hotseat view, including hidden information
        ctrl.Init(Definition);
        var readout = Child("TableReadout").AddComponent<TableReadoutView>();
        readout.Controller = ctrl;
        if (Definition.Board != null)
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
