using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Three lenses at Swift's door sill. They are lit while the
    // door is open and the treads have no room to come down, so the edge that somebody
    // has to climb shows from outside. The switch beside the door only tells of the door.
    sealed class SillLamp : IDisposable
    {
        // Millimetres. The ribs of "Sill" in swift/ship.py stand 36 apart, 15.5 over the
        // deck. The lenses end 2 lower, so that boots rest on the rubber.
        const float First=1633.8f, Pitch=36, Width=18, Top=13.5f, Height=10, Long=836;
        static readonly Color amber=new Color(1,.36f,.03f)*2;

        readonly GameObject node;
        readonly Mesh mesh;
        readonly Material lens;
        bool lit;

        internal SillLamp(Transform frame)
        {
            lens=FreightCase.Lens("Sill lamp",0x2b1c0c,.75f,1);
            lens.SetColor(Lifeline.Glow,Color.black);
            var cast=new FreightCasting();
            for(int i=0;i<2;i++) cast.Body(0,new(First+i*Pitch,Top-Height*.5f,0),Width,Height,Long,2,1);
            // From ground level the 60 mm rim hides the top of the sill. Face the
            // outer lens along the rim's outward normal, below the sliding leaf.
            cast.Body(0,new(1754,-8,0),16,34,Long,2,1,Quaternion.AngleAxis(-28,Vector3.forward));
            mesh=cast.Finish("Sill lamp",new[]{ lens },out var paints);
            mesh.UploadMeshData(true);
            node=new GameObject("Sill lamp");
            node.transform.SetParent(frame,false);
            node.AddComponent<MeshFilter>().sharedMesh=mesh;
            var face=node.AddComponent<MeshRenderer>();
            face.sharedMaterials=paints;
            face.shadowCastingMode=ShadowCastingMode.Off;
            var near=node.AddComponent<LODGroup>();
            near.SetLODs(new[]{ new LOD(.008f,new Renderer[]{ face }) });
            near.RecalculateBounds();
        }

        internal void Show(bool on)
        {
            if(lit==on) return;
            lit=on;
            lens.SetColor(Lifeline.Glow,on ? amber : Color.black);
        }

        public void Dispose()
        {
            if(node) Object.Destroy(node);
            Object.Destroy(mesh);
            Object.Destroy(lens);
        }
    }
}
