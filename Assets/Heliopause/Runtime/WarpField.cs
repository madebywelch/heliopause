using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The pilot and the chase camera share a single field in ship space.
    // Its axis follows the actual transfer, including the turn at capture.
    public sealed class WarpField : MonoBehaviour
    {
        public Expedition game;
        public Shader shader;
        public float Intensity { get; private set; }
        public Vector3 Axis { get; private set; }
        Mesh tracks;
        Material material;
        float age, motion, sense;

        void LateUpdate()
        {
            var route=game.Route;
            if(!route.Active || game.Lost)
            {
                Intensity=age=motion=sense=0;
                Axis=Vector3.zero;
                return;
            }
            float dt=Time.deltaTime;
            age+=dt;
            sense=Mathf.MoveTowards(sense,route.Returning?-1:1,3*dt);
            float speed=Mathf.InverseLerp(0,1350,route.SpeedKm);
            float phase=Mathf.Min(age,route.SecondsLeft);
            float fade=Mathf.SmoothStep(0,1,phase/.85f);
            Intensity=fade*Mathf.Abs(sense)*(.62f+.38f*speed);
            var lane=Quaternion.Inverse(game.Rotation)*route.Course;
            Axis=lane*Mathf.Sign(sense);
            if(Intensity<=0) return;
            if(!tracks)
            {
                tracks=Build();
                material=new Material(shader);
            }
            // Contract the trails during insertion. The ship rotates under
            // the lane before capture, exposing its full transverse speed.
            float coast=Mathf.SmoothStep(0,1,route.SecondsLeft/4);
            float stretch=Mathf.Lerp(.025f,1,coast*coast);
            motion+=dt*sense*(.29f+.53f*speed)*Mathf.Sqrt(stretch);
            material.SetFloat("_Stretch",stretch);
            // A short compression front passes the hull at both boundaries.
            float pulse=Mathf.Exp(-8*(phase-.78f)*(phase-.78f));
            material.SetVector("_Passage",new Vector4(motion,Intensity,pulse,sense));
            var model=Matrix4x4.Rotate(Quaternion.FromToRotation(Vector3.forward,lane));
            Graphics.RenderMesh(new RenderParams(material){ shadowCastingMode=ShadowCastingMode.Off },
                tracks,0,model);
        }

        // Instanced in a single static mesh. The inner radius clears both
        // the hull and the 16 m orbit of the external camera.
        static Mesh Build()
        {
            const int count=4608;
            var rng=new System.Random(31583);
            float Rand() => (float)rng.NextDouble();
            var vertices=new Vector3[4*count];
            var corners=new Vector2[4*count];
            var paramsList=new Vector2[4*count];
            var indices=new int[6*count];
            for(int i=0;i<count;i++)
            {
                float angle=2*Mathf.PI*Rand();
                var ray=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),Rand());
                var seed=new Vector2(Rand(),i<320?1+Rand():Rand());
                int v=4*i;
                for(int j=0;j<4;j++)
                {
                    vertices[v+j]=ray;
                    paramsList[v+j]=seed;
                    corners[v+j]=new Vector2((j&1)==0?-1:1,j<2?-1:1);
                }
                int k=i*6;
                indices[k]=v;
                indices[k+1]=indices[k+4]=v+1;
                indices[k+2]=indices[k+3]=v+2;
                indices[k+5]=v+3;
            }
            return new Mesh
            {
                name="Passage light", vertices=vertices, uv=corners, uv2=paramsList,
                triangles=indices, bounds=new Bounds(Vector3.zero,Vector3.one*1600)
            };
        }

        void OnDestroy()
        {
            if(material) Destroy(material);
            if(tracks) Destroy(tracks);
        }
    }
}
