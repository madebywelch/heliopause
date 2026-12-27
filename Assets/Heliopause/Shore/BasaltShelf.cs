using UnityEngine;

namespace Heliopause
{
    // Build one local mesh per collision layer for the edit-time preview. A game
    // hides this shelf before its first frame and streams the real islands, so
    // it never needs the half second that the meshes take.
    [ExecuteAlways, DefaultExecutionOrder(-500)]
    public sealed class BasaltShelf : MonoBehaviour
    {
        void OnEnable()
        {
            if (Application.isPlaying) return;
            if (!transform.Find("Tide pools").GetComponent<MeshFilter>().sharedMesh)
                ShoreBuilder.Generate(transform, OceanWorld.Seed(0));
        }

        void OnDestroy()
        {
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh || (mesh.hideFlags & HideFlags.DontSave) == 0) continue;
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }
    }
}
