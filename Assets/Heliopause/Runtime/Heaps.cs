using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The single fair weather clouds between the ground and the high deck of
    // Vesper, where the pilot meets them. CloudHeaps.hlsl draws the same ones
    // and says where their sizes come from.
    static class Heaps
    {
        internal const float Foot=1180, Lid=3650;
        const float Cell=2600, Stray=.22f, Roam=.47f, Life=1196;

        static float Fade(float from,float to,float v)
        {
            float t=Mathf.Clamp01((v-from)/(to-from));
            return t*t*(3-2*t);
        }

        // Share of the places that hold one. Open is less than one where a test
        // front keeps the sky clear.
        internal static float Share(Vector3 layer,float storm,float open) =>
            Fade(.36f,.54f,Noise(new Vector3(layer.x/18000+7,layer.y/9000+19,layer.z/18000+3)))*(1-.6f*Fade(.75f,1,storm))*open;

        // One near the middle of a heap, nought at its skin.
        internal static float Mass(Vector3 layer,Vector3 up,float y,float share)
        {
            if(y<=Foot || y>=Lid || share<=0) return -9;
            Vector3 at=RotateBand(layer)/Cell-.5f*Vector3.one, axis=RotateBand(up);
            var low=new Vector3(Mathf.Floor(at.x),Mathf.Floor(at.y),Mathf.Floor(at.z));
            float rise=y-Foot, sum=0;
            for(int i=0;i<8;i++)
            {
                var step=new Vector3(i&1,(i>>1)&1,i>>2);
                var place=low+step;
                uint cell=unchecked((uint)(int)place.x*1597334677u+(uint)(int)place.y*3812015801u+(uint)(int)place.z*2798796415u);
                float x=Hash(cell+101u), v=Hash(cell+211u), z=Hash(cell+307u), rank=Hash(cell+401u);
                float size=Mathf.Repeat(x*4096,1), slim=Mathf.Repeat(v*4096,1);
                float body=Mathf.Lerp(size*size*size,size,.9f*share);
                var pull=new Vector3(1-4*Mathf.Repeat(place.x*.5f,1),1-4*Mathf.Repeat(place.y*.5f,1),1-4*Mathf.Repeat(place.z*.5f,1));
                var d=(place-at+Mathf.Lerp(Roam,Stray,body)*Vector3.Lerp(new Vector3(2*x-1,2*v-1,2*z-1),pull,.6f))*Cell;
                float off=Vector3.Dot(d,axis)/Life, grown=Mathf.Clamp01((1.3f*share-rank)/.35f)*(1-off*off*off*off);
                if(off*off>=1 || grown<=.02f) continue;
                float wide=Mathf.Lerp(260,1090,body)*Mathf.Sqrt(grown), high=wide*Mathf.Lerp(.8f,1.2f,slim)*Mathf.Lerp(1,1.85f,body);
                d-=axis*Vector3.Dot(d,axis);
                float a=d.magnitude/wide, b=rise/high;
                float tuck=Mathf.Clamp01(1-3*b);
                sum+=Mathf.Exp(-6*Mathf.Min(Mathf.Sqrt(a*a+b*b+.84f*tuck*tuck),12));
            }
            float cap=Mathf.Clamp01(1-(Lid-y)/320);
            return sum>1e-20f ? 1+Mathf.Log(sum)/6-cap*cap : -9;
        }

        // How deep in cloud a point is, from nought in clear air to one.
        internal static float Within(Vector3 layer,Vector3 up,float y,float share) =>
            Fade(-.02f,.12f,Mass(layer,up,y,share))*Fade(Foot,Foot+60,y);
    }
}
