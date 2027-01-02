using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Two players at the same openings in the ground of Vesper. The guest walks up to a
    // Brook Lantern Mat while the host stands still beside it. Then both aim the detector at
    // its lid and at a Stonepip burrow, by day and by night. python3 run.py openings
    public sealed partial class TwoPilots
    {
        static readonly string Seen=Environment.GetEnvironmentVariable("CREW_SEE");

        string reading;

        void Report(string text) => Debug.Log(FormattableString.Invariant($"CREW READ {Role} {BinarySystem.Time:F2} {text}"));

        // What one player tells the other, whole or not at all.
        void Tell(string key,string text)
        {
            string path=Path.Combine(Run,Role+".said-"+key);
            File.WriteAllText(path+".part",text);
            File.Move(path+".part",path);
        }
        string Said(string key,bool byHost)
        {
            string path=Path.Combine(Run,(byHost?"host":"guest")+".said-"+key);
            return File.Exists(path)?File.ReadAllText(path):null;
        }
        static string Numbers(params double[] n) => string.Join(" ",Array.ConvertAll(n,v=>v.ToString("R",CultureInfo.InvariantCulture)));
        static double[] Numbers(string text) => Array.ConvertAll(text.Split(' '),v=>double.Parse(v,CultureInfo.InvariantCulture));

        // The host decides, both go by the same numbers.
        IEnumerator Agree(string key,Func<double[]> decide,Action<double[]> use,float limit=60)
        {
            if(IsHost) Tell(key,Numbers(decide()));
            string text=null;
            yield return Wait("the host has chosen "+key,()=>(text=Said(key,true))!=null,limit);
            use(Numbers(text));
        }

        // The host's clock leads everybody. Both add the same hours in the same moment.
        void Later(double seconds)
        {
            if(seconds<=0) return;
            var clock=(BinarySystem.CrewClock)typeof(CrewSession).GetField("sky",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(crew);
            clock.Start(BinarySystem.Time+seconds,Time.unscaledTimeAsDouble);
        }

        Vector3 Spot(double east,double north,float above=0) => Quaternion.Inverse(game.Rotation)*new Vector3((float)(east-game.Latitude*OceanWorld.Radius),
            OceanWorld.Height(east,north)+above-game.Local.Position.y,(float)(north-game.SurfaceAngle*OceanWorld.Radius));

        // Far from the ship the ground needs a moment before it carries anybody.
        IEnumerator StandAt(double east,double north)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            bool Carried()
            {
                game.transform.position=Spot(east,north,.06f);
                return game.Outside && Physics.Raycast(game.transform.position+Vector3.up*.5f,Vector3.down,out var floor,.8f,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && GroundBed.Terrain(floor.collider);
            }
            yield return Wait("ground underfoot",Carried,60);
            motor.enabled=true;
            Physics.SyncTransforms();
            yield return null;
        }

        float Off(double east,double north) => Vector3.ProjectOnPlane(Spot(east,north)-game.transform.position,Vector3.up).magnitude;

        // In a window the test's keys do not reach the walker. There the controls are set as if held,
        // and every step is a print of its own, which goes to the other player like any other.
        static bool Windowed => !Application.isBatchMode;

        IEnumerator Approach(double e,double n,float stop,bool run)
        {
            double until=now+20;
            float top=0,step=0;
            bool left=false;
            while(Off(e,n)>stop && now<until)
            {
                LookAt(Spot(e,n));
                if(!Windowed) { if(run) KeyState(Key.W,Key.LeftShift); else KeyState(Key.W); }
                else
                {
                    var way=Vector3.ProjectOnPlane(Spot(e,n)-game.transform.position,Vector3.up).normalized;
                    var p=game.Rotation*(game.transform.position+way*(2.6f*Time.deltaTime));
                    Place(Spot(game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z,.03f));
                    if((step+=2.6f*Time.deltaTime)>.7f) { step=0; left=!left; Footprints.Stamp(game,game.transform.position,way,left); }
                }
                top=Mathf.Max(top,game.Feet.Pace);
                yield return null;
            }
            KeyState();
            Report(FormattableString.Invariant($"{(run?"RAN":"WALKED")} at up to {top:F2} m/s to {Off(e,n):F2} m from the mat"));
        }

        void Raise(bool on)
        {
            if(Windowed)
            {
                if(!game.TryGetComponent<HeldView>(out var view)) (view=game.gameObject.AddComponent<HeldView>()).Game=game;
                view.enabled=on;
                return;
            }
            var state=new MouseState();
            InputSystem.QueueStateEvent(Mouse.current,on?state.WithButton(MouseButton.Right):state);
            InputSystem.Update();
        }

        IEnumerator Scan(string what,double east,double north,Func<string> visible)
        {
            yield return AimControl(Spot(east,north));
            Raise(true);
            for(float t=0;t<1.6f;t+=Time.deltaTime) { LookAt(Spot(east,north)); yield return null; }
            var scan=game.Pack.Scanner;
            Verify(scan.Aiming,"detector raised at "+what);
            Report($"SCAN {what}: state {scan.State}, family {scan.Family ?? (scan.Plant.HasValue?"plant record":"none")}, name '{scan.Name}', detail '{scan.Detail}', " +
                FormattableString.Invariant($"{scan.Distance:F2} m. Visible: {visible()}"));
            yield return Snap(what.Replace(' ','-'));
            reading=scan.Family;
            Raise(false);
            yield return null;
        }

        IEnumerator Snap(string label)
        {
            if(string.IsNullOrEmpty(Seen)) yield break;
            yield return new WaitForEndOfFrame();
            var image=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Seen,"openings-"+Role+"-"+label+".png"),image.EncodeToPNG());
            Destroy(image);
        }

        // Wet, level ground where many mats must stand, as near to the captain as there is.
        static bool WetHollow(double fromEast,double fromNorth,out double east,out double north)
        {
            for(int k=0;k<9000;k++)
            {
                double r=60+k*.4,a=k*2.39996323;
                (east,north)=(fromEast+r*Math.Cos(a),fromNorth+r*Math.Sin(a));
                int good=0,bad=0;
                for(int i=-2;i<=2 && bad<8;i++)
                for(int j=-2;j<=2 && bad<8;j++)
                {
                    double x=east+i*1.4,z=north+j*1.4;
                    float y=OceanWorld.IntactHeight(x,z);
                    bool wet=y>1.5f && Habitat.Sample(x,z,y,Vector3.up) is var h && h.Suitable(2) && h.Variety==2 && h.Abundance(2)>.55f && h.Abundance(0)<.5f;
                    if(wet) good++; else bad++;
                }
                if(good>=18 && OceanWorld.TryLand(east,north,out _,out var up) && up.y>.96f) return true;
            }
            east=north=0;
            return false;
        }

        // Who hid since a moment, on this screen and on the other.
        IEnumerator Compare(string what,FloraField flora,double east,double north,double since)
        {
            var mats=flora.MatsForCrewTest(east,north,14);
            var mine=new Dictionary<string,double>();
            foreach(var m in mats) mine[FormattableString.Invariant($"{m.east:F2}/{m.north:F2}")]=m.until>since?m.felt:-1;
            var text=new List<string>();
            foreach(var pair in mine) text.Add(pair.Key+" "+pair.Value.ToString("R",CultureInfo.InvariantCulture));
            Tell(what,string.Join("\n",text));
            string other=null;
            yield return Wait("both have listed the mats "+what,()=>(other=Said(what,!IsHost))!=null);
            int both=0,here=0,there=0,none=0,missing=0;
            double late=0;
            foreach(var line in other.Split('\n'))
            {
                var part=line.Split(' ');
                if(part.Length!=2 || !mine.TryGetValue(part[0],out double own)) { missing++; continue; }
                double theirs=double.Parse(part[1],CultureInfo.InvariantCulture);
                if(own>=0 && theirs>=0) { both++; late=Math.Max(late,Math.Abs(own-theirs)); }
                else if(own>=0) here++;
                else if(theirs>=0) there++;
                else none++;
                if(own>=0!=theirs>=0) Report($"DIFFERS {what}: mat {part[0]} hid only for the {(own>=0==IsHost?"host":"guest")}");
            }
            Report(FormattableString.Invariant($"MATS {what}: {mine.Count} within 14 m, {both} hid on both screens, {here} only here, {there} only there, {none} on neither, {missing} unknown here, at most {late:F2} s apart"));
            Verify(both>0 && here==0 && there==0,"the same mats hid on both screens after the "+what);
        }

        IEnumerator OpeningPair()
        {
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>Find(host)?.Frame.Landed==true && Find(guest)?.Frame.Landed==true && !game.Boarding,240);
            var flora=game.weather.GetComponent<FloraField>();
            Verify(OceanWorld.World==0,"both are on Vesper");
            double e=0,n=0,wait=0;
            yield return Agree("hollow",()=>
            {
                if(!WetHollow(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,out double x,out double z)) throw new InvalidOperationException("No wet hollow near the captain");
                var sun=SunClock.At(x,z,2,BinarySystem.Time);
                double morning=sun.Morning(BinarySystem.Time);
                return new[]{x,z,morning>.2*sun.Light && morning<.6*sun.Light?0:sun.UntilRise(BinarySystem.Time)+.3*sun.Light};
            },d=>(e,n,wait)=(d[0],d[1],d[2]),120);
            Later(wait);
            Report(FormattableString.Invariant($"HOLLOW {e:F1} {n:F1}, clock moved by {wait:F0} s"));
            yield return StandAt(e+(IsHost?-3:3),n);
            if(Windowed) typeof(Inventory).GetField("equipped",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game.Pack,Inventory.Tool.Detector);
            else yield return Tap(Key.Digit3);
            yield return Wait("detector in hand",()=>game.Pack.ScannerEquipped && game.Tools.Visible);
            yield return Wait("mats around",()=>flora.MatsForCrewTest(e,n,4).Count>0,60);
            yield return new WaitForSecondsRealtime(3);
            yield return Sync("hollow");
            yield return Agree("mat",()=>
            {
                (double east,double north) best=default;
                double near=double.MaxValue;
                foreach(var m in flora.MatsForCrewTest(e,n,6))
                {
                    double d=(m.east-e)*(m.east-e)+(m.north-n)*(m.north-n);
                    if(d<near) (near,best)=(d,(m.east,m.north));
                }
                return new[]{best.east,best.north};
            },d=>(e,n)=(d[0],d[1]));
            FloraField.Mat Mat() => flora.MatsForCrewTest(e,n,.05f) is { Count:>0 } found?found[0]:throw new InvalidOperationException("The mat is gone");
            string Lid() { var m=Mat(); return FormattableString.Invariant($"plant {m.hidden:F2} hidden, lid {m.lid:F2} closed"); }
            IEnumerator Stand(string when,double apart)
            {
                yield return StandAt(e+(IsHost?-2.6:apart),n);
                yield return new WaitForSecondsRealtime(1);
                yield return Sync("still-"+when);
                // Longer than any fright after a step and the climb out of it.
                Later(90);
                yield return Wait("all mats stand "+when,()=>flora.MatsForCrewTest(e,n,9).TrueForAll(m=>m.hidden<.01f),20);
                yield return Sync("up-"+when);
            }

            yield return Stand("before the walk",9);
            yield return Scan("mat standing",e,n,Lid);
            if(IsHost) yield return AimControl(Spot(e,n));
            yield return Snap("before");
            yield return Sync("walk");
            double began=BinarySystem.Time;
            if(!IsHost)
            {
                yield return Approach(e,n,2.4f,false);
            }
            else yield return AimControl(Spot(e,n));
            yield return Wait("the mat hides from the guest's steps",()=>Mat().until>began,25);
            var felt=Mat();
            Report(FormattableString.Invariant($"FELT at {felt.felt:F2}, stays down until {felt.until:F2}"));
            yield return Wait("its lid is shut",()=>Mat().lid>.99f,6);
            yield return Snap("after");
            yield return Sync("shut");
            yield return Scan("mat lid shut",e,n,Lid);
            yield return Sync("shut-read");
            yield return Compare("walk",flora,e,n,began);
            yield return LidFromAbove(flora,e,n);

            // A print set by hand has no pace, so only real keys can run.
            if(!Windowed)
            {
                yield return Stand("before the run",15);
                yield return Sync("run");
                began=BinarySystem.Time;
                if(!IsHost)
                {
                    yield return Approach(e,n,5,true);
                }
                yield return Sync("ran");
                yield return new WaitForSecondsRealtime(2);
                yield return Compare("run",flora,e,n,began);
            }

            yield return Burrow(e,n);
            yield return Sync("openings-done");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        // Sedge between the eye and a lid is read first, as it is seen first. So both look
        // down from close by, at one lid after another, until both have read one.
        IEnumerator LidFromAbove(FloraField flora,double e,double n)
        {
            bool read=false;
            for(int k=0;k<6 && !read;k++)
            {
                double x=0,z=0;
                yield return Agree("lid"+k,()=>
                {
                    var shut=flora.MatsForCrewTest(e,n,3).FindAll(m=>m.lid>.99f);
                    shut.Sort((a,b)=>((a.east-e)*(a.east-e)+(a.north-n)*(a.north-n)).CompareTo((b.east-e)*(b.east-e)+(b.north-n)*(b.north-n)));
                    if(shut.Count<=k) throw new InvalidOperationException($"No lid of {shut.Count} could be read by both");
                    return new[]{shut[k].east,shut[k].north};
                },d=>(x,z)=(d[0],d[1]));
                yield return StandAt(x+(IsHost?-.7:.7),z);
                yield return Sync("above"+k);
                yield return Scan("lid from above "+k,x,z,()=>flora.MatsForCrewTest(x,z,.05f) is { Count:>0 } m?
                    FormattableString.Invariant($"plant {m[0].hidden:F2} hidden, lid {m[0].lid:F2} closed"):"no mat");
                Tell("read"+k,reading==HandheldScanner.FloraFamily?"1":"0");
                string other=null;
                yield return Wait("both have read lid "+k,()=>(other=Said("read"+k,!IsHost))!=null);
                read=other=="1" && Said("read"+k,IsHost)=="1";
            }
            Verify(read,"both players read a shut lid");
        }

        IEnumerator Burrow(double e,double n)
        {
            var colonies=game.Fauna.Colonies;
            // A town of its own is rare within a walk of two berths. Both players found the same one.
            for(int k=0;k<8 && colonies.Count==0;k++)
            {
                double a=k*Math.PI/4;
                colonies.Clear();
                colonies.Settle(new LifeSite{East=e+70*Math.Cos(a),North=n+70*Math.Sin(a),Kind=LifeStation.Den,Species=FaunaKinds.Stonepip});
                for(double until=now+6;now<until && colonies.Count==0;) yield return null;
            }
            Verify(colonies.Count>0,"a Stonepip town");
            var town=colonies[0];
            int hole=-1;
            double wait=0,key=0;
            yield return Agree("hole",()=>
            {
                for(int h=0;h<town.holes && hole<0;h++) if(!town.lost[h]) hole=h;
                return new[]{hole,town.sun.UntilSet(BinarySystem.Time)+2400,town.key,town.east+town.hole[hole].x,town.north+town.hole[hole].y};
            },d=>(hole,wait,key,e,n)=((int)d[0],d[1],d[2],d[3],d[4]));
            Verify(key==town.key && Math.Abs(town.east+town.hole[hole].x-e)+Math.Abs(town.north+town.hole[hole].y-n)<.001,"both players have the same burrow");
            string Plug() => FormattableString.Invariant($"plug {ColonyField.Stopped(town,hole,LifeClock.Now):F2} closed");
            foreach(string when in new[]{"day","night"})
            {
                if(when=="night") Later(wait);
                yield return StandAt(e+(IsHost?-2.6:2.6),n);
                yield return new WaitForSecondsRealtime(8);
                yield return Sync("hole-"+when);
                yield return Scan("burrow by "+when,e,n,Plug);
                yield return Sync("hole-read-"+when);
            }
        }
    }

    // Holds the detector to the eye in a window, before anything reads the button in a frame.
    [DefaultExecutionOrder(-1000)]
    public sealed class HeldView : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly FieldInfo at=typeof(Expedition).GetField("zoomFrame",Any), on=typeof(Expedition).GetField("zoomed",Any);
        internal Expedition Game;
        void Update()
        {
            at.SetValue(Game,Time.frameCount);
            on.SetValue(Game,true);
        }
    }

    public sealed partial class FloraField
    {
        internal struct Mat { public double east,north,felt,until; public float hidden,lid; }

        internal List<Mat> MatsForCrewTest(double e,double n,float reach)
        {
            var found=new List<Mat>();
            var layer=layers[2];
            if(!Foraging) return found;
            foreach(var patch in layer.patches)
            {
                if(patch.count==0 || !patch.shy) continue;
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    double x=patch.x*(double)layer.side+plant.root.x,z=patch.z*(double)layer.side+plant.root.z;
                    if(!plant.shy || (x-e)*(x-e)+(z-n)*(z-n)>reach*reach) continue;
                    float hidden=Shy.Hidden(in plant,in sun,game.EcologyTime);
                    found.Add(new Mat{east=x,north=z,felt=plant.felt,until=plant.until,hidden=hidden,lid=Shy.Lid(hidden)});
                }
            }
            return found;
        }
    }
}
