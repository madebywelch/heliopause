using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A fixed stack of camera-facing slices follows the damp air out of each
    // vent. Wind, daylight and the same clock as the watch drive the plume.
    internal sealed class HearthSteam : IDisposable
    {
        const int Slices=36;
        readonly Material material=new(Resources.Load<Shader>("HearthSteam")) { hideFlags=HideFlags.HideAndDontSave };
        readonly MaterialPropertyBlock props=new();
        readonly Mesh plume=new() {name="Condensation", hideFlags=HideFlags.HideAndDontSave};

        internal HearthSteam()
        {
            var vertices=new Vector3[4*Slices];
            var indices=new int[6*Slices];
            for(int i=0;i<Slices;i++)
            {
                int a=4*i,k=6*i;
                vertices[a]=new(-1,-1,i);
                vertices[a+1]=new(-1,1,i);
                vertices[a+2]=new(1,1,i);
                vertices[a+3]=new(1,-1,i);
                indices[k]=a; indices[k+1]=a+1; indices[k+2]=a+2;
                indices[k+3]=a; indices[k+4]=a+2; indices[k+5]=a+3;
            }
            plume.vertices=vertices;
            plume.triangles=indices;
            plume.bounds=new Bounds(Vector3.up*12,new Vector3(80,38,80));
        }

        internal void Draw(Vector3 foot,Quaternion rotation,float strength,float lamp,int index,double epoch,Vector3 rime=default)
        {
            props.SetVector("_Stream",new Vector4(strength,lamp,index*9.49f,(float)(epoch%1200)));
            props.SetVector("_Rime",rime);
            var rp=new RenderParams(material) { layer=FloraField.Scenery, matProps=props, receiveShadows=false,
                shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off };
            if(rime.z>0) rp.worldBounds=new Bounds(foot,Vector3.one*(2*rime.z));
            Graphics.RenderMesh(rp,plume,0,Matrix4x4.TRS(foot,rotation,Vector3.one));
        }

        public void Dispose() { Object.Destroy(material); Object.Destroy(plume); }
    }
}
