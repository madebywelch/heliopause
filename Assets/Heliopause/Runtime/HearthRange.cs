using System;
using UnityEngine;

namespace Heliopause
{
    // A keeper family belongs to a place on Lumen, not to the cells currently loaded.
    // Use the undisturbed ground to choose it. Digging must never move a family.
    internal sealed partial class HearthRange
    {
        internal const int Step=500;
        const int Lumen=2, Ways=8, Grid=OceanWorld.Spacing;
        internal readonly double East,North;
        internal readonly float Height,Mean,Radius,Rise;
        internal readonly uint Seed;

        readonly struct Path
        {
            internal readonly Vector3 forward;
            internal readonly float bend,wave,phase;
            internal Path(float angle,float bend,float wave,float phase)
            {
                forward=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                (this.bend,this.wave,this.phase)=(bend,wave,phase);
            }
        }
        readonly Path[] paths=new Path[Ways];
        readonly float[] lengths=new float[Ways];

        // Traces use exactly the triangles of the 4 m contact lattice, even in a
        // distant view with no collision mesh. Only touched corners need a sample.
        const int Half=18,Side=Half*2+1;
        readonly float[] heights=new float[Side*Side];
        float Corner(int x,int z)
        {
            ref float y=ref heights[(z+Half)*Side+x+Half];
            if(float.IsNaN(y)) y=OceanWorld.IntactHeight(Lumen,East+x*Grid,North+z*Grid,0)-Height;
            return y;
        }
        float Floor(float x,float z,out float slope)
        {
            int i=Mathf.FloorToInt(x/Grid),j=Mathf.FloorToInt(z/Grid);
            float u=x/Grid-i,v=z/Grid-j;
            float right=Corner(i+1,j),top=Corner(i,j+1);
            bool first=u+v<=1;
            float y=first?Corner(i,j):Corner(i+1,j+1);
            float a=right-y,b=top-y;
            slope=(a*a+b*b)/(Grid*Grid);
            return y+(first?u*a+v*b:(1-v)*a+(1-u)*b);
        }

        HearthRange(double x,double z,float height,float mean,uint seed)
        {
            (East,North,Height,Mean,Seed)=(x,z,height,mean,seed);
            float mild=Mathf.SmoothStep(0,1,Mathf.InverseLerp(5,8,mean));
            Radius=Mathf.Lerp(5.5f,4,mild);
            Rise=Mathf.Lerp(2.5f,1.6f,mild);
            Array.Fill(heights,float.NaN);
        }
        float Draw(int index) => OceanWorld.Hash(unchecked(Seed+0x9e3779b9u*(uint)index));

        static bool Moss(double x,double z,float height,Vector3 up)
        {
            var soil=Habitat.Sample(Lumen,x,z,height,up);
            return soil.Suitable(3) && soil.Grass>=.35f && soil.Soil>=.38f && soil.Wind<=.45f;
        }

        internal static bool Find(int cellX,int cellZ,out HearthRange site)
        {
            site=null;
            double globe=OceanWorld.RadiusOf(Lumen);
            uint seed=OceanWorld.SiteSeed(Lumen,cellX,cellZ);
            var wind=Squall.Flow(Lumen).normalized;
            for(int k=0;k<8;k++)
            {
                // At least 200 m between heaps, even across a cell boundary.
                uint r=unchecked(seed+0x6a09e667u*(uint)k);
                double x=cellX*(double)Step+Grid*(25+Mathf.FloorToInt(75*OceanWorld.Hash(r)));
                double z=cellZ*(double)Step+Grid*(25+Mathf.FloorToInt(75*OceanWorld.Hash(r^0xbf58476du)));
                if(Math.Abs(x)>globe*(35*Math.PI/180) || Math.Abs(z)>globe*Math.PI) continue;
                var point=OceanWorld.PointOn(Lumen,x/globe,z/globe);
                if(Mathf.Abs(WorldClimate.Slant(Lumen,point))>.5735764f) continue;
                float y=OceanWorld.IntactHeight(Lumen,x,z,0);
                if(y<3) continue;
                float mean=WorldClimate.Zone(Lumen,x/globe,z/globe,y).Celsius;
                if(mean< -3 || mean>10 || mean>6 && OceanWorld.Hash(seed^0xd1b54a35u)>.32f) continue;
                float dx=OceanWorld.IntactHeight(Lumen,x+Grid,z,0)-OceanWorld.IntactHeight(Lumen,x-Grid,z,0);
                float dz=OceanWorld.IntactHeight(Lumen,x,z+Grid,0)-OceanWorld.IntactHeight(Lumen,x,z-Grid,0);
                var up=new Vector3(-dx,2*Grid,-dz).normalized;
                if(up.y<.978148f || Vector3.Dot(up,wind)<-.06f) continue;
                if(!Moss(x,z,y,up)) continue;
                var home=new HearthRange(x,z,y,mean,seed);
                if(!home.Survey()) continue;
                site=home;
                return true;
            }
            return false;
        }

        internal static string CheckAim(int species,double x,double z)
        {
            x=Grid*Math.Round(x/Grid);
            z=Grid*Math.Round(z/Grid);
            float y=OceanWorld.IntactHeight(Lumen,x,z,0);
            double globe=OceanWorld.RadiusOf(Lumen);
            float mean=WorldClimate.Zone(Lumen,x/globe,z/globe,y).Celsius;
            if(mean>10 || mean<(species==FaunaKinds.Thatchcurl?6:-3))
                return species==FaunaKinds.Thatchcurl?"Needs a mean of 6 to 10 °C":"Needs a mean of -3 to 10 °C";
            return y>=3 && Moss(x,z,y,Vector3.up)?null:"Needs sheltered moss";
        }

        // Aim and home both lie on the contact lattice. For a ring, face
        // from the mound towards the aim and put the mound 44 m behind it.
        internal static HearthRange Planted(in LifeSite aim,uint key)
        {
            bool ring=aim.Species==FaunaKinds.Thatchcurl;
            double x=aim.East,z=aim.North;
            if(ring)
            {
                x-=Grid*Mathf.RoundToInt(44*Mathf.Sin(aim.Heading)/Grid);
                z-=Grid*Mathf.RoundToInt(44*Mathf.Cos(aim.Heading)/Grid);
            }
            double globe=OceanWorld.RadiusOf(Lumen);
            if(Math.Abs(x)>globe*(35*Math.PI/180) || Math.Abs(z)>globe*Math.PI ||
                Mathf.Abs(WorldClimate.Slant(Lumen,OceanWorld.PointOn(Lumen,x/globe,z/globe)))>.5735764f) return null;
            float y=OceanWorld.IntactHeight(Lumen,x,z,0);
            float mean=WorldClimate.Zone(Lumen,x/globe,z/globe,y).Celsius;
            if(y<3 || mean< -3 || mean>10) return null;
            float dx=OceanWorld.IntactHeight(Lumen,x+Grid,z,0)-OceanWorld.IntactHeight(Lumen,x-Grid,z,0);
            float dz=OceanWorld.IntactHeight(Lumen,x,z+Grid,0)-OceanWorld.IntactHeight(Lumen,x,z-Grid,0);
            var up=new Vector3(-dx,2*Grid,-dz).normalized;
            if(up.y<.978148f || Vector3.Dot(up,Squall.Flow(Lumen).normalized)<-.06f || !Moss(x,z,y,up)) return null;
            var site=new HearthRange(x,z,y,mean,key);
            if(!site.Survey(aim.Heading)) return null;
            if(ring)
            {
                site.SurveyRelics(true);
                // A late guest must still reconstruct the family after digging erased the ring.
                var p=site.relics[0];
                if(p==Vector3.zero || x+p.x!=aim.East || z+p.z!=aim.North) return null;
            }
            return site;
        }

        bool Foot(int east,int north)
        {
            // Both halves of every square under the heap must drain gently
            // (tan(12 degrees) squared). A broad flat foot supports the thatch.
            for(int z=north-2;z<north+2;z++) for(int x=east-2;x<east+2;x++)
            {
                Floor(x*Grid,z*Grid,out float a);
                Floor((x+.75f)*Grid,(z+.75f)*Grid,out float b);
                if(Mathf.Max(a,b)>.04518f) return false;
            }
            return true;
        }

        bool Survey(float? bearing=null)
        {
            if(!Foot(0,0)) return false;
            // Centre the first gap on the selected old ring.
            float turn=bearing.HasValue?bearing.Value-(1+.18f*(Draw(2)+Draw(7)))*Mathf.PI/Ways:Draw(1)*2*Mathf.PI;
            int moss=0;
            for(int i=0;i<Ways;i++)
            {
                int k=2+i*5;
                paths[i]=new Path(turn+(i+.18f*Draw(k))*2*Mathf.PI/Ways,
                    .55f+.55f*Draw(k+1),.14f+.08f*Draw(k+2),Draw(k+3)*2*Mathf.PI);
                int far=35+Mathf.FloorToInt(25.999f*Draw(k+4));
                for(int d=0;d<=far;d++)
                {
                    var p=Point(i,d);
                    float h=Height+Floor(p.x,p.z,out float slope);
                    if(h<1.8f || slope>.09f) break;
                    lengths[i]=d;
                }
                if(lengths[i]<35) return false;
                var end=Trail(i,lengths[i]);
                if(Habitat.Sample(Lumen,East+end.x,North+end.z,Height+end.y,Vector3.up).Suitable(3)) moss++;
            }
            return moss>=4;
        }

        // In the gaps between trails, the dark rings are older homes. A tenth
        // of families have also started a young, still cold heap. Reserve at
        // most one patch per gap so no two generations cover one another.
        Vector3[] relics;
        internal bool Relic(int slot,out Vector3 center)
        {
            center=default;
            if((uint)slot>4 || OceanWorld.World!=Lumen) return false;
            if(relics==null) SurveyRelics();
            var p=relics[slot];
            if(p==Vector3.zero) return false;
            // Excavation erases this mark without moving the others.
            double x=East+p.x,z=North+p.z;
            int r=slot==4?2:7;
            if(GroundLedger.Opened(Lumen,x,z,r) || ImpactField.Intersects(Lumen,x-r,z-r,x+r,z+r)) return false;
            center=p;
            return true;
        }

        void SurveyRelics(bool ringFirst=false)
        {
            relics=new Vector3[5];
            int wanted=Draw(300)<.5f?3:4,count=0;
            bool bud=Draw(301)<.1f;
            double globe=OceanWorld.RadiusOf(Lumen);
            var wind=Squall.Flow(Lumen).normalized;
            for(int i=0;i<Ways && (bud || count<wanted);i++)
            {
                bool target=ringFirst && i==0;
                int gap=((ringFirst?0:(int)(Seed>>16))+i*3)%Ways;
                var left=paths[gap].forward;
                var right=paths[(gap+1)%Ways].forward;
                var direction=(left+right).normalized;
                int first=target?2:(int)(Draw(302+i)*5);
                for(int attempt=0;attempt<(target?1:5);attempt++)
                {
                    float range=34+5*((first+attempt*3)%5);
                    int x=Mathf.RoundToInt(direction.x*range/Grid),z=Mathf.RoundToInt(direction.z*range/Grid);
                    var p=new Vector3(x*Grid,Corner(x,z),z*Grid);
                    // Clear the full footprint plus the winding of each trail.
                    if(Vector3.Cross(left,p).y<10 || Vector3.Cross(p,right).y<10) continue;
                    float h=Height+p.y;
                    if(h<3) continue;
                    double e=East+p.x,n=North+p.z;
                    if(Math.Abs(e)>globe*(35*Math.PI/180) || Math.Abs(n)>globe*Math.PI) continue;
                    if(Mathf.Abs(WorldClimate.Slant(Lumen,OceanWorld.PointOn(Lumen,e/globe,n/globe)))>.5735764f) continue;
                    float mean=WorldClimate.Zone(Lumen,e/globe,n/globe,h).Celsius;
                    if(mean< -3 || mean>10) continue;
                    var up=new Vector3(Corner(x-1,z)-Corner(x+1,z),2*Grid,Corner(x,z-1)-Corner(x,z+1)).normalized;
                    if(Vector3.Dot(up,wind)<-.06f || !Moss(e,n,h,up) || !Foot(x,z)) continue;
                    if(bud && !target) { relics[4]=p; bud=false; }
                    else relics[count++]=p;
                    break;
                }
            }
        }

        Vector3 Point(int trail,float metres)
        {
            ref readonly var p=ref paths[trail];
            float side=p.bend*Mathf.Clamp01(metres/8)*Mathf.Sin(p.phase+p.wave*metres);
            return p.forward*(Radius+metres)+new Vector3(p.forward.z,0,-p.forward.x)*side;
        }

        // Height relative to the centre for thatch, feet and both edges of a trail.
        internal float Ground(float x,float z) => Floor(x,z,out _);
        internal float Length(int trail) => lengths[trail];
        internal Vector3 Mouth(int trail) => Trail(trail,0);
        internal Vector3 Trail(int trail,float metres)
        {
            var p=Point(trail,Mathf.Clamp(metres,-Radius,lengths[trail]));
            p.y=Ground(p.x,p.z);
            return p;
        }
    }
}
