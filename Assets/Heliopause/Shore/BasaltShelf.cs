using UnityEngine;

namespace Heliopause
{
    // Build one local mesh per collision layer before the feet and instruments
    // probe it. The edit-time preview uses the same generator as the player.
    [ExecuteAlways, DefaultExecutionOrder(-500)]
    public sealed class BasaltShelf : MonoBehaviour
    {
        void OnEnable()
        {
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
