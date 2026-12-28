using System;
using UnityEngine;

namespace Heliopause
{
    // Torn leaves and seeds from plants that break near the observer. A fixed
    // pool drawn with the plants' own shader. Nothing here outlives a few
    // seconds or matters to anyone else, so it is neither sent nor saved.
    internal sealed class FloraShreds
    {
        const int Capacity=72;

        struct Shred
        {
            internal double east,north;
            internal float up,floor,born,life,size,drag;
            internal int line;
            internal Vector3 speed,axis;
            internal float turn,spin;
        }

        readonly Shred[] shreds=new Shred[Capacity];
        readonly Mesh[] shapes=new Mesh[FloraLineage.SpeciesCount*FloraLineage.Varieties*FloraLineage.Populations+3];
        readonly Matrix4x4[] poses=new Matrix4x4[Capacity];
        int next;
        float budget,last;
        AudioSource ice;
        AudioLowPassFilter muffle;
        AudioClip snap;

        internal int Count { get; private set; }

        internal void Clear()
        {
            Array.Clear(shreds,0,shreds.Length);
            for(int i=0;i<shapes.Length;i++)
            {
                if(shapes[i]) UnityEngine.Object.Destroy(shapes[i]);
                shapes[i]=null;
            }
            Count=0;
            if(ice) UnityEngine.Object.Destroy(ice.gameObject);
            if(snap) UnityEngine.Object.Destroy(snap);
        }

        // One bent scrap in the average colour of this line's leaves.
        static Mesh Scrap(Mesh plant,bool frozen)
        {
            Color tint=new Color(.3f,.4f,.2f);
            if(plant && plant.isReadable)
            {
                var sum=Vector4.zero;
                foreach(var c in plant.colors) if(c.a>.1f) sum+=new Vector4(c.r,c.g,c.b,1);
                if(sum.w>0) tint=new Color(sum.x/sum.w,sum.y/sum.w,sum.z/sum.w);
            }
            if(frozen) tint=Color.Lerp(tint,new Color32(185,221,236,255),.68f);
            tint.a=1;
            float w=frozen?.15f:.24f;
            var mesh=new Mesh{name=frozen?"Frozen pinna":"Torn leaf"};
            mesh.vertices=new Vector3[]{new(-.7f*w,.05f,-.5f),new(.6f*w,.02f,-.42f),new(-w,.10f,.02f),new(w,.07f,.06f),new(-.5f*w,.02f,.44f),new(.4f*w,-.03f,.5f)};
            mesh.triangles=new[]{0,2,1,1,2,3,2,4,3,3,4,5};
            var dark=tint*.72f;
            dark.a=1;
            mesh.colors=new[]{dark,dark,tint,tint,tint,dark};
            // Blade coordinates, range, no joints and no crown. A species of one
            // leaves the fold around a passing body out.
            mesh.SetUVs(0,new Vector4[]{new(-.7f,.05f,0,40),new(.7f,.05f,0,40),new(-.8f,.5f,0,40),new(.8f,.5f,0,40),new(-.6f,.95f,0,40),new(.6f,.95f,0,40)});
            var joint=new Vector4(0,0,.5f,1);
            mesh.SetUVs(1,new[]{joint,joint,joint,joint,joint,joint});
            mesh.SetUVs(2,new Vector4[6]);
            var crown=new Vector4(0,0,0,1.5f);
            mesh.SetUVs(3,new[]{crown,crown,crown,crown,crown,crown});
            mesh.RecalculateNormals();
            return mesh;
        }

        internal void Burst(int line,Mesh plant,double east,double north,float height,Vector3 at,float bulk,byte way,uint site,float frozenHeight=0)
        {
            bool frozen=frozenHeight>0;
            // A dense stand at speed breaks more than the eye can follow.
            budget=Mathf.Min(16,budget+18*(Time.time-last));
            last=Time.time;
            if(!shapes[line]) shapes[line]=Scrap(plant,frozen);
            float heading=way*(2*Mathf.PI/FloraTread.Headings);
            var along=new Vector3(Mathf.Sin(heading),0,Mathf.Cos(heading));
            uint h=site|1;
            float Next() { h=h*1664525u+1013904223u; return (h>>8)*(1f/16777216); }
            for(int i=Mathf.Clamp(Mathf.CeilToInt(3+5*bulk),2,8);i>0 && budget>=1;i--,budget--)
            {
                var side=new Vector3(along.z,0,-along.x)*(2*Next()-1);
                // Ice and seeds settle faster than soft tissue. A shard must
                // reach the ground before it fades, even in Lumen's weak pull.
                bool seed=Next()<.3f, heavy=seed || frozen;
                shreds[next]=new Shred{line=line,east=east+at.x+.3f*(Next()-.5f)*bulk,north=north+at.z+.3f*(Next()-.5f)*bulk,
                    floor=height+at.y+.012f,up=height+at.y+frozenHeight+(.08f+.45f*Next())*Mathf.Min(1,bulk),
                    born=Time.time,life=heavy?2.5f:5+4*Next(),
                    size=seed?.010f+.008f*Next():.035f+.075f*Next()*Mathf.Min(1.3f,.4f+bulk),drag=heavy?.5f:2.6f,
                    speed=along*(.4f+1.5f*Next())+side*(seed?1.8f:1.1f)+Vector3.up*(frozen?.5f*Next():1.1f+(seed?1.9f:1.3f)*Next()),
                    axis=new Vector3(Next()-.5f,.3f,Next()-.5f).normalized,turn=360*Next(),spin=300+500*Next()};
                next=(next+1)%Capacity;
            }
        }

        // Tiny cracks excite several inharmonic modes of ice. A single
        // short sound follows the spray, even if several fronds let go.
        static AudioClip Fracture()
        {
            const int rate=24000;
            var wave=new float[rate/3];
            var random=new System.Random(311);
            float grit=1;
            for(int i=0;i<wave.Length;i++)
            {
                float t=i/(float)rate,r=2*Mathf.PI*t;
                if(i==358 || i==901) grit=.46f;
                float noise=grit*((float)random.NextDouble()-.5f);
                grit*=.987f;
                wave[i]=(noise+.25f*Mathf.Sin(1643*r)*Mathf.Exp(-21*t)+.18f*Mathf.Sin(2621*r)*Mathf.Exp(-34*t)
                    +.12f*Mathf.Sin(4669*r)*Mathf.Exp(-57*t))*Mathf.Clamp01(i/18f);
            }
            var clip=AudioClip.Create("Wickwood ice",wave.Length,1,rate,false);
            clip.SetData(wave,0);
            return clip;
        }

        internal void Ring(Expedition game,Vector3 point,uint id)
        {
            var sky=game.weather.Surroundings;
            if(sky==null || game.Halted || AudioListener.pause || AudioListener.volume<=0 || ice && ice.isPlaying) return;
            const float radius=12;
            float distance=(game.eyes.transform.position-point).magnitude;
            float open=sky.Here.Exposure;
            float gain=.32f*game.Settings.nature*game.Passage.Gain*Hearing.Level(sky.Here.Density)*open*(1-sky.Here.Submerged);
            if(distance>=radius || gain<=0) return;
            if(!ice)
            {
                var go=new GameObject("Wickwood ice");
                go.transform.SetParent(game.weather.transform,false);
                ice=go.AddComponent<AudioSource>();
                (ice.playOnAwake,ice.spatialBlend,ice.dopplerLevel)=(false,1,0);
                ice.rolloffMode=AudioRolloffMode.Linear;
                (ice.minDistance,ice.maxDistance)=(1,radius);
                muffle=go.AddComponent<AudioLowPassFilter>();
                snap=Fracture();
            }
            ice.transform.position=point;
            ice.pitch=.89f+.03f*(id%8);
            muffle.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(sky.Cutoff(distance),open));
            ice.Strike(snap,gain);
        }

        internal void Draw(Expedition game,Quaternion inverse,double east,double north,float height,RenderParams parameters)
        {
            Count=0;
            float dt=game.Halted?0:Mathf.Min(.1f,Time.deltaTime), gravity=Orbit.GravityAt(height);
            var wind=game.weather.LocalAir.SurfaceWind;
            for(int line=0;line<shapes.Length;line++)
            {
                if(!shapes[line]) continue;
                int count=0;
                for(int i=0;i<Capacity;i++)
                {
                    ref var s=ref shreds[i];
                    if(s.life==0 || s.line!=line) continue;
                    float age=Time.time-s.born;
                    if(age>s.life) { s.life=0; continue; }
                    if(s.up>s.floor)
                    {
                        // A leaf drags hard enough to float down with the wind.
                        s.speed+=((wind*.35f-s.speed)*s.drag+Vector3.down*gravity)*dt;
                        s.east+=s.speed.x*dt;
                        s.north+=s.speed.z*dt;
                        s.up=Mathf.Max(s.floor,s.up+s.speed.y*dt);
                        s.turn+=s.spin*dt;
                    }
                    else if(s.spin!=0)
                    {
                        s.axis=Vector3.up;
                        s.spin=0;
                    }
                    float size=s.size*Mathf.Clamp01(3*(s.life-age));
                    var p=new Vector3((float)(s.east-east),s.up-height,(float)(s.north-north));
                    poses[count++]=Matrix4x4.TRS(inverse*p,inverse*Quaternion.AngleAxis(s.turn,s.axis),Vector3.one*size);
                }
                if(count==0) continue;
                Count+=count;
                if(SystemInfo.supportsInstancing) Graphics.RenderMeshInstanced(parameters,shapes[line],0,poses,count);
            }
        }
    }
}
