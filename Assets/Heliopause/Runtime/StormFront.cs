using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The simulation owns each moving column. These reusable, earth-fixed
    // volumes remain visible when the weather clock is paused.
    internal sealed class StormFront : IDisposable
    {
        const int Limit=3;
        const float Range=6100;
        readonly int column=Shader.PropertyToID("_Column");
        readonly int drift=Shader.PropertyToID("_ColumnFlow");
        readonly int rate=Shader.PropertyToID("_ColumnRate");
        readonly int[] indices=new int[Limit];
        readonly float[] distances=new float[Limit];
        readonly MeshRenderer[] clouds=new MeshRenderer[Limit], grit=new MeshRenderer[Limit];
        MaterialPropertyBlock properties;
        Material vapour, debris;
        Mesh box, pieces;
        int visible;
        bool initialized;

        static MeshRenderer Renderer(string name,Mesh mesh,Material material,Transform parent)
        {
            var go=new GameObject(name) { hideFlags=HideFlags.HideAndDontSave };
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return renderer;
        }

        void Initialize()
        {
            initialized=true;
            var mist=Resources.Load<Shader>("StormFront");
            var chips=Resources.Load<Shader>("StormDebris");
            if(!mist || !chips)
            {
                Debug.LogError("Storm volume or debris shader missing from Resources");
                return;
            }
            properties=new MaterialPropertyBlock();
            vapour=new Material(mist) { hideFlags=HideFlags.HideAndDontSave };
            debris=new Material(chips) { hideFlags=HideFlags.HideAndDontSave };
            box=CoreUtils.CreateCubeMesh(new Vector3(-6,-.15f,-6),new Vector3(6,1.45f,6));
            pieces=Fragments();
        }

        // One immutable batch. The vertex shader tumbles irregular chips in
        // the inflow, driven by the same signed phase as the visible vortex.
        static Mesh Fragments()
        {
            const int count=640;
            var vertices=new Vector3[count*4];
            var seeds=new Vector2[vertices.Length];
            var triangles=new int[count*12];
            var rng=new System.Random(72163);
            float Unit() => (float)rng.NextDouble();
            int[] tetra={0,1,2, 2,1,3, 3,1,0, 3,0,2};
            for(int i=0;i<count;i++)
            {
                int start=i*4;
                var seed=new Vector2(Unit(),Unit());
                float size=.045f+.34f*Mathf.Pow(Unit(),4);
                vertices[start]=size*new Vector3(-1,-.39f,-.4f);
                vertices[start+1]=size*new Vector3(.85f,-.25f,-.6f);
                vertices[start+2]=size*new Vector3(.22f,.18f,.75f);
                vertices[start+3]=size*new Vector3(-.14f,.64f,.13f);
                for(int v=0;v<4;v++) seeds[start+v]=seed;
                for(int t=0;t<12;t++) triangles[i*12+t]=start+tetra[t];
            }
            var mesh=new Mesh { name="Vortex fragments", vertices=vertices, uv=seeds, triangles=triangles };
            mesh.bounds=new Bounds(new Vector3(0,.17f,0),new Vector3(8,.52f,8));
            mesh.UploadMeshData(true);
            return mesh;
        }

        public void Render(Expedition game,Squall air)
        {
            if(OceanWorld.World!=OchreStorms.World || game.Route.Active || game.InOrbit ||
                game.Local.Position.y>5100)
            {
                Hide();
                return;
            }
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            const double circumference=2*Math.PI*OceanWorld.Radius;
            var eye=game.Rotation*game.eyes.transform.position;
            float height=game.Local.Position.y;
            int count=0;
            for(int i=0;i<OchreStorms.TornadoCount;i++)
            {
                var v=OchreStorms.Tornado(i,air.Seconds);
                if(v.Strength<.001f) continue;
                float x=(float)(v.East-east)-eye.x;
                if(Mathf.Abs(x)>=Range) continue;
                float z=(float)Math.IEEERemainder(v.North-north,circumference)-eye.z;
                float d=x*x+z*z;
                if(d>=Range*Range) continue;
                int slot=count;
                while(slot>0 && distances[slot-1]>d)
                {
                    if(slot<Limit)
                    {
                        distances[slot]=distances[slot-1];
                        indices[slot]=indices[slot-1];
                    }
                    slot--;
                }
                if(slot==Limit) continue;
                distances[slot]=d;
                indices[slot]=i;
                count=Mathf.Min(Limit,count+1);
            }
            if(count>0 && !initialized) Initialize();
            if(!vapour) return;
            var inverse=Quaternion.Inverse(game.Rotation);
            for(int i=0;i<count;i++)
            {
                var v=OchreStorms.Tornado(indices[i],air.Seconds);
                var airMass=air.Forecast(v.East/OceanWorld.Radius,v.North/OceanWorld.Radius);
                float elevation=OceanWorld.Height(v.East,v.North);
                float sea=OceanWorld.Waterline(v.East,v.North)-OpenOcean.Draft;
                float ground=Mathf.Max(sea,elevation);
                var root=new Vector3((float)(v.East-east),ground-height,
                    (float)Math.IEEERemainder(v.North-north,circumference));
                float radius=v.Radius;
                float span=Mathf.Max(620,airMass.CloudBase-ground);
                float distance=Mathf.Sqrt(distances[i]);
                float fade=(1-Fade(4200,Range,distance))*(1-Fade(span,span+1500,height+eye.y-ground));
                if(!clouds[i])
                {
                    clouds[i]=Renderer("Mesocyclone",box,vapour,game.weather.transform);
                    grit[i]=Renderer("Entrained fragments",pieces,debris,clouds[i].transform);
                }
                var anchor=clouds[i].transform;
                anchor.SetPositionAndRotation(inverse*root,inverse);
                anchor.localScale=new Vector3(radius,span,radius);
                var wind=Vector2.ClampMagnitude(new Vector2(airMass.Wind.x,airMass.Wind.z)*.052f,1.22f);
                properties.SetVector(column,new Vector4(radius,span,v.Strength*fade,
                    Fade(-3,3,sea-elevation)));
                properties.SetVector(drift,new Vector4(wind.x,wind.y,v.Phase,v.Spin));
                clouds[i].SetPropertyBlock(properties);
                clouds[i].enabled=fade>.001f;
                grit[i].enabled=fade>.001f && distance<1100 && height+eye.y-ground<820;
                if(grit[i].enabled)
                {
                    properties.SetFloat(rate,v.Spin*v.Speed/radius);
                    grit[i].SetPropertyBlock(properties);
                }
            }
            Trim(count);
            visible=count;
        }

        static float Fade(float a,float b,float x) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));

        void Trim(int count)
        {
            for(int i=count;i<visible;i++)
                if(clouds[i]) clouds[i].enabled=grit[i].enabled=false;
        }

        public void Hide()
        {
            Trim(0);
            visible=0;
        }

        public void Dispose()
        {
            foreach(var renderer in clouds) if(renderer) CoreUtils.Destroy(renderer.gameObject);
            CoreUtils.Destroy(vapour);
            CoreUtils.Destroy(debris);
            CoreUtils.Destroy(box);
            CoreUtils.Destroy(pieces);
        }
    }
}
