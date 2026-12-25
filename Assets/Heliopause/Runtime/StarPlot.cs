using System;
using Unity.Mathematics;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Orthographic orrery. The two binaries use a larger scale than their
    // shared stellar orbit, so even the close companions resolve as targets.
    // Ranges always come from the unscaled ephemeris.
    sealed class StarPlot : IDisposable
    {
        const int Count=OceanWorld.WorldCount;
        readonly Vector4[] bodies=new Vector4[Count], orbits=new Vector4[Count], axes=new Vector4[Count];
        readonly Rect[] tags=new Rect[Count];
        public readonly Rect Area=new(28,100,852,566);
        public float Zoom {get; private set;}=1;
        public int Hover {get; private set;}=-1;
        public Vector2 Centre(int world)=>Area.position+(Vector2)bodies[world];
        public Rect Tag(int world)=>tags[world];
        Vector3 right,up,toward;
        Vector2 angles,pan,start,last;
        Vector3 sun;
        int picked=-1;
        bool dragging;
        Material material;
        RenderTexture frame;

        public void ReleaseFrame()
        {
            if(frame) { frame.Release(); Object.Destroy(frame); }
            frame=null;
        }

        public void Dispose()
        {
            ReleaseFrame();
            if(material) Object.Destroy(material);
            material=null;
        }

        public void Reset()
        {
            angles=new(-21,0);
            pan=Vector2.zero;
            Zoom=1;
            dragging=false;
            picked=Hover=-1;
        }

        // Screen y points down. Positive depth is toward the observer.
        Vector3 Project(Vector3 p) => new(Vector3.Dot(right,p),-Vector3.Dot(up,p),Vector3.Dot(toward,p));
        static Vector3 V(double3 v)=>new((float)v.x,(float)v.y,(float)v.z);

        public void Calculate()
        {
            double epoch=BinarySystem.Time;
            var other=SolarSystem.Secondary(epoch);
            var star=SolarSystem.Centre(epoch);
            var x=V(math.normalize(other));
            var y=V(math.normalize(other*.5-star));
            var z=Vector3.Cross(x,y);
            var rotation=Quaternion.Euler(angles.x,angles.y,0);
            Vector3 Basis(Vector3 axis)=>x*axis.x+y*axis.y+z*axis.z;
            right=Basis(rotation*Vector3.right);
            up=Basis(rotation*Vector3.up);
            toward=Basis(rotation*Vector3.forward);

            const float separation=420;
            var point=(Vector3)(Area.size*.5f+pan);
            var origin=other*.5-math.normalize(other*.5-star)*(SolarSystem.Distance*.343);
            Vector3 Locate(double3 centre) => point+Project(V((centre-origin)/SolarSystem.Distance))*separation*Zoom;
            sun=Locate(star);
            for(int i=0;i<Count;i++)
            {
                var root=Locate(i<2?default:other);
                var radial=V(BinarySystem.PairOffset(i,epoch)*.0000067)*Zoom;
                var tangent=Vector3.Cross(V(math.normalize(BinarySystem.Spin(i))),radial);
                var a=Project(radial);
                var b=Project(tangent);
                var centre=root+a;
                float radius=37*Mathf.Pow(Zoom,.83f);
                bodies[i]=new(centre.x,centre.y,centre.z,radius);
                orbits[i]=new(root.x,root.y,a.x,a.y);
                axes[i]=new(b.x,b.y,a.z,b.z);
            }
            PlaceTags();
        }


        void PlaceTags()
        {
            // Keep labels clear of both nearby globes. If two worlds pass
            // directly in front of one another the lower strip stays usable.
            for(int i=0;i<Count;i++)
            {
                var p=Centre(i);
                float reach=bodies[i].w+11;
                tags[i]=default;
                if(!Area.Contains(p)) continue;
                for(int trial=0;trial<4;trial++)
                {
                    var center=p+(trial switch
                    {
                        0=>Vector2.up*(reach+14),
                        1=>Vector2.down*(reach+14),
                        2=>Vector2.right*(reach+48),
                        _=>Vector2.left*(reach+48)
                    });
                    var rect=new Rect(center.x-48,center.y-14,96,28);
                    if(!Area.Contains(rect.min) || !Area.Contains(rect.max)) continue;
                    bool clear=true;
                    for(int j=0;j<Count && clear;j++)
                    {
                        if(j<i && tags[j].Overlaps(rect)) clear=false;
                        var delta=Centre(j)-center;
                        float dx=Mathf.Max(Mathf.Abs(delta.x)-48,0), dy=Mathf.Max(Mathf.Abs(delta.y)-14,0);
                        if(dx*dx+dy*dy<reach*reach) clear=false;
                    }
                    if(clear) { tags[i]=rect; break; }
                }
            }
        }

        int Hit(Vector2 cursor)
        {
            if(!Area.Contains(cursor)) return -1;
            int hit=-1;
            for(int i=0;i<Count;i++)
            {
                if(tags[i].Contains(cursor)) return i;
                float radius=bodies[i].w+6;
                if((cursor-Centre(i)).sqrMagnitude<=radius*radius && (hit<0 || bodies[i].z>bodies[hit].z))
                    hit=i;
            }
            return hit;
        }

        public int Input(Vector2 pointer,bool press,bool held,bool released,float wheel)
        {
            if(Area.Contains(pointer) && wheel!=0)
            {
                float old=Zoom;
                Zoom=Mathf.Clamp(Zoom*Mathf.Exp(Mathf.Clamp(wheel,-1,1)*.17f),1,5);
                var anchor=pointer-Area.center;
                pan=Zoom==1?Vector2.zero:anchor+(pan-anchor)*(Zoom/old);
                Calculate();
            }
            Hover=Hit(pointer);
            if(press)
            {
                dragging=Area.Contains(pointer);
                start=last=pointer;
                picked=Hover;
            }
            if(dragging && (held || released) && (pointer-start).sqrMagnitude>16)
            {
                picked=-1;
                var delta=(pointer-last)*(.28f/Zoom);
                angles=new Vector2(Mathf.Repeat(angles.x-delta.y+180,360)-180,Mathf.Repeat(angles.y-delta.x+180,360)-180);
                last=pointer;
                Calculate();
            }
            if(!held) dragging=false;
            return released && picked==Hover?picked:-1;
        }

        public void Draw(float scale,int selected,int target,Transfer route)
        {
            if(!material)
            {
                var shader=Resources.Load<Shader>("StarMap");
                if(!shader || !shader.isSupported) return;
                material=new Material(shader);
            }
            int width=Mathf.RoundToInt(Area.width*Mathf.Clamp(scale,1,2));
            int height=Mathf.RoundToInt(Area.height*Mathf.Clamp(scale,1,2));
            if(!frame || frame.width!=width || frame.height!=height)
            {
                ReleaseFrame();
                // The plot is mostly below 1% linear intensity. Eight-bit
                // quantization would turn the stellar falloff into bands.
                frame=new RenderTexture(width,height,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                    { name="System chart" };
            }
            material.SetVector("_PlotSize",Area.size);
            material.SetVectorArray("_Bodies",bodies);
            material.SetVectorArray("_OrbitA",orbits);
            material.SetVectorArray("_OrbitB",axes);
            material.SetVector("_PlotStar",new Vector4(sun.x,sun.y,sun.z,28*Zoom));
            material.SetVector("_PlotRight",right);
            material.SetVector("_PlotUp",up);
            material.SetVector("_PlotNear",toward);
            material.SetVector("_Selection",new Vector4(selected,Hover,OceanWorld.World,target));
            material.SetFloat("_Crossing",route.Active?route.Progress:-1);
            var saved=RenderTexture.active;
            Graphics.Blit(Texture2D.whiteTexture,frame,material);
            RenderTexture.active=saved;
            GUI.DrawTexture(Area,frame);
        }
    }
}
