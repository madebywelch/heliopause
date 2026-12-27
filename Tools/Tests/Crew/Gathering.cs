using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Ten or more real players at once, on foot, on trikes and in ships, some
    // together and some kilometres apart. Every player on the ground watches
    // how the others are drawn, picture by picture.
    [DefaultExecutionOrder(20000)]
    sealed class Gathering : MonoBehaviour
    {
        // How one crewmate moved here, against the speed they reported.
        sealed class Watch
        {
            internal string Kind;
            internal Vector3 Before;
            internal int Frame=-10,Seen,Still,Jumps,Gone;
            internal double Worst;
            internal readonly Queue<(double at,Vector3 speed)> Speeds=new();
            internal readonly int[] Ratio=new int[41];
        }
        readonly Dictionary<int,Watch> watches=new();
        internal CrewSession Crew;
        internal Expedition Game;
        internal bool Watching;
        // In a file of its own. The runner reads the logs all the time.
        internal System.IO.StreamWriter Notes;
        FieldInfo views,display;
        double truthAt,drawnAt;
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;

        void LateUpdate()
        {
            if(!Watching || Crew is not { Active:true }) return;
            // Where this player really is, for a comparison with what the
            // others draw. Both carry the time that everybody shares.
            double clock=Time.unscaledTimeAsDouble;
            if(clock>truthAt)
            {
                truthAt=clock+.1;
                var me=Crew.Me.Frame;
                bool riding=Game.Trike?.Riding==true;
                Tell("TRUTH",Crew.LocalPeer,!me.Landed?"ship":riding?"trike":"walker",
                    !me.Landed?Place.Of(me):riding?Place.Of(Crew.Berth).Tread(Crew.Berth.Rotation*Game.Trike.Root.position):me.Spot);
            }
            if(!Crew.Me.Frame.Landed) return;
            bool note=clock>drawnAt;
            if(note) drawnAt=clock+.5;
            void Tell(string what,int peer,string kind,in Place at) =>
                Notes.WriteLine(FormattableString.Invariant($"{what} {peer} {kind} {BinarySystem.Time:F3} {at.East:F2} {at.North:F2} {at.Level:F2}"));
            display??=typeof(CrewSession).GetField("display",Hidden);
            views??=typeof(CrewDisplay).GetField("views",Hidden);
            foreach(object view in (IEnumerable)views.GetValue(display.GetValue(Crew)))
            {
                T Get<T>(string name) => view.GetType().GetField(name,Hidden) is FieldInfo f ? (T)f.GetValue(view) : (T)view.GetType().GetProperty(name,Hidden).GetValue(view);
                int peer=Get<int>("Peer");
                if(peer==Crew.LocalPeer || Crew.Pilot(peer) is not CrewPilot pilot) continue;
                var bike=GameObject.Find("Crew trike frame "+peer)?.transform.Find("Cargo trike");
                bool rides=Crew.Get<CrewTrikes>().Riding(peer);
                var eye=Game.eyes.transform.position;
                float Range(in Place at) => CrewCoordinates.Relative(Crew.Berth,at,out var there,out _) ? (there-eye).magnitude : float.PositiveInfinity;
                // Whoever is this close by their own last word must be on screen.
                void Must(string kind,bool shown,Vector3 at,Vector3 speed)
                {
                    var w=See(peer,kind,shown,at,speed);
                    if(!shown) { w.Gone++; return; }
                    if(note) Tell("DRAWN",peer,kind,Place.Of(Crew.Berth).Tread(Crew.Berth.Rotation*at));
                }
                if(!pilot.Heard) continue;
                if(rides && Crew.Get<CrewTrikes>().TryPose(peer,out var pose))
                {
                    if(Range(pilot.Frame.Spot)<330) Must("trike",bike && bike.gameObject.activeInHierarchy,bike?bike.position:default,pose.Way);
                }
                else if(pilot.Frame.Grounded && Range(pilot.Frame.Spot)<330) Must("walker",float.IsFinite(Get<float>("Range")),Get<Vector3>("drawn"),pilot.Frame.Stride);
                if(!pilot.Frame.Landed && Range(Place.Of(pilot.Frame))<1900) Must("ship",Get<bool>("visible"),Get<Vector3>("position"),pilot.Frame.Velocity);
            }
        }

        // Speeds are compared along their mean. Turning round on the spot has no
        // speed to compare with, so it is left out.
        Watch See(int peer,string kind,bool shown,Vector3 at,Vector3 speed)
        {
            int key=peer*4+(kind=="ship"?0:kind=="walker"?1:2);
            if(!watches.TryGetValue(key,out var w)) watches.Add(key,w=new Watch { Kind=kind });
            if(!shown) return w;
            double now=Time.unscaledTimeAsDouble,dt=Time.unscaledDeltaTime;
            // A second and a half of reported speeds covers what is on screen.
            w.Speeds.Enqueue((now,speed));
            while(w.Speeds.Peek().at<now-1.5) w.Speeds.Dequeue();
            float low=1e9f,high=0;
            var mean=Vector3.zero;
            foreach(var (_,v) in w.Speeds) mean+=v;
            mean=mean.normalized;
            foreach(var (_,v) in w.Speeds) { low=Mathf.Min(low,Vector3.Dot(v,mean)); high=Mathf.Max(high,v.magnitude); }
            float step=(at-w.Before).magnitude;
            // A frame of a quarter of a second is this machine, not the network.
            if(w.Frame==Time.frameCount-1 && w.Speeds.Count>10 && dt<.25 && low>.5f)
            {
                w.Seen++;
                if(step<.1f*low*dt) w.Still++;
                if(step>1.6f*high*dt+.05f) { w.Jumps++; w.Worst=Math.Max(w.Worst,step-high*dt); }
                w.Ratio[Mathf.Clamp(Mathf.RoundToInt((float)(step/(dt*.5f*(low+high))*20)),0,40)]++;
            }
            w.Before=at;
            w.Frame=Time.frameCount;
            return w;
        }

        internal IEnumerable<string> Report()
        {
            foreach(var (key,w) in watches)
            {
                if(w.Seen<60 && w.Gone==0) continue;
                float At(double share) { int sum=0; for(int i=0;i<41;i++) if((sum+=w.Ratio[i])>=share*w.Seen) return i/20f; return 2; }
                yield return FormattableString.Invariant($"SMOOTH {key/4} {w.Kind} frames {w.Seen} still {w.Still} jumps {w.Jumps} worst {w.Worst:F2} ratio {At(.05):F2} {At(.5):F2} {At(.95):F2} gone {w.Gone}");
            }
        }
        internal void Clear() => watches.Clear();

        // What everybody must agree on, however and whenever they arrived. A
        // word for each kind of fact, so that a difference has a name.
        internal IEnumerable<string> World()
        {
            T Of<T>(object of,string name) => (T)of.GetType().GetField(name,Hidden).GetValue(of);
            static string Sum(IEnumerable<string> lines)
            {
                uint hash=2166136261;
                int n=0;
                foreach(string line in lines) { n++; foreach(byte b in Encoding.UTF8.GetBytes(line+"\n")) hash=unchecked((hash^b)*16777619); }
                return n+":"+hash.ToString("x8");
            }
            var scars=new List<string>();
            foreach(object surface in ((IDictionary)typeof(ImpactField).GetField("planets",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null)).Values)
                foreach(var m in Of<List<GroundStroke>>(surface,"marks"))
                    scars.Add(FormattableString.Invariant($"{m.east:R} {m.north:R} {m.depth:R} {m.radius:R} {m.length:R} {OceanWorld.Height(m.east,m.north):F3}"));
            yield return "craters "+Sum(scars);
            yield return "trees "+Sum(from object key in Of<IDictionary>(Crew.Get<CrewPlants>(),"confirmed").Keys orderby key.ToString() select key.ToString());
            yield return "deaths "+Sum(from d in LifeLedger.All let line=$"{d.world} {d.seed} {d.herd} {d.seat} {d.born}" orderby line select line);
            yield return "cells "+Sum(from c in Game.Cells.Ledger.All orderby c.Id select $"{c.Id} {c.Home} {c.Ship} {c.Place} {c.Slot} {c.Revision}");
            yield return "homes "+Sum(from s in Game.Home.Ledger.Sites orderby s.Id select FormattableString.Invariant($"{s.Id} {s.Name} {s.Owner} {s.Stock} {s.Anchor.World} {s.Anchor.East:R} {s.Anchor.North:R} ")+
                string.Join(" ",from p in s.Parts.Values orderby p.Key select $"{p.Key} {p.Kind} {p.State}"));
            var left=new List<string>();
            foreach(DictionaryEntry entry in Of<IDictionary>(Crew.Get<CrewTrikes>(),"states"))
                if(((CrewTrikes.Pose)entry.Value) is { Left:true } pose) left.Add(FormattableString.Invariant($"{entry.Key} {pose.Spot.World} {pose.Spot.East:R} {pose.Spot.North:R}"));
            left.Sort(string.CompareOrdinal);
            yield return "left "+Sum(left);
            yield return "crew "+Sum(from p in Crew.Pilots orderby p.Peer select $"{p.Peer} {p.Dock} {p.Ship} {p.Aboard} {p.Leader} {p.Name}");
            yield return "landings "+Sum(from b in LandingSite.Berths select b.ToString());
            var mine=new List<(int world,Landmark place)>();
            Game.Map.Shared(mine);
            yield return "places "+Sum(from line in (from p in mine select Crew.Me.Name+" "+p.place.Name).Concat(from p in Crew.Get<CrewPlaces>().On(0) select p.owner+" "+p.place.Name) orderby line select line);
            // Facts with a reach are the same for everybody who stands near enough.
            var here=Crew.Me.Frame.Grounded?Crew.Me.Frame.Spot:Place.Of(Crew.Me.Frame);
            foreach(var p in Crew.Pilots)
                if(p==Crew.Me || Place.Distance(here,Place.Of(p.Frame))<1800)
                    yield return FormattableString.Invariant($"hull-{p.Peer} {Crew.Get<CrewDamage>().For(p.Peer)?.Revision??0}:{Crew.Get<CrewDamage>().For(p.Peer)?.Strikes.Length??0}");
        }
    }

    public sealed partial class Crowd
    {
        static int Seat => int.Parse(Role[5..]);
        double turn;

        // Metres on the planet, to this player's own flat ground.
        Vector3 Ground(double east,double north)
        {
            var berth=crew.Berth;
            return Quaternion.Inverse(berth.Rotation)*new Vector3((float)(east-berth.Latitude*OceanWorld.Radius),
                OceanWorld.Height(east,north)-(float)berth.Altitude,(float)(north-berth.Longitude*OceanWorld.Radius));
        }

        // Round and round at a steady pace, feet on the ground.
        void Stroll(double east,double north,double radius,double pace)
        {
            turn+=Time.unscaledDeltaTime*pace/radius;
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=Ground(east+radius*Math.Cos(turn),north+radius*Math.Sin(turn));
            typeof(Expedition).GetField("yaw",Hidden).SetValue(game,(float)(-turn*Mathf.Rad2Deg));
        }

        // Things that happen once and stay. The host cuts the ground, a guest
        // far away fells a tree, one shares a place and one has hurt a ship.
        void Mark(int me,in Place middle)
        {
            if(me==0)
            {
                Settle(OceanWorld.World,middle.East+150,middle.North+150);
                Settle(2,1200,-800);
                for(int i=0;i<3;i++) ImpactField.Strike(middle.East+60+25*i,middle.North+70,new Vector3(3*i,-19,0),Vector3.up,.15f);
            }
            else if(me==3)
            {
                // One vehicle stays behind, known to everybody however far away.
                if(!Clearing(middle,35,out double e,out double n)) throw new InvalidOperationException("no clearing for a vehicle");
                game.Trike.Root.SetPositionAndRotation(Ground(e,n),Quaternion.identity);
                Physics.SyncTransforms();
                game.Trike.Leave();
                if(game.Trike.Left==null) throw new InvalidOperationException("the trike came along");
            }
            else if(me==7)
            {
                const double spacing=FloraField.TreeSide/(double)FloraField.TreeRows;
                var at=crew.Me.Frame.Spot;
                crew.Get<CrewPlants>().Fell(OceanWorld.World,OceanWorld.Seed(OceanWorld.World),(int)Math.Floor(at.East/spacing),(int)Math.Floor(at.North/spacing),
                    new TreeFall(Vector3.right,Quaternion.identity,1.5f,Vector3.zero,.3f,1,1){Scale=1});
            }
            else if(me==2)
            {
                game.Map.ClearSurfacePins();
                game.Map.Share(0,game.Map.AddPlace(0,.01,.5,"Our hill",PlaceKind.Camp),true);
            }
            else if(me==9) game.damage.Contact(new Vector3(.3f,1,12),new Vector3(0,0,-1),9,0);
            Say("MARKED");
        }

        void Settle(int world,double east,double north)
        {
            var ask=new HomeEdit { Action=HomeAction.Bundle,Kind=HomeKind.FieldFloor,Key=HomeShape.Origin,Amount=2,
                Anchor=new HomeAnchor { World=world,East=east,North=north,Level=6 } };
            var no=game.Home.Ledger.Commit(ask,new TwoPilots.Flat(),out _);
            if(no!=HomeRefusal.None) throw new InvalidOperationException("No home. "+no);
        }

        // Some of the players have a window. They look at the nearest other two
        // and at the crew list, and take a picture of a broken line.
        static bool Sees => !string.IsNullOrEmpty(Pictures) && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
        double lost;

        IEnumerator LookAround()
        {
            var walk=hold;
            hold=null;
            var spot=Place.Of(crew.Berth).Tread(crew.Berth.Rotation*game.eyes.transform.position);
            var others=(from p in crew.Pilots where p!=crew.Me && p.Frame.Grounded orderby Place.Distance(spot,p.Frame.Spot) select p).Take(2).ToArray();
            for(int i=0;i<others.Length;i++)
            {
                if(crew.Me.Frame.Grounded && CrewCoordinates.Relative(crew.Berth,others[i].Frame.Spot,out var there,out _))
                {
                    var view=Quaternion.LookRotation(there+Vector3.up-game.eyes.transform.position).eulerAngles;
                    typeof(Expedition).GetField("yaw",Hidden).SetValue(game,view.y);
                    typeof(Expedition).GetField("pitch",Hidden).SetValue(game,Mathf.DeltaAngle(0,view.x));
                }
                yield return Picture("sees-"+i);
            }
            crew.OpenMenu();
            yield return Picture("roster");
            crew.CloseMenu();
            hold=walk;
            Say("LOOKED");
        }

        IEnumerator Gather()
        {
            var watch=game.gameObject.AddComponent<Gathering>();
            watch.Crew=crew;
            watch.Notes=new System.IO.StreamWriter(System.IO.Path.Combine(Run,Role+".notes"),true) { AutoFlush=true };
            watch.Game=game;
            int me=Seat;
            yield return Wait("play",()=>Told("play"),900);
            // Two hover, one visits a far walker and flies away. Three walk together, two ride beside
            // them, and two are out on their own.
            bool flies=me is 0 or 1 or 8,rides=me is 5 or 6;
            yield return Wait("the middle",()=>Named(2)?.Heard==true && Named(2).Frame.Landed,60);
            var middle=Place.Of(Named(2).Frame);
            if(flies)
            {
                typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Helm});
                if(!game.EngineOn) { Press(Key.I); yield return null; Press(); }
                yield return Wait("drive",()=>game.DriveReady,120);
                Press(Key.H); yield return null; Press();
                yield return Wait("aloft",()=>!crew.Me.Frame.Landed,120);
                if(me==8)
                {
                    // Over to whoever walks 2.5 km from their own ship.
                    yield return Wait("a walker far out",()=>Named(7) is CrewPilot far && far.Frame.Grounded && Place.Distance(Place.Of(far.Frame),far.Frame.Spot)>2000,60);
                    var spot=Named(7).Frame.Spot;
                    game.Local.ManualEntry(spot.Latitude,spot.Longitude,(float)spot.Level+40,Vector3.zero);
                }
            }
            else if(rides)
            {
                if(!Clearing(middle,50+10*(me-5),out double e,out double n)) throw new InvalidOperationException("no clearing for a trike");
                var bike=game.Trike;
                hold=()=>{ game.GetComponent<CharacterController>().enabled=false; game.transform.position=Ground(e,n-1.5); };
                yield return Wait("outside",()=>game.Outside,60);
                bike.Root.SetPositionAndRotation(Ground(e,n),Quaternion.identity);
                Physics.SyncTransforms();
                game.eyes.transform.LookAt(bike.Root.position+Vector3.up*.6f);
                game.Mount(bike);
                hold=null;
                if(!bike.Riding) throw new InvalidOperationException("could not mount");
                bike.TogglePower();
            }
            else
            {
                double metres=me switch { 7=>2500,9=>1000,_=>25 };
                if(!Clearing(middle,metres,out double e,out double n)) throw new InvalidOperationException("no clearing to walk on");
                turn=me*1.3;
                hold=()=>Stroll(e,n,3+me%5,1.5);
            }
            Say("REACHED moving");
            double begun=Time.unscaledTimeAsDouble;
            yield return new WaitForSeconds(8);
            watch.Watching=true;
            double away=0;
            bool razed=false,marked=false,told=false,shown=false,looked=!Sees;
            while(crew.Active)
            {
                double t=Time.unscaledTimeAsDouble-begun;
                if(me==8 && marked && (away+=Time.unscaledDeltaTime)<25) Press(Key.W);
                else if(flies) Press((int)(t*.5)%2==0?Key.A:Key.D);
                else if(rides) { if((int)(t/4)%2==0) Press(Key.W,Key.A); else Press(Key.W,Key.D); }
                // Once for each time the runner asks.
                bool ask=Told("report"),compare=Told("world");
                if(ask && !told) { foreach(string line in watch.Report()) Say(line); watch.Clear(); Say("REPORTED"); }
                if(compare && !shown) { foreach(string line in watch.World()) Say("WORLD "+line); Say("COMPARED"); }
                (told,shown)=(ask,compare);
                if(!razed && me==0 && Told("raze")) { razed=true; game.Home.Ledger.Drop(game.Home.Ledger.Sites[^1]); }
                if(!marked && Told("mark")) { marked=true; Mark(me,middle); }
                if(!looked && Told("look")) { looked=true; yield return LookAround(); }
                if(Sees)
                {
                    lost=crew.Returning?lost+Time.unscaledDeltaTime:0;
                    if(lost>5 && lost-Time.unscaledDeltaTime<=5) yield return Picture("lost");
                }
                if(me==6 && Told("quit")) { Say("DONE"); finished=true; Application.Quit(0); yield break; }
                if(Told("end")) { foreach(string line in watch.Report()) Say("LATE"+line); Say("DONE"); finished=true; Application.Quit(0); yield break; }
                yield return null;
            }
            throw new InvalidOperationException("the session ended early. "+crew.Status);
        }
    }
}
