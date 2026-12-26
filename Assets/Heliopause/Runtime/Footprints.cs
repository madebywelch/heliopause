using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A bounded set of impressions in the local coordinates of their receiving
    // triangles. The shore can move under a stationary ship-frame camera.
    public sealed class Footprints : MonoBehaviour
    {
        const int Capacity = 48, Columns = 4, Rows = 12;
        const int Points = Columns * Rows, Indices = (Columns-1)*(Rows-1)*6;
        struct Print
        {
            public MeshCollider ground;
            public Mesh bed;
            public float life, pressure, seed;
        }

        readonly Print[] trail = new Print[Capacity];
        readonly Vector3[] sample = new Vector3[Points];
        readonly Vector3[] local = new Vector3[Capacity*Points], world = new Vector3[Capacity*Points];
        readonly Vector4[] uv = new Vector4[Capacity*Points];
        readonly int[] triangles = new int[Capacity*Indices];
        readonly SeaState sea = new();
        Expedition game;
        FloraField field;
        Mesh mesh;
        Material rubber;
        RenderParams draw;
        int next, planet;
        uint seed;

        public int Count { get; private set; }
        public int Total => Left + Right;
        public int Left { get; private set; }
        public int Right { get; private set; }

        static Vector2 Sole(int index) => new((index%Columns-1.5f)*.064f,
            (index/Columns)*.030f-.092f);

        void Awake()
        {
            game = GetComponent<Expedition>();
            field = game.weather.GetComponent<FloraField>();
            var shader = Resources.Load<Shader>("BootTread");
            if (!shader || !shader.isSupported)
            {
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    Debug.LogError("BootTread is missing or unsupported. Shore impressions are disabled.",this);
                return;
            }
            rubber = new Material(shader);
            mesh = new Mesh { name = "Shore impressions" };
            mesh.MarkDynamic();
            draw = new RenderParams(rubber) { shadowCastingMode = ShadowCastingMode.Off,
                lightProbeUsage = LightProbeUsage.Off, receiveShadows = false };
            int k = 0;
            for (int p = 0; p < Capacity; p++)
            for (int row = 0; row < Rows-1; row++)
            for (int col = 0; col < Columns-1; col++)
            {
                int a = p*Points + row*Columns + col;
                triangles[k++] = a;
                triangles[k++] = a+Columns;
                triangles[k++] = a+1;
                triangles[k++] = a+1;
                triangles[k++] = a+Columns;
                triangles[k++] = a+Columns+1;
            }
        }

        public static void Stamp(Expedition game, Vector3 sole, Vector3 forward, bool left)
        {
            if(game.Outside && !game.InOrbit) Stamp(game,sole,forward,left,game.transform.up,false);
        }

        internal static void Stamp(Expedition game,Vector3 sole,Vector3 forward,bool left,Vector3 up,bool remote)
        {
            float reach=remote?.32f:.17f;
            if (!Physics.Raycast(sole + up*reach,
                -up, out var hit, 2*reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                || Vector3.Dot(hit.normal,up) < .72f || hit.collider is not MeshCollider ground ||
                ground.name is not ("Tide pools" or "Ocean island" or "Lava benches" or "Fractured basalt")) return;
            if (!game.TryGetComponent<Footprints>(out var tracks))
                tracks = game.gameObject.AddComponent<Footprints>();
            tracks.Contact(ground,hit,forward,left,remote);
        }

        void Tide()
        {
            int current = OceanWorld.World;
            uint key = OceanWorld.Seed(current);
            if (planet != current || seed != key)
            {
                System.Array.Clear(trail,0,trail.Length);
                next = Count = 0;
                planet = current;
                seed = key;
            }
            sea.Sample(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,
                game.weather.Airflow,game.weather.Airflow.SeaTime);
        }

        float Clearance(Vector3 position)
        {
            var p = game.Rotation * position;
            return p.y + game.Local.Position.y + OpenOcean.Draft - sea.Surface(p);
        }

        void Contact(MeshCollider ground, RaycastHit hit, Vector3 forward, bool left,bool remote)
        {
            Tide();
            float dry = Clearance(hit.point);
            if (dry <= .006f) return;
            if (field) field.Step(hit.point,forward);
            if(!remote) game.Crew?.Get<CrewTracks>()?.Strike(hit.point,forward,left);
            if (!rubber) return;
            var normal = hit.normal;
            var toe = Vector3.ProjectOnPlane(forward,normal).normalized;
            if (toe == Vector3.zero) return;
            var outside = Vector3.Cross(normal,toe) * (left ? -1 : 1);
            var basis = ground.transform.worldToLocalMatrix;
            // The ankle is 12 mm forward of the boot model origin. Fit the
            // tread across sloping triangles, never bridge a ledge or a rail.
            for (int i = 0; i < Points; i++)
            {
                var xy = Sole(i);
                var p = hit.point + outside*xy.x + toe*(xy.y-.012f);
                if (!Physics.Raycast(p + normal*.14f,-normal,out var bed,.18f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    bed.collider != ground || bed.distance < .10f || Vector3.Dot(bed.normal,normal) < .90f ||
                    dry < .4f && Clearance(bed.point) <= 0) return;
                sample[i] = basis.MultiplyPoint3x4(bed.point + bed.normal*.0009f);
            }
            if (left) Left++; else Right++;
            if (!trail[next].ground) Count++;
            trail[next] = new Print { ground=ground, bed=ground.sharedMesh, life=1,
                pressure=ground.name is "Lava benches" or "Fractured basalt" ? .60f : 1,
                seed=Mathf.Repeat(Total*.618034f,1) };
            System.Array.Copy(sample,0,local,next*Points,Points);
            next = (next+1)%Capacity;
        }

        void LateUpdate()
        {
            if (Count == 0 || !game) return;
            Tide();
            float dt = game.Paused ? 0 : Time.deltaTime;
            float rain = game.weather.LocalAir.Rain;
            int live = 0;
            for (int p = 0; p < Capacity; p++)
            {
                ref var mark = ref trail[p];
                if (!mark.ground || !mark.ground.gameObject.activeInHierarchy ||
                    mark.ground.sharedMesh != mark.bed) { mark = default; continue; }
                var basis = mark.ground.transform.localToWorldMatrix;
                int middle = p*Points + Points/2;
                var centre = basis.MultiplyPoint3x4((local[middle+1]+local[middle+2])*.5f);
                float clearance = Clearance(centre);
                mark.life -= dt * (.023f + .098f*rain + .14f*Mathf.InverseLerp(.24f,0,clearance));
                if (mark.life <= 0 || clearance <= 0 || (centre-game.eyes.transform.position).sqrMagnitude > 75*75)
                {
                    mark = default;
                    continue;
                }
                float opacity = mark.pressure * Mathf.SmoothStep(0,1,mark.life);
                for (int i = 0; i < Points; i++)
                {
                    int index = live*Points+i;
                    world[index] = basis.MultiplyPoint3x4(local[p*Points+i]);
                    var xy = Sole(i);
                    uv[index] = new Vector4(xy.x,xy.y,opacity,mark.seed);
                }
                live++;
            }
            Count = live;
            if (live == 0) return;
            mesh.Clear();
            mesh.SetVertices(world,0,live*Points);
            mesh.SetUVs(0,uv,0,live*Points);
            mesh.SetTriangles(triangles,0,live*Indices,0);
            draw.worldBounds = mesh.bounds;
            Graphics.RenderMesh(draw,mesh,0,Matrix4x4.identity);
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (rubber) Destroy(rubber);
        }
    }
}
