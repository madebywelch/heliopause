using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A warm line along the nosing of each of Swift's two treads, on the switch of the porch
    // light. It burns only while they are down, so whoever comes home at night sees where to step.
    sealed class TreadLamps : IDisposable
    {
        // Millimetres in the ship's frame, from STEPS in swift/ship.py and the nosing that
        // tread() in swift/hullwork.py draws. Its flat front is 27 high.
        static readonly (string body,float face,float middle,float width)[] treads=
            { ("Step upper",2141,-352.5f,1300), ("Step lower",2511,-682.5f,1040) };
        // The lens lies between two lips, so that no boot rubs on it.
        const float Lip=4, Open=12, Proud=8, Sunk=3, Root=4, Margin=34, Cap=8;
        static readonly Color warm=new Color(1,.60f,.24f)*4;

        readonly GameObject[] nodes=new GameObject[treads.Length];
        readonly Mesh[] meshes=new Mesh[treads.Length];
        readonly Material lens, housing;
        bool lit;

        internal TreadLamps(ChannelRig rig)
        {
            lens=FreightCase.Lens("Tread lamp",0xb9a587,.6f,1);
            lens.SetColor(Lifeline.Glow,Color.black);
            var dark=HullFinish.Rgb(0x2f3336);
            housing=HullFinish.Create("Tread lamp housing",HullFinish.Kind.Paint,HullFinish.Place.Gear,dark,dark,.1f,.46f,0);
            var cast=new FreightCasting();
            for(int i=0;i<treads.Length;i++)
            {
                var (body,face,middle,width)=treads[i];
                float span=width-2*Margin, deep=Proud+Root, x=face+(Proud-Root)*.5f;
                cast.Body(0,new(x-Sunk*.5f,middle,0),deep-Sunk,Open+2,span-2*Cap+2,1,.5f);
                for(int side=-1;side<=1;side+=2)
                {
                    cast.Body(1,new(x,middle+side*(Open+Lip)*.5f,0),deep,Lip,span,1,.5f);
                    cast.Body(1,new(x,middle,side*(span-Cap)*.5f),deep,Open+2,Cap,1,.5f);
                }
                meshes[i]=cast.Finish(body+" lamp",new[]{ lens,housing },out var paints);
                meshes[i].UploadMeshData(true);
                var node=nodes[i]=new GameObject(body+" lamp");
                node.transform.SetParent(rig.At(body),false);
                node.AddComponent<MeshFilter>().sharedMesh=meshes[i];
                var shape=node.AddComponent<MeshRenderer>();
                shape.sharedMaterials=paints;
                shape.shadowCastingMode=ShadowCastingMode.Off;
                var near=node.AddComponent<LODGroup>();
                near.SetLODs(new[]{ new LOD(.008f,new Renderer[]{ shape }) });
                near.RecalculateBounds();
            }
        }

        internal void Show(bool on)
        {
            if(lit==on) return;
            lit=on;
            lens.SetColor(Lifeline.Glow,on ? warm : Color.black);
        }

        public void Dispose()
        {
            foreach(var node in nodes) if(node) Object.Destroy(node);
            foreach(var mesh in meshes) Object.Destroy(mesh);
            Object.Destroy(lens);
            Object.Destroy(housing);
        }
    }
}
