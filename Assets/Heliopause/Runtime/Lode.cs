using Unity.Collections;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // What the ground is made of. Spoil is anything that has been moved once.
    // The number is stored and sent, so new entries go to the end.
    public enum Matter : byte
    {
        Air, Soil, Rock, Spoil, Quartz, Copper, Iron, Gold, Aluminium, Titanium, Graphite, Zinc,
        Nickel, Tin, Lithium, Silver, Uranium, Chromite, Opal, Meteorite, RareEarth, Platinum, Diamond
    }

    // Sheet: vein, reef or bed. Pod: lens or stock. Pipe: a throat that narrows
    // downwards. Blanket: weathered ground that follows the surface.
    public enum Form : byte { Sheet, Pod, Pipe, Blanket }

    // One body of mineral in the rock. The land is laid over it afterwards, so
    // whatever stands out of the ground is a part of it. Mirrors Lodes.hlsl.
    public struct Lode
    {
        // The middle of a sheet or a pod, the top of a pipe.
        public double x, z;
        public float y, half, reach, down, seed, rise;
        // Wave bends a sheet. For a pod or a pipe it is how many metres of the
        // rock around it have rotted with it. Show is 1 for a body that marks
        // the ground anywhere. Rich is the assay, which a server can keep.
        public float wave, show, rich;
        public float3 normal;
        public Matter ore;
        public Form form;

        // Strike and dip direction. A flat body has no strike, so any will do.
        public readonly void Axes(out float3 along,out float3 dip)
        {
            along=normal.x*normal.x+normal.z*normal.z>1e-5f?normalize(float3(normal.z,0,-normal.x)):float3(1,0,0);
            dip=cross(normal,along);
            if(dip.y>0) dip=-dip;
        }

        // Gold and tin came up a sheaf of cracks. They part and meet again.
        public readonly int Strands => ore==Matter.Tin?2:ore==Matter.Gold?1:0;
        public readonly float Fork(float u) => (.8f+2.6f*half)*(1+.8f*sin(u/max(1,reach/68)*.13f+seed*37));

        // Metres from the middle of a sheet and its half thickness there. It
        // swells, pinches out, wanders and is broken by small faults. Long ones
        // do so more slowly.
        public readonly float Across(float3 p,out float thickness)
        {
            Axes(out var along,out var dip);
            float u=dot(p,along), v=dot(p,dip), slow=max(1,reach/68);
            float a=u/slow, b=v/slow;
            float bend=1.1f*sin(a*.071f+seed*6)+.55f*sin(b*.113f+a*.049f+seed*17)+.16f*sin(a*.53f-b*.37f+seed*29)
                +.9f*clamp(9*sin(a*.083f+seed*47),-1,1);
            float swell=.62f+.38f*sin(a*.19f+seed*11)*sin(b*.157f+seed*23)+.16f*sin(a*.83f+b*.61f);
            thickness=half*swell*(1-smoothstep(.72f,1,sqrt(u*u/(reach*reach)+v*v/(down*down))));
            float w=dot(p,normal)-bend*wave*slow;
            if(Strands==0) return w;
            float fork=Fork(u);
            return w-fork*clamp(round(w/fork),-Strands,Strands);
        }

        // Metres from this point to the skin of the body, below zero inside.
        public readonly float Gap(float3 p)
        {
            if(form==Form.Sheet)
            {
                float across=abs(Across(p,out float thickness));
                return across-thickness;
            }
            float rim=Rim(p.xz);
            if(form==Form.Pipe) return max(length(p.xz)*rim-half*(1-.75f*saturate(-p.y/down)),max(p.y,-down-p.y));
            Axes(out var along,out var dip);
            var q=float3(dot(p,along)*rim,dot(p,normal),dot(p,dip)*rim);
            var size=float3(reach,half,down);
            // Good to a few percent near the skin, where it matters.
            float k=length(q/size);
            return k*(k-1)/max(1e-5f,length(q/(size*size)));
        }

        // The outline of a pod, pipe or blanket is never a circle.
        readonly float Rim(float2 p)
        {
            float turn=atan2(p.y,p.x);
            return 1+.13f*sin(turn*2+seed*19)+.08f*sin(turn*3+seed*41)+.05f*sin(turn*7+seed*73);
        }

        // Share of the ground inside a blanket that carries it. It is eaten away
        // in patches.
        public readonly float Cover(float2 p)
        {
            float r=length(p)*Rim(p)/reach;
            float patch=sin(p.x*.021f+seed*31)*sin(p.y*.017f+seed*47)+.5f*sin(p.x*.047f-p.y*.039f+seed*7);
            return smoothstep(-.25f,.35f,1.5f*(1-r)+.55f*patch)*(1-smoothstep(.8f,1,length(p)/reach));
        }

        // The way across its bands. Molten rock flowed upright, so a body with no
        // bedding shows them at a steep angle.
        public readonly float3 Bands => form==Form.Sheet?normal:normalize(float3(sin(seed*40),.35f,cos(seed*40)));

        // Where the body reaches highest, from its middle.
        public readonly float3 Crown()
        {
            if(form!=Form.Pod) return default;
            Axes(out _,out var dip);
            float deep=down/Rim(-dip.xz);
            var top=half*half*normal.y*normal+deep*deep*dip.y*dip;
            return top/sqrt(top.y);
        }

        // No part of the body, nor of its mark on the ground, lies farther from
        // its middle than this on the map.
        public readonly float Girth => form switch
        {
            Form.Sheet => max(reach,down*normal.y)+half+2.8f*wave*max(1,reach/68)+Strands*1.8f*(.8f+2.6f*half),
            Form.Blanket => reach,
            Form.Pipe => 1.35f*half+wave,
            _ => 1.35f*max(reach,down*normal.y)+wave
        };

        // How rich the body is here. Shoots run down the dip, and the deep
        // part of any vein is better than what weather has leached.
        public readonly float Grade(float3 p,float depth)
        {
            Axes(out var along,out _);
            float shoot=.5f+.5f*sin(dot(p,along)/max(1,reach/68)*.31f+seed*31+.8f*sin(p.y*.09f));
            return saturate((.16f+.44f*shoot+.40f*saturate(depth/45))*rich);
        }

        public readonly bool Holds(float3 p,float depth)
        {
            float girth=Girth;
            if(abs(p.x)>girth || abs(p.z)>girth) return false;
            return form==Form.Blanket?depth<half*2 && Cover(p.xz)>.5f:Gap(p)<0;
        }

        // Each storm leaves a thin layer of heavy grains, and tide after tide
        // they pile up along one line of the beach.
        public static float SandGrade(float sand,float y)
        {
            float phase=y*3.1f;
            return saturate(sand*(.30f+.45f*abs((phase-floor(phase))*2-1)));
        }

        // The answer that pays a miner. Only the owner of the ground asks it.
        // Sand is Strata.Sand at this place.
        public static Matter At(double x,float y,double z,float surface,float head,bool spoil,float placer,
            NativeArray<Lode> lodes,out float grade,float sand=0)
        {
            grade=0;
            if(spoil) return Matter.Spoil;
            for(int i=0;i<lodes.Length;i++)
            {
                var lode=lodes[i];
                if(y>head && lode.form!=Form.Blanket) continue;
                var p=float3((float)(x-lode.x),y-lode.y,(float)(z-lode.z));
                if(!lode.Holds(p,surface-y)) continue;
                grade=lode.Grade(p,surface-y);
                return lode.ore;
            }
            if(sand>.25f && surface-y<1+2*sand)
            {
                grade=SandGrade(sand,y);
                return Matter.Titanium;
            }
            if(y<=head) return Matter.Rock;
            grade=y<head+.35f?.06f*placer:0;
            return grade>0?Matter.Gold:Matter.Soil;
        }
    }
}
