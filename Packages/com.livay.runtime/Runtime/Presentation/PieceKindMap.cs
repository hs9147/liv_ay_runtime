// S2 — Mapping table: logical piece kind ID → Addressables prefab reference.
//
// Lives entirely in the Presentation layer; the Definition never carries
// Unity asset paths (U2). Create one asset per game or share a single
// project-wide map — both are valid since lookup is by kind string.
//
// U6: FallbackPrefab is used when a kind ID has no entry or its AssetReference
// is invalid. This is the 2nd-line defence; the Loader is the 1st.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Livay.Runtime.Presentation
{
    [CreateAssetMenu(menuName = "Livay/Piece Kind Map", fileName = "PieceKindMap")]
    public class PieceKindMap : ScriptableObject
    {
        [System.Serializable]
        public struct Entry
        {
            public string KindId;
            public AssetReferenceGameObject PrefabRef;
        }

        public List<Entry> Entries;

        // Shown in editor when the kind has no entry or its ref is unset.
        public AssetReferenceGameObject FallbackPrefab;

        public AssetReferenceGameObject Get(string kindId)
        {
            if (Entries != null)
                foreach (var e in Entries)
                    if (e.KindId == kindId && e.PrefabRef != null && e.PrefabRef.RuntimeKeyIsValid())
                        return e.PrefabRef;
            return FallbackPrefab;
        }
    }
}
