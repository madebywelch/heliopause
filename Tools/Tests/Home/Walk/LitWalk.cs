using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Heliopause
{
    internal sealed partial class HomeField
    {
        internal (int id,int casts,int fills) LitPool()
        {
            int casts=0, fills=0;
            foreach(var g in casting) if(g?.Light && g.Light.intensity>0) casts++;
            foreach(var g in filling) if(g?.Light && g.Light.intensity>0) fills++;
            return (nearest.Count==0?-1:nearest[0].Id,casts,fills);
        }

        internal void MeasureHome(HomeSite site)
        {
            var rooms=new List<HomeShape.Room>();
            var cells=new Dictionary<ushort,HomeShape.Room>();
            var v=Of(site);
            var bank=new HomePower();
            bank.Follow(site);
            bank.Set(1,true,HomePower.Battery);
            double Cost(int n,Action work)
            {
                work();
                long start=Stopwatch.GetTimestamp();
                for(int i=0;i<n;i++) work();
                return (Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency/n;
            }
            double room=Cost(32,()=>HomeShape.Rooms(site.Parts,rooms,cells));
            double power=Cost(512,()=>{
                site.Power.Gather(site,v.Sky,out double sun,out double wind);
                bank.Step(1.0/60,sun,wind,Loads(v));
            });
            Debug.Log($"LIT {site.Parts.Count} rooms={rooms.Count} rooms_ms={room:F4} gather_load_step_ms={power:F4} lights_kW={site.Power.Now.Lights:F3}");
        }
    }

    public sealed partial class TwoPilots
    {
        void BuildHall(int parts,int fittings)
        {
            int width=parts==512?15:30, start=16-width/2;
            var anchor=Plot(0);
            anchor.Level+=12; // Keep terrain out of both synthetic halls.
            var site=Land.Create(anchor,host);
            site.Revision=1;
            void Add(int x,int z,int y,int slot,HomeKind kind)
            {
                ushort key=HomeShape.Key(start+x,start+z,2+y,slot);
                site.Parts.Add(key,new HomePart(key,kind));
            }
            for(int x=0;x<width;x++)
            {
                Add(x,0,0,2,HomeKind.Wall);
                Add(x,width,0,2,HomeKind.Wall);
                Add(0,x,0,1,HomeKind.Wall);
                Add(width,x,0,1,HomeKind.Wall);
                for(int z=0;z<width;z++)
                {
                    Add(x,z,0,0,HomeKind.Deck);
                    Add(x,z,1,0,HomeKind.Roof);
                }
            }
            for(int i=0;site.Parts.Count<parts;i++) Add(i%width,i/width,1,1,HomeKind.Wall);
            int across=parts==512?12:32;
            for(ushort id=1;id<=fittings;id++)
            {
                bool battery=id==1;
                int i=id-2;
                var f=new HomeFitting { Id=id,Kind=battery?HomeKind.Battery:HomeKind.Lamp,
                    Mount=battery?HomeMount.Floor:HomeMount.Ceiling, State=(byte)(battery?0:HomeFitting.On) };
                float Axis(int j)=>(start-16+(j+.5f)*width/across-.5f)*3;
                f.Set(battery?new Vector3(-18,0,-18):new Vector3(Axis(i%across),2.75f,Axis(i/across)),0);
                site.Fittings.Add(id,f);
            }
            Land.Adopt(site,game.Home);
            site.Power.Set(1,true,HomePower.Battery);
        }

        IEnumerator LitWalk()
        {
            int parts=int.Parse(Environment.GetEnvironmentVariable("LIT_PARTS"));
            int fittings=parts==512?128:1000;
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>crew.Pilots?.Length==2 && Find(host)?.Frame.Landed==true && Find(guest)?.Frame.Landed==true && !game.Boarding,240);
            if(IsHost) BuildHall(parts,fittings);
            yield return Wait("lit hall replicated",()=>Land.Sites.Any(s=>s.Parts.Count==parts && s.Fittings.Count==fittings && s.Rooms.Count==1),120);
            var site=Land.Sites.Single(s=>s.Parts.Count==parts);
            StandBy(site.Anchor,new Vector3(IsHost?0:3,.08f,-10));
            yield return Sync("inside",120);
            if(IsHost)
            {
                Verify(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Metal,"Metal host");
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                Debug.Log($"LIT {SystemInfo.graphicsDeviceName} {Screen.width}x{Screen.height}");
                foreach(bool near in new[]{true,false})
                {
                    var samples=new double[360];
                    var lamps=new HashSet<int>();
                    int dark=0, empty=0, lit=0;
                    double before=0;
                    for(int i=-120;i<samples.Length;i++)
                    {
                        float z=-12+Math.Max(0,i)/15f;
                        game.Home.Locate(site,out var at,out var turn);
                        Place(at+turn*new Vector3(0,near ? .08f : 24,near?z:z-175));
                        LookAt(at+turn*new Vector3(0,1.5f,near?z+6:0));
                        yield return null;
                        double end=now;
                        if(i>=0)
                        {
                            samples[i]=(end-before)*1000;
                            var pool=game.Home.LitPool();
                            if(pool.id>=0) lamps.Add(pool.id);
                            if(pool.casts==0) dark++;
                            if(pool.fills==0) empty++;
                            if(site.Power.Dark) throw new InvalidOperationException("battery depleted");
                            if(pool.casts+pool.fills>0) lit++;
                        }
                        before=end;
                    }
                    Array.Sort(samples);
                    Debug.Log($"LIT {parts} near={near} ms median={samples[180]:F2} p95={samples[341]:F2} p99={samples[356]:F2} max={samples[359]:F2} over50={samples.Count(x=>x>50)} nearest_ids={lamps.Count} no_cast={dark} no_fill={empty} lit={lit} fps_cap={Application.targetFrameRate}");
                    Verify(near?dark==0 && empty==0 && lamps.Count>1:lit==0,"light pools follow distance");
                    if(near) game.Home.MeasureHome(site);
                }
            }
            yield return Sync("walked",300);
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
