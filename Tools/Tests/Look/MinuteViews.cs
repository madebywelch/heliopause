using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Lives through typical minutes and through the moments of the score, writes down
    // thirty times a second which recordings sound and how loud, and keeps the mix.
    // HELIOPAUSE_LOOK_VIEWS=minutes/parked.grass picks them. Nobody can hear in a test,
    // so this says how many sound, for how long and when the first note comes.
    public static partial class LookViews
    {
        static readonly List<short> tape=new();
        static readonly StringBuilder ticks=new();
        static readonly Dictionary<AudioSource,(AudioClip clip,int at)> was=new();

        static float Fall(AudioSource v)
        {
            float metres=Vector3.Distance(v.transform.position,game.eyes.transform.position), near=Mathf.Max(.01f,v.minDistance);
            float far=v.rolloffMode==AudioRolloffMode.Logarithmic ? near/Mathf.Max(near,metres) :
                1-Mathf.InverseLerp(near,Mathf.Max(near+.01f,v.maxDistance),metres);
            if(v.rolloffMode==AudioRolloffMode.Custom) far*=far;
            return Mathf.Lerp(1,far,v.spatialBlend);
        }

        static IEnumerator Safe(string label,IEnumerator run)
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(run);
            while(stack.Count>0)
            {
                object next=null;
                bool more;
                try { more=stack.Peek().MoveNext(); if(more) next=stack.Peek().Current; }
                catch(Exception e) { Debug.LogWarning($"LOOK minute {label} BROKE {e}"); Press(); yield break; }
                if(!more) { stack.Pop(); continue; }
                if(next is IEnumerator inner) { stack.Push(inner); continue; }
                yield return next;
            }
        }

        static IEnumerator Minute(string label,float seconds=60,Action<float> hands=null)
        {
            tape.Clear(); ticks.Clear(); was.Clear();
            float master=AudioListener.volume;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("no audio renderer");
            AudioListener.volume=game.Settings.volume;
            var sources=UnityEngine.Object.FindObjectsByType<AudioSource>();
            var ci=System.Globalization.CultureInfo.InvariantCulture;
            int frames=(int)(seconds*30), pictured=0;
            var director=typeof(VesselAudio).GetField("director",Instance).GetValue(game.sounds) as MusicDirector;
            var last=MusicDirector.Mood.None;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int f=0;f<frames;f++)
            {
                hands?.Invoke(f/30f);
                yield return Frames(1);
                if(f%30==0) sources=UnityEngine.Object.FindObjectsByType<AudioSource>();
                int n=AudioRenderer.GetSampleCountForCaptureFrame();
                using(var buffer=new NativeArray<float>(2*n,Allocator.Temp))
                    if(n>0 && AudioRenderer.Render(buffer)) foreach(float s in buffer) tape.Add((short)Mathf.Clamp(s*32767,-32768,32767));
                ticks.Append((f/30f).ToString("F2",ci)).Append(';').Append(game.InOrbit?'O':'-').Append(game.EngineOn?'E':'-').Append(game.Outside?'X':'-').Append(game.Route.Active?'W':'-').Append(' ').Append(director.Asked).Append(' ').Append(director.Playing).Append(' ').Append(director.Others.ToString("F2",ci)).Append(';').Append(game.Altitude.ToString("F0",ci)).Append(';');
                foreach(var v in sources)
                {
                    if(!v || !v.clip || !v.isPlaying) continue;
                    float level=v.mute?0:v.volume*Fall(v);
                    bool fresh=!was.TryGetValue(v,out var before) || before.clip!=v.clip || !v.loop && v.timeSamples<before.at;
                    was[v]=(v.clip,v.timeSamples);
                    if(level<.0005f) continue;
                    ticks.Append(v.clip.name).Append('@').Append(v.gameObject.name.Replace(' ','_')).Append(':').Append(level.ToString("F4",ci)).Append(v.loop?":L":fresh?":S":":-").Append('|');
                }
                foreach(var shot in OneShots.Recent)
                    if(shot.source && shot.clip && Time.unscaledTime<shot.until)
                        ticks.Append(shot.clip.name).Append("@shot:").Append((shot.gain*shot.source.volume*Fall(shot.source)).ToString("F4",ci)).Append(":-|");
                ticks.Append('\n');
                // The picture that belongs to the first bars of a piece.
                if(director.Playing!=last)
                {
                    last=director.Playing;
                    pictured=last==MusicDirector.Mood.None ? 0 : f+45;
                    Debug.Log(FormattableString.Invariant($"LOOK minute {label} at {f/30f:F1} s: {last}"));
                }
                if(pictured>0 && f==pictured) Save("minute-"+label+"-"+last);
            }
            Press();
            AudioListener.volume=master;
            AudioRenderer.Stop();
            File.WriteAllText(Path.Combine(Folder,"minute-"+label+".txt"),ticks.ToString());
            int rate=AudioSettings.outputSampleRate, bytes=tape.Count*2;
            using(var file=new BinaryWriter(File.Create(Path.Combine(Folder,"minute-"+label+".wav"))))
            {
                file.Write(Encoding.ASCII.GetBytes("RIFF")); file.Write(36+bytes); file.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                file.Write(16); file.Write((short)1); file.Write((short)2); file.Write(rate); file.Write(rate*4); file.Write((short)4); file.Write((short)16);
                file.Write(Encoding.ASCII.GetBytes("data")); file.Write(bytes);
                foreach(short s in tape) file.Write(s);
            }
            Save("minute-"+label);
            var air=game.weather.LocalAir;
            Debug.Log(FormattableString.Invariant($"LOOK minute {label} done in {clock.Elapsed.TotalSeconds:F0} s, orbit {game.InOrbit} engine {game.EngineOn} outside {game.Outside} seat {game.Seat} height {game.Altitude:F0} wind {air.Wind.magnitude:F1} rain {air.Rain:F2} storm {air.Storm:F2} hull {game.damage.Integrity:F0} indoors {game.Passage.Indoors} world {OceanWorld.World}"));
        }

        static void SitMinute(Expedition.Station s) => typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{s});

        static IEnumerator Home()
        {
            Press();
            if(game.EngineOn) game.HelmAction("Engine");
            game.damage.Service();
            // Every world is known here, or the first step of a walk would bring its music.
            game.Walked=~0;
            Set("InOrbit",false);
            game.Local.Park(LandingSite.Current);
            game.StopTurn(LandingSite.Current.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            SitMinute(Expedition.Station.Walking);
            yield return Frames(150);
            Fresh();
        }

        // No minute owes its silence to the one before. The score starts anew.
        static void Fresh()
        {
            var director=typeof(VesselAudio).GetField("director",Instance);
            (director.GetValue(game.sounds) as MusicDirector)?.Stop();
            director.SetValue(game.sounds,null);
        }

        static Action<float> Stroll(float from) => t=> { Face(from+t*9+25*Mathf.Sin(t*.7f),4); Press(Key.W); };

        static bool Coastal(out double east,out double north)
        {
            for(float r=60;r<9000;r+=40)
                for(int i=0;i<24;i++)
                {
                    double x=game.Latitude*OceanWorld.Radius+r*Math.Cos(i*Math.PI/12), z=game.SurfaceAngle*OceanWorld.Radius+r*Math.Sin(i*Math.PI/12);
                    float y=OceanWorld.ChartHeight(x,z);
                    if(y is <.4f or >4) continue;
                    for(int k=0;k<8;k++)
                        if(OceanWorld.ChartHeight(x+16*Math.Cos(k*Math.PI/4),z+16*Math.Sin(k*Math.PI/4))<-1.4f) { (east,north)=(x,z); return true; }
                }
            (east,north)=(0,0);
            return false;
        }

        static IEnumerator Minutes()
        {
            var asked=(Only+"/").Split('/')[1].Split('.');
            bool Pick(string s) => asked[0].Length==0 || Array.IndexOf(asked,s)>=0;
            Helmet(false);
            game.Settings=new FlightSettings();
            LandingSite home=LandingSite.Current;
            yield return Frames(60);
            Debug.Log($"LOOK minutes ship {Fleet.Active} music {game.Settings.music} volume {game.Settings.volume} air top {Squall.AtmosphereTop:F0}");
            if(Pick("parked")) yield return Safe("parked",Parked());
            if(Pick("grass")) yield return Safe("grass",Grass());
            if(Pick("forest")) yield return Safe("forest",Forest());
            if(Pick("trike")) yield return Safe("trike",OnTrike());
            if(Pick("home")) yield return Safe("home",AtHome());
            if(Pick("mine")) yield return Safe("mine",Mine());
            if(Pick("storm")) yield return Safe("storm",InStorm());
            if(Pick("terrain")) yield return Safe("terrain",TowardsTheGround());
            if(Pick("wreck")) yield return Safe("wreck",InWreck());
            if(Pick("beach")) yield return Safe("beach",Beach());
            if(Pick("flight")) yield return Safe("flight",InFlight());
            if(Pick("orbit")) yield return Safe("orbit",IntoOrbit());
            if(Pick("entry")) yield return Safe("entry",Entering());
            if(Array.IndexOf(asked,"drift")>=0) yield return Safe("drift",SwiftDrift());
            if(Pick("walk")) yield return Safe("walk",Spacewalking());
            if(Pick("landfall")) yield return Safe("landfall",FirstStep());
            if(Pick("front")) yield return Safe("front",AFront());
            if(Pick("night")) yield return Safe("night",LookingUp());
            if(Pick("summit")) yield return Safe("summit",OnTop());
            if(Pick("dawn")) yield return Safe("dawn",FirstLight());
            if(Pick("warp")) yield return Safe("warp",Crossing());
            if(Pick("crash")) yield return Safe("crash",Crashing());
            if(Pick("answers")) yield return Safe("answers",Hands());
            if(Pick("air")) yield return Safe("air",LastAir());
            if(Pick("sliders")) yield return Safe("sliders",Sliders());
            if(Pick("fans")) yield return Safe("fans",PastTheFans());
            if(Pick("cinder")) yield return Safe("cinder",OnCinder());
            // Not in a run of everything: five minutes take long.
            if(Array.IndexOf(asked,"long")>=0) yield return Safe("long",InFlight("long",300));
            if(Pick("earth")) yield return Safe("earth",MovingEarth());
            if(Pick("tripod")) yield return Safe("tripod",AtTheTripod());
            if(Pick("foam")) yield return Safe("foam",Foaming());
            if(Pick("wash")) yield return Safe("wash",InWashroom());
            if(Pick("legs")) yield return Safe("legs",OnHerLegs());
            if(Pick("plates") && game.Hull.Plan==null) yield return Safe("plates",AtThePlates());
        }

        static IEnumerator Parked() { yield return Home(); SitMinute(Expedition.Station.Helm); yield return Frames(300); yield return Minute("parked"); }
        static IEnumerator Grass() { yield return Home(); Place(new(14,0,-24),0); yield return Frames(60); yield return Minute("grass",60,Stroll(0)); }

        static IEnumerator Forest()
        {
            yield return Home();
            var flora=game.weather.GetComponent<FloraField>();
            var stands=new Stand[160];
            int n=flora.Listen(game.eyes.transform.position,130,stands), best=0, most=-1;
            for(int i=0;i<n;i++)
            {
                int near=0;
                for(int j=0;j<n;j++) if((stands[i].Crown-stands[j].Crown).magnitude<30) near++;
                if(near>most) (most,best)=(near,i);
            }
            Debug.Log($"LOOK minute forest {n} trees, {most} within 30 m");
            if(n==0) yield break;
            var at=stands[best].Crown;
            Place(new Vector3(at.x+3,0,at.z),0);
            yield return Frames(60);
            yield return Minute("forest",60,Stroll(90));
        }

        static IEnumerator OnTrike()
        {
            yield return Home();
            var root=game.Trike.Root;
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=root.position-root.right*1.2f;
            var eye=game.transform.position+Vector3.up*1.6f;
            if(game.Trike.Servicing) game.Trike.ToggleService();
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(root.position+Vector3.up*.6f-eye));
            Physics.SyncTransforms();
            game.Mount(game.Trike);
            yield return Frames(40);
            if(!game.Trike.Riding) throw new InvalidOperationException("not mounted, "+game.Prompt+" "+game.Seat);
            Call(game.Trike,"TogglePower");
            Stand(Ground(new Vector3(30,0,-40))+Vector3.up*.1f,0);
            yield return Frames(30);
            yield return Minute("trike",60,t=>Press(t%9<6?new[]{Key.W}:t%9<7.5f?new[]{Key.W,Key.A}:new Key[0]));
            Press(Key.Space); yield return Frames(60);
            yield return Tap(Key.F);
            if(game.Trike.Riding) throw new InvalidOperationException("Could not dismount: "+game.Message);
        }

        static IEnumerator AtHome()
        {
            yield return Home();
            var site=HomeViews.Cabin(game);
            yield return Frames(90);
            game.Home.Locate(site,out var at,out var turn);
            Stand(at+turn*new Vector3(1,.05f,.5f),0,0);
            yield return Frames(90);
            yield return Minute("home",60,t=> { Face(t*12,4); Press(t%12<1.2f?new[]{Key.W}:new Key[0]); });
        }

        static IEnumerator Mine()
        {
            yield return Home();
            GroundWrecks.game=game;
            double x=game.Latitude*OceanWorld.Radius+38, z=game.SurfaceAngle*OceanWorld.Radius-30;
            float turf=OceanWorld.IntactHeight(x,z);
            for(int i=0;i<14;i++) { GroundWrecks.Dig(x,turf-4.6,z+2.0*(i-7),1.9f,new(0,0,2f),true); if(i%4==3) yield return null; }
            for(int i=0;i<900;i++) { yield return null; if(i>30 && DugGround.Idle) break; }
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-game.Latitude*OceanWorld.Radius),(float)(turf-5.6-game.Local.Position.y),(float)(z-game.SurfaceAngle*OceanWorld.Radius));
            motor.enabled=true;
            Physics.SyncTransforms();
            yield return Frames(60);
            yield return Minute("mine",60,t=> { Face(t%30<15?0:180,20); Press(t%5<2?new[]{Key.W}:t%5<2.1f||t%5>3&&t%5<3.1f?new[]{Key.G}:new Key[0]); });
        }

        // The tripod over a real vein, three seconds each of soil, rock and ore, then the
        // plug pulled. First from beside it, then with a second one from the helm.
        static IEnumerator AtTheTripod()
        {
            yield return Home();
            var near=new List<Lode>();
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            Strata.Near(OceanWorld.World,east,north,4000,near);
            // Landed beside it, or the cable will not go into her port.
            LandingSite berth=default;
            // A vein is a tilted sheet, so the second hole goes where that one is deep enough in it.
            float apart=0;
            bool Beside(Lode v)
            {
                foreach(float z in new[]{3,-3,2.4f,-2.4f,1.8f,-1.8f,1.2f,-1.2f})
                    if(v.Holds(new Unity.Mathematics.float3(0,OceanWorld.IntactHeight(v.x,v.z+z)-31-v.y,z),31) &&
                       v.Holds(new Unity.Mathematics.float3(0,OceanWorld.IntactHeight(v.x,v.z+z)-33-v.y,z),33)) { apart=z; return true; }
                return false;
            }
            int found=near.FindIndex(v=>Smelt.Uses(v.ore) && OceanWorld.IntactHeight(v.x,v.z) is var y && y>=3 && Math.Abs(OceanWorld.IntactHeight(v.x,v.z+3.5)-y)<.4f && v.Holds(new Unity.Mathematics.float3(0,y-31-v.y,0),31) &&
                Beside(v) &&
                LandingSite.Survey(OceanWorld.World,(int)v.x-22,(int)v.z,OceanWorld.IntactHeight(v.x-22,v.z),out berth,out _));
            if(found<0) throw new InvalidOperationException("no vein");
            var vein=near[found];
            game.Local.Park(berth);
            game.StopTurn(Quaternion.identity);
            yield return Frames(400);
            (east,north)=(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            game.Pack.Store.Slots[Inventory.BeltSize-1]=ItemStack.Of(Inventory.Tool.Tripod);
            game.Pack.Store.Slots[Inventory.BeltSize-1].Charge=ItemStack.DrillMl;
            GroundTripod Put(double z)
            {
                var site=new Perch { World=OceanWorld.World, East=vein.x, North=z, Level=OceanWorld.IntactHeight(vein.x,z), Radius=OceanWorld.Radius, Pose=Quaternion.identity };
                var drill=new GroundTripod(game,site);
                if(!game.Manifest.Box(game.FreightPeer)) throw new InvalidOperationException("no box");
                var box=game.Manifest.CarriedBy(game.FreightPeer);
                var spot=site;
                spot.North+=GroundKit.BoxSpot.z;
                spot.Level=OceanWorld.IntactHeight(spot.East,spot.North)+LeftCases.Stoop;
                if(!drill.Align(ref spot)) throw new InvalidOperationException($"box alignment, ground {spot.Level-site.Level:F2} m off");
                game.Manifest.Drop(box,spot);
                return drill;
            }
            GroundTripod first=Put(vein.z), second=Put(vein.z+apart);
            Place(new Vector3((float)(vein.x-east)-2.5f,0,(float)(vein.z-north)),90);
            yield return Frames(90);
            var held=typeof(GroundTool).GetProperty("Tripod",Instance);
            void Skip(GroundBore bore,int metres)
            {
                typeof(GroundBore).GetProperty("Depth",Instance).SetValue(bore,metres);
                typeof(GroundBore).GetProperty("Rods",Instance).SetValue(bore,metres);
            }
            void Plug(GroundTripod drill)
            {
                drill.Cable();
                if(!drill.Connected) throw new InvalidOperationException("not plugged in, "+game.Message);
            }
            held.SetValue(game.Cutter,first);
            Plug(first);
            float step=0;
            int leg=-1;
            bool seated=false;
            yield return Minute("tripod",36,t=>
            {
                if(t>=18 && !seated)
                {
                    seated=true;
                    SitMinute(Expedition.Station.Helm);
                    held.SetValue(game.Cutter,second);
                    Plug(second);
                }
                var drill=seated?second:first;
                float at=seated?t-18:t;
                int now=Mathf.Min(3,(int)(at/5));
                if(now!=leg)
                {
                    leg=now;
                    if(now is 1 or 2) Skip(drill.Bore,now==1?12:30);
                    if(now==3) drill.Cable();
                }
                drill.Bore.AddRod();
                step+=1/30f;
                if(step>=WellState.Step)
                {
                    step-=WellState.Step;
                    Debug.Log(FormattableString.Invariant($"LOOK tripod {t:F2} {(seated?"helm":"beside")} {drill.Status} {drill.Bore.Contact} {drill.Bore.Depth}+{drill.Bore.Feed:F2} {drill.OilMl:F1} mL {game.Power.ServiceBudget:F2} kWh {drill.Bore.Trouble}"));
                }
            });
            held.SetValue(game.Cutter,null);
            first.Dispose();
            second.Dispose();
        }

        static IEnumerator InStorm()
        {
            yield return Home();
            Place(new(14,0,-24),0);
            game.weather.DebugPanel.Set(game,WeatherPreset.Squall);
            for(int i=0;i<1800 && game.weather.LocalAir.Rain<.5f;i++) yield return Frames(1);
            yield return Minute("storm",60,Stroll(0));
        }

        // Down through a squall with the drive on until the ship calls, then up again. No
        // score, so what steps back does so for the call alone.
        static IEnumerator TowardsTheGround()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            game.weather.DebugPanel.Set(game,WeatherPreset.Squall);
            for(int i=0;i<1800 && (i<200 || game.weather.LocalAir.Rain<.5f);i++) yield return Frames(1);
            float music=game.Settings.music;
            game.Settings.music=0;
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+420,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return Frames(60);
            int calls=game.Warning.Calls;
            float called=-1;
            float ground=game.Local.Position.y-420, drop=4, from=110;
            yield return Minute("terrain",22,t=>
            {
                // The helm alone never lets her sink fast enough to be warned, so she is
                // thrown at the ground, each time from lower, until she calls.
                if(called<0 && t>=drop && from>20)
                {
                    game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,ground+from,new Vector3(0,-70,10));
                    (drop,from)=(t+.6f,from-20);
                }
                if(called<0 && game.Warning.Calls>calls)
                {
                    called=t;
                    Debug.Log(FormattableString.Invariant($"LOOK minute terrain called {game.Warning.Text} at {t:F2} s"));
                }
                Press(t<4 ? new Key[0] : called<0 || t<called+.6f ? new[]{Key.C} : new[]{Key.Space});
            });
            game.Settings.music=music;
        }

        static IEnumerator InWreck()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Blast(new Blow("belly",new(1.2f,-1.31f,1.6f),new(-.12f,1,0),new(0,-.7f,.7f),default,default),50);
            Blast(new Blow("flank",new(4.34f,1.05f,-1.2f),new(-1,0,0),new(.6f,0,.8f),default,default),50);
            yield return Frames(60);
            Debug.Log($"LOOK minute wreck {Readout()}");
            yield return Minute("wreck",150);
        }

        static IEnumerator Beach()
        {
            yield return Home();
            if(!Coastal(out double east,out double north)) throw new InvalidOperationException("no coast");
            game.Local.ManualEntry((east-60)/OceanWorld.Radius,north/OceanWorld.Radius,Mathf.Max(0,OceanWorld.ChartHeight(east-60,north))+6,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return Frames(400);
            Place(new Vector3((float)(east-game.Latitude*OceanWorld.Radius),0,(float)(north-game.SurfaceAngle*OceanWorld.Radius)),0);
            yield return Frames(60);
            yield return Minute("beach",60,Stroll(0));
        }

        [LookView("course-hold")]
        static IEnumerator CourseHold(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=true;
            game.Settings.music=0;
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            Set("Exterior",false);
            game.HelmAction("Engine");
            yield return Frames(200);
            var site=LandingSite.Current;
            void Air(Vector3 velocity,float altitude)
            {
                Set("InOrbit",false);
                game.StopTurn(Quaternion.identity);
                game.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+altitude,velocity);
            }
            Air(Vector3.right*50,260);
            if(game.GearDown) game.HelmAction("Gear");
            game.StopTurn(Quaternion.Euler(10,0,0));
            yield return Frames(75);
            game.HelmAction("Cruise");
            yield return Frames(20);
            using(var film=File.Create(Path.Combine(Folder,"course-film.txt")))
            {
                yield return Minute("course",9,t=>
                {
                    film.Write(Jpeg());
                    int f=Mathf.RoundToInt(30*t);
                    if(f==115) game.HelmAction("Cruise");
                    if(f>=115 && f<185) Press(Key.W,Key.LeftShift);
                    else Press();
                    if(f==184) game.HelmAction("Cruise");
                    if(f%30==0) Log($"course {t} s {game.Cruising} {game.CruiseText} {game.PilotSpeed:F1}");
                });
            }
            if(game.Cruising) game.HelmAction("Cruise");
            var report=new StringBuilder();
            foreach(bool orbit in new[]{false,true})
            foreach(var d in new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.up,Vector3.down})
            {
                Air(d*60,3000);
                if(orbit)
                {
                    var path=new Orbit(0,0,0);
                    path.Thrust(d*60-path.LocalVelocity);
                    Set("Path",path);
                    Set("InOrbit",true);
                }
                Press(Key.LeftShift);
                game.HelmAction("Cruise");
                yield return Frames(1);
                Press();
                yield return Frames(30);
                var v=Quaternion.Inverse(game.Rotation)*game.PilotVelocity;
                report.AppendLine($"orbit={game.InOrbit} asked={d} got={v} cruise={game.Cruising} boost={game.Boosting}");
                if(game.Cruising) game.HelmAction("Cruise");
            }
            File.WriteAllText(Path.Combine(Folder,"course.txt"),report.ToString());
        }

        static IEnumerator InFlight(string label="flight",float seconds=60)
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            yield return Frames(200);
            var up=Vector3.Slerp(Sunlight(0),Vector3.Cross(Sunlight(0),Vector3.right).normalized,.35f);
            Station(0,up,2500);
            yield return Frames(60);
            yield return Minute(label,seconds,t=>Press(t%20<14?new[]{Key.W}:t%20<16?new[]{Key.W,Key.A}:new[]{Key.D}));
        }

        static IEnumerator IntoOrbit()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            yield return Frames(200);
            var up=Vector3.Slerp(Sunlight(0),Vector3.Cross(Sunlight(0),Vector3.right).normalized,.35f);
            Station(0,up,Squall.AtmosphereTop-2600);
            typeof(ProximityFlight).GetProperty("Velocity").SetValue(game.Local,new Vector3(0,170,120));
            yield return Minute("orbit",150,t=>Press(game.InOrbit?new Key[0]:new[]{Key.Space,Key.W}));
        }

        // Out of orbit, through the edge of the air, down to the ground.
        static IEnumerator Entering()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            yield return Frames(200);
            var up=Vector3.Slerp(Sunlight(0),Vector3.Cross(Sunlight(0),Vector3.right).normalized,.35f);
            Station(0,up,Squall.AtmosphereTop+400);
            Set("Path",new Orbit(Math.Atan2(up.z,up.y),Math.Asin(up.x),0));
            Fresh();
            yield return Frames(10);
            yield return Minute("entry",60,t=>Press(Key.C));
        }

        static IEnumerator SwiftDrift()
        {
            game.Settings.music=0;
            yield return Home();
            InSpace(145000,.35f);
            Stand(game.Hull.Side.Landing,90,8);
            game.Atmosphere.Reset(0,0);
            Ajar(true,false);
            game.GetComponent<Instruments>().enabled=true;
            yield return Frames(90);
            Time.captureDeltaTime=1f/30;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"drift-film.txt"));
            float turn=0;
            yield return Minute("drift",8,t=>{
                if(t>.35f && !game.Walk.Floating) Press(Key.W);
                else Press();
                if(game.Walk.Floating)
                {
                    float angle=145*Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.9f,4.6f,t));
                    game.Walk.Look(new Vector2(angle-turn,(angle-turn)*.065f));
                    turn=angle;
                }
                Grab(image);
                var frame=image.EncodeToJPG(90);
                film.Write(frame,0,frame.Length);
            });
            Note("drift end");
            UnityEngine.Object.Destroy(image);
        }

        static IEnumerator Spacewalking()
        {
            yield return Home();
            InSpace(145000,.35f);
            Stand(new Vector3(1.35f,.05f,-4.1f),90,4);
            yield return Frames(60);
            yield return Out(new Vector3(9,1.2f,-4.1f));
            yield return Minute("walk",60,t=>Press(t%10<2?new[]{Key.W}:t%10<4?new[]{Key.D}:t%10<5?new[]{Key.S}:new Key[0]));
        }

        // The moments.

        static IEnumerator FirstStep()
        {
            yield return Home();
            game.Walked=0;
            Place(new(14,0,-24),0);
            yield return Frames(60);
            yield return Minute("landfall",75,t=> { if(t>3 && t<12) Stroll(0)(t); else Press(); });
        }

        static IEnumerator AFront()
        {
            yield return Home();
            Place(new(14,0,-24),0);
            yield return Frames(90);
            var sky=WeatherPreset.Clear;
            void Turn(WeatherPreset to) { if(sky!=to) game.weather.DebugPanel.Set(game,sky=to); }
            yield return Minute("front",110,t=>Turn(t<4 ? WeatherPreset.Clear : t<78 ? WeatherPreset.Rain : WeatherPreset.Squall));
        }

        static IEnumerator LookingUp()
        {
            yield return Home();
            double day=BinarySystem.Time, night=day;
            while(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,night).Direction.y>-.4f) night+=SolarSystem.Period/2000;
            BinarySystem.Reset(night);
            Place(new(24,0,-34),0);
            yield return Frames(60);
            yield return Minute("night",100,t=>Face(20,t<66?4:-48));
            BinarySystem.Reset(day);
        }

        static IEnumerator OnTop()
        {
            yield return Home();
            double e0=game.Latitude*OceanWorld.Radius, n0=game.SurfaceAngle*OceanWorld.Radius, east=0, north=0;
            float best=0;
            for(double x=-9000;x<=9000;x+=150) for(double z=-9000;z<=9000;z+=150)
            {
                float y=OceanWorld.ChartHeight(e0+x,n0+z);
                if(y<best+60 && y<60) continue;
                float drop=0;
                for(int k=0;k<12;k++) foreach(float r in new[]{90f,240f}) drop+=(y-Mathf.Max(0,OceanWorld.ChartHeight(e0+x+r*Math.Cos(k*Math.PI/6),n0+z+r*Math.Sin(k*Math.PI/6))))/24;
                if(drop>best) (best,east,north)=(drop,e0+x,n0+z);
            }
            Debug.Log(FormattableString.Invariant($"LOOK minute summit stands {best:F0} m above the land"));
            game.Local.ManualEntry((east-330)/OceanWorld.Radius,north/OceanWorld.Radius,Mathf.Max(0,OceanWorld.ChartHeight(east-330,north))+6,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return Frames(400);
            // The ground up there arrives once somebody is there.
            var peak=new Vector3((float)(east-game.Latitude*OceanWorld.Radius),0,(float)(north-game.SurfaceAngle*OceanWorld.Radius));
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            for(int i=0;i<400;i++)
            {
                game.transform.position=peak+Vector3.up*(OceanWorld.ChartHeight(east,north)-game.Local.Position.y+2);
                Physics.SyncTransforms();
                yield return Frames(1);
                if(i>100 && Physics.Raycast(game.transform.position+Vector3.up*20,Vector3.down,40)) break;
            }
            Stand(game.transform.position,0,0);
            for(int i=0;i<200 && !motor.isGrounded;i++) yield return Frames(1);
            yield return Frames(60);
            Fresh();
            yield return Frames(5);
            yield return Minute("summit",50,t=> { Face(200+t,6); Press(t<4?new[]{Key.W}:new Key[0]); });
        }

        static IEnumerator FirstLight()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            float dip=Mathf.Acos((float)(OceanWorld.Radius/(OceanWorld.Radius+145000)))*Mathf.Rad2Deg;
            for(float side=0;side<360;side+=30)
            {
                Lit(-dip-.9f,side);
                var later=game.Path.Preview();
                later.Propagate(40,.5,BinarySystem.Time);
                if(SolarSystem.At(later.BarycentricPosition,BinarySystem.Time).Visibility>.3f) break;
            }
            Fresh();
            yield return Frames(30);
            var director=typeof(VesselAudio).GetField("director",Instance).GetValue(game.sounds);
            typeof(MusicDirector).GetField("shade",Instance).SetValue(director,200f);
            yield return Minute("dawn",90,t=> { var sun=game.Sun.Direction; game.StopTurn(Quaternion.LookRotation(new Vector3(sun.x,Mathf.Max(sun.y,-.3f),sun.z),Vector3.up)); });
        }

        // From the helm aft under the grilles and back, one step at a time. A fan has to
        // be heard under its grille and be gone at the seat.
        static IEnumerator PastTheFans()
        {
            yield return Home();
            Stand(new Vector3(0,.05f,8.2f),180,0);
            yield return Frames(90);
            Debug.Log(FormattableString.Invariant($"LOOK minute fans on {game.systems.IsOn("Ventilation")}"));
            yield return Minute("fans",36,t=> { if((int)(t*30)%30==0) { float z=8.2f-.25f*(int)t; Stand(new Vector3(0,.05f,z),180,0); Debug.Log(FormattableString.Invariant($"LOOK fans {t:F0} s z {z:F2}")); } });
        }

        static int Airless() { for(int w=0;w<OceanWorld.WorldCount;w++) if(!OceanWorld.HasAir(w)) return w; return 0; }

        static IEnumerator Crossing()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            var path=default(Orbit);
            for(int a=0;a<24;a++)
            {
                path=new Orbit(a*Math.PI/12,0,0);
                var probe=new Transfer();
                probe.Select(Airless());
                probe.Observe(path,Vector2.zero);
                if(probe.Clear) break;
            }
            Set("Path",path);
            Set("InOrbit",true);
            game.StopTurn(Quaternion.identity);
            yield return Frames(200);
            game.Route.Select(Airless());
            Fresh();
            yield return Frames(5);
            bool sent=false;
            yield return Minute("warp",60,t=> { if(t>3 && !sent) { sent=true; game.HelmAction("Jump"); } });
        }

        // Down hard, a while in the ground, and out again under his own power.
        static IEnumerator Crashing()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            yield return Frames(30);
            Set("GearDown",false);
            double x=game.Latitude*OceanWorld.Radius+60, z=game.SurfaceAngle*OceanWorld.Radius+90;
            OceanWorld.TryLand(x,z,out float deck,out _);
            const float height=40, speed=60;
            float a=28*Mathf.Deg2Rad, lead=height/Mathf.Tan(a);
            var pose=Quaternion.Euler(24,0,0);
            void Hang(Vector3 v) { game.Local.ManualEntry(x/OceanWorld.Radius,(z-lead)/OceanWorld.Radius,deck+height,v); game.StopTurn(pose); }
            Hang(Vector3.zero);
            for(int i=0;i<60;i++) game.weather.Simulate(game,.0001f);
            yield return Frames(20);
            bool sent=false, mended=false, started=false;
            yield return Minute("crash",130,t=>
            {
                if(!sent) { if(t<1) Hang(Vector3.zero); else { sent=true; Hang(new Vector3(0,-speed*Mathf.Sin(a),speed*Mathf.Cos(a))); } }
                if(t>45 && !mended) { mended=true; game.damage.Service(); }
                if(t>47 && !started) { started=true; if(!game.EngineOn) game.HelmAction("Engine"); }
                Press(t>54 && game.Local.Embedded ? new[]{Key.Space} : new Key[0]);
            });
        }

        static IEnumerator On(int world)
        {
            yield return Home();
            OceanWorld.World=world;
            double east=0, north=0;
            for(double r=0;r<60000 && !(OceanWorld.TryLand(east,north,out _,out var up) && up.y>.99f && SolarSystem.Surface(world,east/OceanWorld.Radius,north/OceanWorld.Radius,0,BinarySystem.Time).Direction.y>.3f);r+=1) (east,north)=(r*400*Math.Cos(r),r*2000);
            OceanWorld.TryLand(east,north,out float deck,out _);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck+4,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return Frames(500);
        }

        static IEnumerator OnCinder()
        {
            yield return On(Airless());
            Place(new(14,0,-24),0);
            Helmet(false);
            yield return Frames(30);
            yield return Minute("cinder",60,t=> { if(t>2 && t<30) Stroll(0)(t); else Press(); });
        }

        static IEnumerator LastAir()
        {
            yield return On(1);
            Place(new(14,0,-24),0);
            yield return Frames(200);
            typeof(Expedition).GetField("suitSeconds",Instance).SetValue(game,95d);
            yield return Minute("air",80,t=> { if(t>60) typeof(Expedition).GetField("suitSeconds",Instance).SetValue(game,400d); });
        }

        // Every volume of the player still has its voices: down to nothing for four seconds
        // each, with the engine running, and then over the edge of the air without music.
        static IEnumerator Sliders()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            game.HelmAction("Engine");
            yield return Frames(200);
            Station(0,Vector3.Slerp(Sunlight(0),Vector3.Cross(Sunlight(0),Vector3.right).normalized,.35f),Squall.AtmosphereTop-6000);
            typeof(ProximityFlight).GetProperty("Velocity").SetValue(game.Local,new Vector3(0,170,120));
            yield return Minute("sliders",50,t=>
            {
                game.Settings.engine=t>4 && t<8 ? 0 : .8f;
                game.Settings.music=t<30 ? 0 : .65f;
                Press(game.InOrbit?new Key[0]:new[]{Key.Space,Key.W});
            });
            game.Settings=new FlightSettings();
        }

        static void Squeeze(MouseButton? button)
        {
            var state=new MouseState { position=new Vector2(960,540) };
            InputSystem.QueueStateEvent(Mouse.current,button is MouseButton b ? state.WithButton(b) : state);
        }

        // Out of the belt and into the hand, whichever place it has there.
        static IEnumerator Grip(Inventory.Tool tool)
        {
            for(var key=Key.Digit1;key<=Key.Digit9 && game.Pack.Held!=tool;key++)
            {
                Press(key); yield return Frames(3);
                Press(); yield return Frames(25);
            }
            Debug.Log($"LOOK minute in hand {game.Pack.Held}");
            if(game.Pack.Held!=tool) throw new InvalidOperationException("no "+tool);
        }

        // Takes earth for a while, lays it down again, and stops in between.
        static IEnumerator MovingEarth()
        {
            yield return Home();
            Place(new(24,0,-34),0);
            yield return Frames(60);
            yield return Grip(Inventory.Tool.Mover);
            yield return Minute("earth",40,t=>
            {
                Face(20+(t<20 ? 5*t : 60),30);
                Squeeze(t is >4 and <16 ? MouseButton.Left : t is >22 and <32 ? MouseButton.Right : null);
                Press();
            });
        }

        // At the wall of the cabin, with a hole in it that hisses until the foam is on.
        static IEnumerator Foaming()
        {
            yield return Home();
            game.damage.Contact(new(4.34f,1.05f,-1.2f),Vector3.left,16,0);
            yield return Frames(90);
            bool hole=game.damage.Mouths.Count>0;
            var at=hole ? game.damage.Mouths[0].Inner : new Vector3(3,1.2f,1);
            Stand(new Vector3(.4f,.05f,1.2f)+(game.Hull.Plan!=null ? new Vector3(0,0,-3) : Vector3.zero),0,0);
            yield return Frames(30);
            game.Pack.Store.Add(Inventory.Tool.Foam,5);
            yield return Grip(Inventory.Tool.Foam);
            Debug.Log(FormattableString.Invariant($"LOOK minute foam holes {game.damage.LeakCount} at {at:F2}"));
            yield return Minute("foam",30,t=>
            {
                var way=(at-game.eyes.transform.position).normalized;
                Face(Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg,-Mathf.Asin(way.y)*Mathf.Rad2Deg);
                Squeeze(t is >5 and <8 or >12 and <20 ? MouseButton.Left : null);
                Press();
            });
            Debug.Log($"LOOK minute foam holes {game.damage.LeakCount} after it");
            Squeeze(null);
        }

        // Lamps on and off at the glass by the arch, and the same press on a ship without power.
        static IEnumerator AtThePlates()
        {
            yield return Home();
            Stand(new Vector3(1.0f,.05f,-.35f),180,0);
            yield return Frames(90);
            var energy=typeof(PowerSupply).GetField("energy",Instance);
            yield return Minute("plates",18,t=>
            {
                var way=(new Vector3(1.04f,1.2f,-1.1955f)-game.eyes.transform.position).normalized;
                Face(Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg,-Mathf.Asin(way.y)*Mathf.Rad2Deg);
                if(t>9) energy.SetValue(game.Power,Convert.ChangeType(0,energy.FieldType));
                Press((int)t%4==2 && t%1<.1f ? new[]{Key.E} : new Key[0]);
            });
            Debug.Log($"LOOK minute plates message {game.Message}, target {game.Target}, live {game.Power.Live}");
        }

        // The legs fold under the standing ship and push her up again.
        static IEnumerator OnHerLegs()
        {
            yield return Home();
            SitMinute(Expedition.Station.Helm);
            yield return Frames(300);
            int done=0;
            yield return Minute("legs",50,t=> { if(done<2 && t>=2+22*done) { done++; game.HelmAction("Gear"); } });
        }

        // Listen at the outlets that are actually fitted.
        static IEnumerator InWashroom()
        {
            yield return Home();
            if(game.Hull.Deck==ShipType.Layout.Cutter) Stand(new Vector3(-2.02f,.05f,3.90f),-90,32);
            else if(game.Hull==ShipType.Swift) Stand(new Vector3(.85f,.05f,-1.55f),90,32);
            else if(game.Hull==ShipType.Turnstone) Stand(new Vector3(1.09f,1.29f,7.46f),-165,32);
            else if(game.Hull==ShipType.Dray) Stand(new Vector3(-.88f,1.415f,10.45f),-29,43);
            else Stand(new Vector3(-.75f,1.45f,10.3f),200,0);
            yield return Frames(90);
            Debug.Log($"LOOK minute wash in {game.AirRoom}, water {game.systems.Water}");
            var outlet=game.Hull.Plumbing==ShipType.Pipes.Basin?"Basin tap":"Tap";
            (float at,string act)[] acts=game.Hull.UtilityRoom ? new[]{ (2f,outlet),(9f,outlet) } :
                new (float at,string act)[]{ (2,"Basin tap"),(9,"Basin tap"),(12,"Shower"),(22,"Shower"),(26,"Flush") };
            int done=0;
            yield return Minute("wash",40,t=> { if(done<acts.Length && t>=acts[done].at) game.systems.Toggle(acts[done++].act); });
        }

        // One of everything a hand does aboard, three seconds apart.
        static IEnumerator Hands()
        {
            yield return Home();
            Stand(new Vector3(0,.05f,2),0,0);
            yield return Frames(90);
            var s=game.sounds;
            var acts=new (string,Action)[]{ ("panel",()=>s.Panel(true)),("release",()=>s.Panel(false)),("relay",()=>s.Panel(true,true)),("refused",()=>s.Refused()),("cruise",()=>s.Cruise(true)),
                ("cruise off",()=>s.Cruise(false)),("locker",()=>s.Locker(true)),("locker shut",()=>s.Locker(false)),("chair",()=>s.Chair(true)),("cargo",()=>s.Cargo(false)),("strap",()=>s.Cargo(true)),
                ("cabin door",()=>s.Partition(true)),("hatch",()=>s.Hatch(true)),("hatch shut",()=>s.Hatch(false)) };
            int done=0;
            yield return Minute("answers",3*acts.Length+2,t=> { if(done<acts.Length && t>=1+3*done) { Debug.Log($"LOOK answer {1+3*done} s {acts[done].Item1}"); acts[done++].Item2(); } });
        }
    }
}
