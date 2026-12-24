using UnityEngine;

namespace Heliopause
{
    // In ship coordinates each bell swivels on its own bearing. All four
    // shafts are collinear, so the moving meshes share a single rotation.
    public static class DriveLayout
    {
        public const float Inner = 1.86f;
        public const float Outer = 3f;
        public const float Height = 1.135f;
        public const float Exit = -8.285f;
        public const float AftRcs = 3.395f;
        public static readonly Vector3 Pivot = new(0, Height, -7.5f);
    }
}
