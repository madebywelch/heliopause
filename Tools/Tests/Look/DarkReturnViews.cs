using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Home at night from the helm: how far its lamps carry, what the ship's own
    // lamps show of the ground, and the landing as a film.
    // ffmpeg -f mjpeg -framerate 30 -i dark-return-film.txt -i minute-dark-return.wav
    public static partial class LookViews
    {
        static Color32[] Pixels(out int width)
        {
            var rt=GameViewTarget();
            var copy=RenderTexture.GetTemporary(rt.width,rt.height,0,RenderTextureFormat.ARGB32);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(rt,copy);
            var prior=RenderTexture.active;
            RenderTexture.active=copy;
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            width=image.width;
            var pixels=image.GetPixels32();
            UnityEngine.Object.Destroy(image);
            return pixels;
        }

        static float Bright(Color32 c) => .2126f*c.r+.7152f*c.g+.0722f*c.b;

        // Parts that need nothing of each other, so that they can run side by side.
        [LookView("dark-lamps")] static IEnumerator DarkLamps(Vector3 spot,Vector3 light) => DarkReturn("lamps");
        [LookView("dark-ground")] static IEnumerator DarkGround(Vector3 spot,Vector3 light) => DarkReturn("ground");
        [LookView("dark-hill")] static IEnumerator DarkHill(Vector3 spot,Vector3 light) => DarkReturn("hill");
        [LookView("dark-return")] static IEnumerator DarkLanding(Vector3 spot,Vector3 light) => DarkReturn("film");

        [LookView("radar-return")] static IEnumerator RadarLanding(Vector3 spot,Vector3 light) => DarkReturn("radar");

        static IEnumerator DarkReturn(string part)
        {
            Helmet(false);
            game.enabled=true;
            var hud=game.GetComponent<Instruments>();
            Set(hud,"ShowFps",false);
            hud.enabled=false;
            yield return Home();
            var land=LandingSite.Current;
            double radius=OceanWorld.Radius;
            double midnight=0;
            float lowest=2;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
            {
                float up=SolarSystem.Surface(OceanWorld.World,land.Latitude,land.Longitude,land.Deck,t).Direction.y;
                if(up<lowest) (lowest,midnight)=(up,t);
            }
            BinarySystem.Reset(midnight);
            var site=HomeViews.NightHome(game);
            yield return Frames(120);
            var a=site.Anchor;
            var way=new Vector2((float)(a.East-land.East),(float)(a.North-land.North));
            float heading=Mathf.Atan2(way.x,way.y)*Mathf.Rad2Deg;
            var ahead=way.normalized;
            Log($"dark {game.Hull.Name} sun {Mathf.Asin(lowest)*Mathf.Rad2Deg:F0} degrees, home {way.magnitude:F0} m from the landing place, ground {a.Level:F1} m, homes hidden above {OceanWorld.LocalRange:F0} m");
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            Set(game,"EngineOn",true);
            Set(game,"EngineSpool",1f);
            Set(game,"GearDown",true);
            var off=(HashSet<string>)Get(game.systems,"disabled");
            void Head(bool on) { if(on) off.Remove("Landing"); else off.Add("Landing"); game.systems.Apply(); }

            void Fly(double e,double n,double y,float pitch,Vector3 v)
            {
                game.Local.ManualEntry(e/radius,n/radius,y,v);
                game.StopTurn(Quaternion.Euler(pitch,heading,0));
            }
            // Back along the line of approach from the home, with the home just above the middle of the view.
            void From(float slant,float slope)
            {
                float flat=slant*Mathf.Cos(slope*Mathf.Deg2Rad);
                Fly(a.East-ahead.x*flat,a.North-ahead.y*flat,a.Level+1.5+slant*Mathf.Sin(slope*Mathf.Deg2Rad),slope+4,Vector3.zero);
            }
            IEnumerator Stay(int frames,Action pose) { for(int i=0;i<frames;i++) { pose(); yield return Frames(1); } }

            if(part=="radar")
            {
                hud.enabled=true;
                HomeViews.Feed(site,9);
                Head(true);
                bool movie=game.Hull.Name=="Swift";
                using var film=movie?File.Create(Path.Combine(Folder,"radar-film.txt")):null;
                int sent=0;
                bool free=false,blind=false;
                var past=Vector3.zero;
                void Approach(float t)
                {
                    float s=Mathf.SmoothStep(0,1,t/16), sink=Mathf.Clamp01((t-16)/6);
                    float flat=1250*(1-s), height=245*(1-s)+.5f+24*(1-sink)*(1-sink);
                    var at=new Vector3(-ahead.x*flat,height,-ahead.y*flat);
                    if(t<22)
                        Fly(land.East+at.x,land.North+at.z,land.Deck+height,12*(1-s)+6*(1-sink),
                            t==0?Vector3.zero:(at-past)*30);
                    else if(!free) { free=true; Set(game,"EngineOn",false); }
                    past=at;
                    // One pulse on the way in and one for the last hundred metres.
                    if(sent==0 && t>=5 || sent==1 && flat<100)
                    {
                        sent++;
                        game.avionics.Pulse();
                        Log($"radar pulse {sent} at {t:F1} s, {flat:F0} m out, {height:F0} m up, seen={game.avionics.GroundSeen}");
                    }
                    if(game.avionics.Ground.Blind!=blind)
                    {
                        blind=!blind;
                        Log($"radar by itself={blind} at {t:F1} s, sight {game.avionics.Ground.Sight:F0} m");
                    }
                }
                yield return Stay(120,()=>Approach(0));
                if(movie) yield return Minute("radar",24,t=> { film.Write(Jpeg()); Approach(t); });
                else for(int f=0;f<720;f++)
                {
                    Approach(f/30f);
                    yield return Frames(1);
                    if(f==350) Save("radar-approach");
                }
                Log($"radar landed {game.Hull.Name} active={game.Local.Active} seated={game.Local.Seated} hull {game.damage.Integrity:F0}");
                yield break;
            }

            if(part=="lamps")
            {
            // The same places with and without current. Only the lamps differ.
            var places=new (float slant,float slope)[]
            {
                (150,12),(300,12),(600,12),(1000,12),(1500,12),(1900,12),(2200,12),(3000,12),
                (400,40),(700,40),(900,40),(1050,40),(1500,40),(3000,40),(300,86),(600,86),(700,86),(1500,86)
            };
            var lit=new Color32[places.Length][];
            Head(false);
            foreach(bool fed in new[]{true,false})
            {
                HomeViews.Feed(site,fed?9:0);
                yield return Stay(100,()=>From(150,12));
                Log($"dark home fed={fed} dark={site.Power.Dark}");
                for(int k=0;k<places.Length;k++)
                {
                    var (slant,slope)=places[k];
                    yield return Stay(40,()=>From(slant,slope));
                    var at=game.eyes.WorldToScreenPoint(HomeViews.Spot(site,new Vector3(4.5f,1.5f,1.5f)));
                    var now=Pixels(out int width);
                    if(k is 0 or 3 or 5 or 7 || slope==40) Save($"dark-{(fed?"lit":"unlit")}-{slope:F0}-{slant:F0}");
                    if(fed) { lit[k]=now; continue; }
                    int reach=Mathf.Max(16,(int)(9000/slant)), seen=0, high=now.Length/width;
                    float most=0, peak=0, round=0;
                    int n=0;
                    for(int y=(int)at.y-reach;y<=at.y+reach;y++) for(int x=(int)at.x-reach;x<=at.x+reach;x++)
                    {
                        if(x<0 || y<0 || x>=width || y>=high) continue;
                        float b=Bright(lit[k][y*width+x]), d=Bright(now[y*width+x]);
                        most=Mathf.Max(most,b-d); peak=Mathf.Max(peak,b); round+=d; n++;
                        if(b-d>10) seen++;
                    }
                    Log($"dark lamps {game.Hull.Name} slope {slope:F0} slant {slant:F0} height {game.Local.Position.y-a.Level:F0} flat {slant*Mathf.Cos(slope*Mathf.Deg2Rad):F0} drawn={game.Home.Of(site).Distance<HomeField.Far} pixels {seen} most +{most:F0} peak {peak:F0} ground {(n>0?round/n:-1):F1} at {at.x:F0},{at.y:F0}");
                }
            }

            yield break;
            }

            if(part=="ground")
            {
            // What the head lamps add to the pilot's view and to the ground right below.
            foreach(float height in new[]{200f,120,80,60,45,30,20,12,6})
            {
                void Over() => Fly(land.East,land.North,land.Deck+height,0,Vector3.zero);
                Color32[] dark=null, under=null;
                foreach(bool on in new[]{false,true})
                {
                    Head(on);
                    yield return Stay(35,Over);
                    var pilot=Pixels(out int width);
                    if(on && height is 120 or 60 or 30 or 12) Save($"dark-ground-{height:F0}");
                    var eye=game.eyes.transform;
                    var home=(eye.localPosition,eye.localRotation,game.eyes.fieldOfView);
                    var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
                    game.enabled=false;
                    eye.SetPositionAndRotation(down*3.2f,Quaternion.LookRotation(down,Vector3.forward));
                    game.eyes.fieldOfView=40;
                    yield return Frames(20);
                    var belly=Pixels(out _);
                    (eye.localPosition,eye.localRotation,game.eyes.fieldOfView)=home;
                    game.enabled=true;
                    if(!on) { (dark,under)=(pilot,belly); continue; }
                    int gained=0;
                    double before=0, after=0;
                    for(int i=0;i<pilot.Length;i++) if(Bright(pilot[i])-Bright(dark[i])>8) gained++;
                    for(int i=0;i<belly.Length;i++) { before+=Bright(under[i]); after+=Bright(belly[i]); }
                    Log($"dark ground {game.Hull.Name} height {height:F0}: {100f*gained/pilot.Length:F1} percent of the pilot's view gains light, right below {before/belly.Length:F1} to {after/belly.Length:F1} of 255");
                }
            }

            // The mark: from high up, near, and without choosing the home first.
            hud.enabled=true;
            yield return Stay(60,()=>From(1500,12));
            Save("dark-mark-none");
            int index=game.Map.AddPlace(OceanWorld.World,a.East/radius,a.North/radius,"First Light",PlaceKind.Home);
            game.Map.Follow(game,OceanWorld.World,index);
            HomeViews.Feed(site,9);
            foreach(float slant in new[]{60000f,12000,3000,1500})
            {
                yield return Stay(75,()=>From(slant,40));
                bool marked=hud.SurfacePin(out var pin);
                Log($"dark mark at {slant:F0} m: {marked} {(marked?Vector3.Distance(pin,game.eyes.transform.position):0):F0} m");
                Save($"dark-mark-{slant:F0}");
            }

            yield break;
            }

            if(part=="film")
            {
            hud.enabled=true;
            game.Map.Follow(game,OceanWorld.World,game.Map.AddPlace(OceanWorld.World,a.East/radius,a.North/radius,"First Light",PlaceKind.Home));
            // Down to the landing place, by hand for the last half metre.
            File.Delete(Path.Combine(Folder,"dark-return-film.txt"));
            using var film=new FileStream(Path.Combine(Folder,"dark-return-film.txt"),FileMode.Create);
            string said="";
            var past=new Vector3(0,0,0);
            float last=0;
            bool free=false;
            yield return Stay(60,()=>From(1900,13));
            yield return Minute("dark-return",36,t=>
            {
                film.Write(Jpeg());
                float s=Mathf.SmoothStep(0,1,t/18), sink=Mathf.Clamp01((t-18)/14);
                float flat=Mathf.Lerp(1850,0,s), height=t<18?Mathf.Lerp(430,45,s):Mathf.Lerp(45,.5f,1-(1-sink)*(1-sink));
                var at=new Vector3(-ahead.x*flat,height,-ahead.y*flat);
                if(!free && t<32)
                {
                    var v=t>last?(at-past)/(t-last):Vector3.zero;
                    Fly(land.East+at.x,land.North+at.z,land.Deck+height,t<18?7*(1-s):0,v);
                    (past,last)=(at,t);
                }
                else if(!free) { free=true; Set(game,"EngineOn",false); }
                string now=$"{game.Message}|{game.Warning.Seconds:F0}|{game.Warning.Water}";
                if(now==said) return;
                said=now;
                Log($"dark film {t:F1} s height {height:F0} says {now}");
            });
            Log($"dark landed active={game.Local.Active} seated={game.Local.Seated} hull {game.damage.Integrity:F0}");

            yield break;
            }

            // High ground: does a home that stands there show at all?
            hud.enabled=false;
            double hillEast=0, hillNorth=0;
            float hill=0;
            for(int r=1;r<900 && hill==0;r++) for(int k=0;k<16 && hill==0;k++)
            {
                double e=land.East+r*200*Math.Cos(k*Math.PI/8), n=land.North+r*200*Math.Sin(k*Math.PI/8);
                if(OceanWorld.Height(e,n)<900 || !OceanWorld.TryLand(e,n,out float y,out var normal) || normal.y<.992f) continue;
                (hillEast,hillNorth,hill)=(e,n,y);
            }
            Log($"dark hill {hillEast:F0},{hillNorth:F0} height {hill:F0}");
            if(hill==0) yield break;
            Set(game,"EngineOn",true);
            void Above() => Fly(hillEast,hillNorth,hill+25,0,Vector3.zero);
            yield return Stay(240,Above);
            site=HomeViews.NightHome(game);
            yield return Stay(120,Above);
            var home2=game.Home.Of(site);
            Log($"dark hill home at {site.Anchor.Level:F0} m: distance {home2.Distance:F0}, solid {home2.Awake}, ship {game.Altitude:F0} m above the sea and {game.OverGround:F0} over the ground");
            var target=HomeViews.Spot(site,new Vector3(4.5f,1.5f,1.5f));
            var rise=Quaternion.Inverse(game.Rotation)*Vector3.up;
            yield return Still("dark-hill",target+rise*9+Vector3.ProjectOnPlane(-target,rise).normalized*24,target,rise,50);

            // A tripod and a fuel cell set down on the same hill, by day.
            double toolEast=hillEast+18, toolNorth=hillNorth;
            if(!OceanWorld.TryFloor(toolEast,toolNorth,out float toolFloor) || !OceanWorld.TryFloor(toolEast+1.5,toolNorth,out float cellFloor))
                throw new InvalidOperationException("No floor for the tools on the hill");
            game.Cutter.Deploy(new Perch { World=OceanWorld.World, Radius=radius, East=toolEast, North=toolNorth, Level=toolFloor, Pose=Quaternion.identity });
            var cells=game.Cells.Ledger;
            if(cells.All.Count==0) cells.Issue(game.FreightPeer);
            var cell=cells.All[0];
            if(!cells.Take(cell.Id,cell.Revision,game.FreightPeer) || !cells.SetDown(cell.Id,cell.Revision,game.FreightPeer,new FuelCell {
                Place=CellPlace.Ground, World=OceanWorld.World, East=toolEast+1.5, North=toolNorth, Position=new(0,cellFloor+.0762f,0), Rotation=Quaternion.identity }))
                throw new InvalidOperationException("The fuel cell was not set down on the hill");
            BinarySystem.Reset(midnight+SolarSystem.Period*.5);
            yield return Stay(120,Above);
            bool tool=game.Cutter.Tripod.Site.Locate(game,out var toolAt), power=game.Cells.Locate(cells.Find(cell.Id),out var cellAt);
            Log($"dark hill tools at {toolFloor:F0} m: tripod {tool}, fuel cell {power}, ship {game.Altitude:F0} m above the sea and {game.OverGround:F0} over the ground");
            if(game.Altitude<=OceanWorld.LocalRange || !tool || !power) throw new InvalidOperationException("Things set down on a high hill are not drawn");
            rise=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var between=(toolAt.position+cellAt.position)*.5f+rise*.5f;
            yield return Still("dark-hill-tools",between+Quaternion.Inverse(game.Rotation)*new Vector3(1.5f,1.1f,-4),between,rise,45);
        }
    }
}
