using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The washroom of the van: a toilet whose lid stands open and a basin. No shower. The
    // water in the bowl is that of the Kestrel's.
    sealed class VanWashroom : IWashroom
    {
        const float FlushSeconds=2.4f;
        // Where the tap lets go of the water, and how far it falls to the drain.
        internal static readonly Vector3 Drain=new(1.515f,.866f,-1.47f);
        internal const float Fall=.215f;
        static readonly Vector3 bowl=new(.96f,0,-2.33f);

        readonly Mesh pool;
        readonly Material water;
        readonly MeshRenderer surface;
        float flush;

        internal VanWashroom(ShipRig rig,Shader shader)
        {
            water=new Material(shader);
            water.SetVector("_Pool",new(WetRoom.CutterBowl.x,WetRoom.CutterBowl.z,1.33f,WetRoom.CutterBowl.y));
            var vertices=new List<Vector3>();
            var uv=new List<Vector4>();
            var faces=new List<int>();
            WetRoom.Bowl(vertices,uv,faces,true);
            pool=new Mesh{ name="Toilet water" };
            pool.SetVertices(vertices);
            pool.SetUVs(0,uv);
            pool.SetTriangles(faces,0);
            pool.RecalculateBounds();
            var at=new GameObject("Toilet water").transform;
            at.SetParent(rig.Root,false);
            // The other bowl looks along +X, this one ahead, and it is a little narrower.
            var turn=Quaternion.Euler(0,-90,0);
            var size=new Vector3(.86f,1,.86f);
            at.SetLocalPositionAndRotation(bowl+Vector3.up*WetRoom.CutterBowl.y-turn*Vector3.Scale(size,WetRoom.CutterBowl),turn);
            at.localScale=size;
            at.gameObject.AddComponent<MeshFilter>().sharedMesh=pool;
            surface=at.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial=water;
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.receiveShadows=false;
        }

        public Vector3 ShowerHead => bowl;
        public int DeflectedJets => 0;
        public byte Preset => 0;
        public float FlushProgress => flush>0 ? 1-flush/FlushSeconds : 0;
        public float LoadKW => flush>0 ? .18f : 0;
        public void Test(Ray ray,bool live,ref string nearest,ref float range) {}
        // There is no shower to turn on.
        public bool Toggle(string circuit)
        {
            if(circuit=="Flush" && flush<=0) flush=FlushSeconds;
            return circuit is "Flush" or "Shower" or "Toilet lid" or "Shower temperature";
        }
        public bool? State(string circuit) => circuit switch
        {
            "Toilet lid"=>true, "Flush"=>flush>0, "Shower" or "Shower temperature"=>false, _=>null
        };
        public string Describe(string circuit,FlightSettings chosen) => circuit=="Flush" ? flush>0 ? "Flushing" : "Flush" : null;
        public void Stop() => flush=0;
        public void Follow(bool shower,bool lidOpen,byte temperature,bool flushing,float dt)
        {
            if(!flushing) flush=0;
            else if(flush<=0) flush=FlushSeconds;
            Tick(dt,flushing);
        }
        public void Tick(float dt,bool flushing=false)
        {
            // A visitor holds the last pose until the captain ends the flush.
            flush=Mathf.Max(flushing ? .001f : 0,flush-dt);
            water.SetVector("_Cycle",new(0,1,FlushProgress,flush>0 ? 1 : 0));
        }
        public void Dispose()
        {
            Object.Destroy(pool);
            Object.Destroy(water);
            if(surface) Object.Destroy(surface.gameObject);
        }
    }
}
