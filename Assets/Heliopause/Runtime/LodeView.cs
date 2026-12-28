using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Hands the bodies around the eye to the ground shaders. Main bodies come
    // first, since they also tint the hills that a pilot sees.
    [AutoStaticsCleanup]
    static partial class LodeView
    {
        internal const int Most=14, Mains=5;
        const float Far=6000, Close=300, Refresh=24;
        [NoAutoStaticsCleanup] static readonly List<Lode> near=new(), shown=new();
        [NoAutoStaticsCleanup] static readonly List<Vector2> falls=new();
        [NoAutoStaticsCleanup] static readonly List<GroundStroke> holes=new();
        [NoAutoStaticsCleanup] static readonly Vector4[] place=new Vector4[Most], plane=new Vector4[Most], kind=new Vector4[Most], trail=new Vector4[Most];
        [NoAutoStaticsCleanup] static (int world,ulong seed,double x,double z,(int,int) holes) taken=(-1,0,0,0,default);
        static int mains;
        static bool blank;

        // Rises with every hull and every cutter that has opened the ground.
        static (int,int) Holes => (ImpactField.Version,GroundLedger.Count);

        static double Away(in Lode lode,double x,double z) =>
            Math.Sqrt((lode.x-x)*(lode.x-x)+(lode.z-z)*(lode.z-z))-lode.Girth;

        static float Fade(double d,double end) => Mathf.SmoothStep(0,1,(float)((end-d)/(.25*end)));

        static void Gather(double x,double z)
        {
            taken=(World,GroundKey(World),x,z,Holes);
            shown.Clear();
            near.Clear();
            foreach(var camp in Strata.Camps(World,x,z))
                foreach(var body in Strata.Mains(World,camp))
                {
                    var lode=body;
                    lode.z+=2*Math.PI*Radius*Math.Round((z-lode.z)/(2*Math.PI*Radius));
                    if(lode.show>0 && Away(lode,x,z)<Far) near.Add(lode);
                }
            near.Sort((a,b)=>Away(a,x,z).CompareTo(Away(b,x,z)));
            for(int i=0;i<Math.Min(Mains,near.Count);i++) shown.Add(near[i]);
            mains=shown.Count;
            Strata.Near(World,x,z,Close,near);
            // A body that no ground shows comes to light where somebody has dug.
            if(ImpactField.Dug(x,z,Close,holes))
                foreach(var lode in near)
                    if(lode.show<=0 && shown.Count<Most && holes.Exists(hole=>Opened(lode,hole))) shown.Add(lode);
            // So does one that a pit or a tunnel has reached.
            foreach(var op in GroundLedger.Bores(x,z,Close))
                foreach(var lode in near)
                    if(lode.show<=0 && shown.Count<Most && !shown.Contains(lode) && Opened(lode,op)) shown.Add(lode);
            foreach(var lode in near)
            {
                if(shown.Count==Most) break;
                if(lode.show>0 && lode.reach<=140) shown.Add(lode);
            }
            falls.Clear();
            foreach(var lode in shown)
            {
                const float d=6;
                falls.Add(new Vector2(IntactHeight(lode.x-d,lode.z)-IntactHeight(lode.x+d,lode.z),
                    IntactHeight(lode.x,lode.z-d)-IntactHeight(lode.x,lode.z+d))/(2*d));
            }
        }

        static bool Opened(in Lode lode,in GroundOp bore)
        {
            for(int i=0;i<=4;i++)
            {
                var p=new float3((float)(bore.x-lode.x),bore.y-lode.y,(float)ImpactField.Wrap(bore.z-lode.z))+bore.run*(i*.25f);
                if(math.max(math.abs(p.x),math.abs(p.z))<lode.Girth+bore.radius && lode.Gap(p)<bore.radius+1) return true;
            }
            return false;
        }

        // Whether a hole goes down to this body, give or take a metre.
        static bool Opened(in Lode lode,in GroundStroke hole)
        {
            for(int i=0;i<=4;i++)
            {
                double x=hole.east-hole.axis.x*hole.length*i/4, z=hole.north-hole.axis.y*hole.length*i/4;
                var p=new float3((float)(x-lode.x),IntactHeight(x,z)-hole.depth-1-lode.y,(float)ImpactField.Wrap(z-lode.z));
                if(math.max(math.abs(p.x),math.abs(p.z))<lode.Girth+hole.radius && lode.Gap(p)<hole.radius) return true;
            }
            return false;
        }

        internal static void Upload(double east,double north,float altitude,Vector3 observer)
        {
            bool visible=altitude<5600;
            if(!visible)
            {
                if(!blank) Shader.SetGlobalInteger("_LodeCount",0);
                blank=true;
                return;
            }
            blank=false;
            double x=east+observer.x, z=north+observer.z;
            if(taken.world!=World || taken.seed!=GroundKey(World) || Math.Abs(x-taken.x)>Refresh || Math.Abs(z-taken.z)>Refresh || taken.holes!=Holes) Gather(x,z);
            for(int i=0;i<shown.Count;i++)
            {
                var lode=shown[i];
                float show=(lode.show>0?1:-1)*Fade(Away(lode,x,z),i<mains?Far:Close-2*Refresh);
                place[i]=new Vector4((float)(lode.x-east),lode.y,(float)(lode.z-north),lode.half);
                plane[i]=new Vector4(lode.normal.x,lode.normal.y,lode.normal.z,lode.seed);
                // The fraction beside the form carries how rich the body is.
                kind[i]=new Vector4(lode.reach,(int)lode.ore,lode.down,(int)lode.form+Mathf.Min(.95f,.68f*lode.rich));
                trail[i]=new Vector4(falls[i].x,falls[i].y,lode.wave,show);
            }
            Shader.SetGlobalInteger("_LodeCount",shown.Count);
            Shader.SetGlobalInteger("_LodeMains",mains);
            Shader.SetGlobalFloat("_BlackSand",Ore.Recipe(World,Matter.Titanium));
            if(shown.Count==0) return;
            Shader.SetGlobalVectorArray("_LodePlace",place);
            Shader.SetGlobalVectorArray("_LodePlane",plane);
            Shader.SetGlobalVectorArray("_LodeKind",kind);
            Shader.SetGlobalVectorArray("_LodeTrail",trail);
        }
    }
}
