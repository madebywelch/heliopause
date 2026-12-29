#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug=UnityEngine.Debug;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // In out of the rain, with real keys, until a glove has wiped the visor.
    // HELIOPAUSE_LOOK_VIEWS=wipe-ship, wipe-home, wipe-hands or wipe-cost.
    public static partial class HomeViews
    {
        static Action<string> save;
        static VisorWipe Wipe => (VisorWipe)typeof(HeldTools).GetField("wipe",Hidden).GetValue(game.Tools);

        public static IEnumerator Wipes(Expedition owner,string views,Action<string> picture,Func<int,IEnumerator> wait,Action<Key[]> keys,Action<float,float> look,Action<Vector3,float> stand)
        {
            (game,only,save,frames,press,face,place)=(owner,views,picture,wait,keys,look,stand);
            Ledger.Provision(0,50000);
            if(only.StartsWith("touch",StringComparison.Ordinal)) { yield return Touches(); yield break; }
            if(Wanted("wipe-ship")) yield return IntoShip();
            if(Wanted("wipe-home") || Wanted("wipe-hands") || Wanted("wipe-cost")) yield return IntoHome();
        }

        // HELIOPAUSE_LOOK_VIEWS=touch. A hand at the plates of Kestrel's doors, frame by
        // frame, with the gap from the fingertips to the glass. Then he walks on at once.
        static IEnumerator Touches()
        {
            Require(game.Hull==ShipType.Kestrel,"aboard Kestrel");
            if(only=="touch-controls")
            {
                var arch=Array.Find(KestrelPlates.All,p=>p.name=="Arch port");
                var lamp=new ShipPlan.Panel{ position=arch.center-Vector3.right*(TouchPlate.Pitch*.5f),normal=arch.normal };
                var console=new Vector3(0,.045f,-8.48f);
                var power=new ShipPlan.Panel{ position=new(.166f,1.341f,-9.210f-TouchPlate.Proud),normal=Vector3.forward };
                yield return Touch("touch-lamp",new(-1.27f,.045f,-.49f),lamp,()=>game.systems.IsOn("Galley"),false);
                yield return Touch("touch-isolator",console,KestrelPlates.Isolator[0],()=>game.Bay.Isolated,false);
                yield return Touch("touch-reactor",console,power,()=>game.Power.Reactor.Enabled,false);
                yield return Touch("touch-leave",console,power,()=>game.Power.Reactor.Enabled,true);
                Require(missed==0,$"every control answers, {missed} misses");
                yield break;
            }
            var hatch=new Vector3(1.55f,.045f,-3.25f);
            if(only=="touch-mate")
            {
                // A friend at the hatch, at the moment his glove lies on the plate.
                var mate=new CrewSuit(game,1);
                var plate=BoardingSteps.HatchPanels[0];
                var way=Vector3.ProjectOnPlane(plate.position-hatch,Vector3.up);
                Stand(new Vector3(.55f,.045f,-2.55f));
                yield return frames(30);
                yield return Aim(new Vector3(1.95f,1.1f,-2.75f));
                for(int i=0;i<40;i++)
                {
                    mate.Show(hatch,Quaternion.LookRotation(way),5,Vector3.zero,false,false,1/60f,default,false,default,false,0,
                        touch:new CrewTouch.Reach{ At=plate.position+plate.normal*TouchPlate.Proud,Outward=plate.normal,Raised=1 });
                    yield return frames(1);
                }
                save("touch-mate");
                mate.Dispose();
                yield break;
            }
            var bay=new Vector3(1.05f,.045f,-4.52f);
            yield return Touch("touch-hatch-suit",hatch,BoardingSteps.HatchPanels[0],()=>game.HatchRequested,false);
            yield return Touch("touch-bay-suit",bay,KestrelPlates.Engineering[0],()=>game.Bay.Door.Open,false);
            yield return Touch("touch-wet-suit",new Vector3(-.32f,.045f,-2.25f),KestrelPlates.Washroom[0],()=>game.joinery.WetOpen,false);
            typeof(Inventory).GetField("equipped",Hidden).SetValue(game.Pack,Tool.Monocular);
            yield return Touch("touch-left-suit",bay,KestrelPlates.Engineering[0],()=>game.Bay.Door.Open,false);
            Expect(game.Tools.Current==Tool.Monocular,"the right hand keeps its tool");
            typeof(Inventory).GetField("equipped",Hidden).SetValue(game.Pack,Tool.None);
            game.Wear(Outfit.None);
            yield return Touch("touch-hatch-bare",hatch,BoardingSteps.HatchPanels[0],()=>game.HatchRequested,false);
            yield return Touch("touch-walk",new Vector3(1.05f,.045f,-4.52f),KestrelPlates.Engineering[0],()=>game.Bay.Door.Open,true);
            Require(missed==0,$"every hand and door as it should, {missed} are not");
        }

        // One run shows every fault, not only the first.
        static int missed;
        static void Expect(bool ok,string what)
        {
            if(!ok) missed++;
            Debug.Log($"LOOK touch {(ok?"PASS":"MISS")} {what}");
        }

        static IEnumerator Touch(string label,Vector3 feet,ShipPlan.Panel panel,Func<bool> wide,bool leave)
        {
            var hand=game.Tools.Touch;
            object Field(string name) => typeof(TouchHand).GetField(name,Hidden).GetValue(hand);
            Stand(feet);
            yield return frames(30);
            yield return Aim(panel.position);
            yield return frames(20);
            yield return Aim(panel.position);
            bool was=wide();
            Debug.Log($"LOOK {label} open {was}, prompt {game.Prompt}, eye {game.eyes.transform.position:F2}");
            press(new[]{Key.E});
            int answered=-1;
            float nearest=1, deepest=1;
            for(int i=0;i<30;i++)
            {
                yield return frames(1);
                if(i==0) { Expect(hand.Active,$"{label}: the hand starts with the key"); press(leave?new[]{Key.S}:Array.Empty<Key>()); }
                if(leave && i==1) face(game.transform.eulerAngles.y+150,0);
                if(answered<0 && wide()!=was) answered=i;
                if(!hand.Active) { Debug.Log($"LOOK {label} let go at frame {i}"); break; }
                var arm=(CellHands.Hand)Field("arm");
                var into=-panel.normal;
                var tip=arm.Mount.TransformPoint((Vector3)typeof(TouchHand).GetMethod("Foremost",Hidden).Invoke(hand,new object[]{arm.Mount.InverseTransformDirection(into),arm.Side}));
                float gap=Vector3.Dot(panel.position+panel.normal*TouchPlate.Proud-tip,into);
                nearest=Mathf.Min(nearest,Mathf.Abs(gap));
                deepest=Mathf.Min(deepest,gap);
                Debug.Log(FormattableString.Invariant($"LOOK {label} {i:00} side {arm.Side} gap {gap*1000:F1} mm, shoulder to wrist {(arm.Grip.Wrist.position-arm.Grip.Elbow.parent.position).magnitude:F2}, open {wide()}"));
                if(i is 2 or 5 or 11) save($"{label}-{i:00}");
            }
            press(Array.Empty<Key>());
            Expect(answered>0,$"{label}: answers at frame {answered}");
            if(!leave) Expect(nearest<.003f && deepest>-.002f,$"{label}: touches, {nearest*1000:F1} mm, deepest {deepest*1000:F1} mm");
            yield return frames(45);
        }

        // Every frame while the arm is up, then the glass as it dries.
        static IEnumerator Film(string label,float patience,float side=0)
        {
            var visor=game.Visor;
            float wait=0;
            bool due=false;
            while(!Wipe.Active && wait<patience) { yield return frames(1); wait+=1/30f; due|=visor.Wiping; }
            Require(Wipe.Active && (due || wait==0),$"{label}: a hand comes up after {wait:F1} s, due first {due}, water {visor.Wetness:F2}, dry {visor.Dry:F1} s");
            Require(side==0 || Wipe.Side==side,$"{label}: it is the free one, {Wipe.Side}");
            float began=Time.time;
            for(int i=0;Wipe.Active && i<60;i++) { if(i==10) press(Array.Empty<Key>()); save($"{label}-{i:00}"); yield return frames(1); }
            Require(Time.time-began is >.8f and <1.5f,$"{label}: up, across and down in {Time.time-began:F2} s");
            Require(!visor.Wiping && visor.Wetness>.25f,$"{label}: the hand is gone and the rest of the glass is still wet, {visor.Wetness:F2}");
            yield return frames(4);
            save(label+"-done");
            float next=1/30f*4;
            foreach(int s in new[]{5,10,20})
            {
                while(next<s) { yield return frames(1); next+=1/30f; Require(!Wipe.Active,"once is enough"); }
                save($"{label}-after{s}");
                Debug.Log(FormattableString.Invariant($"LOOK {label} {s} s later water {visor.Wetness:F2}"));
            }
        }

        static IEnumerator Soak(float yaw,WeatherPreset sky=WeatherPreset.Squall)
        {
            Require(game.weather.DebugPanel.Set(game,sky),"it rains");
            face(yaw,0);
            for(int i=0;i<420;i++) { yield return frames(1); Require(!Wipe.Active,"no hand in the rain"); }
            Require(game.Visor.Wetness>.35f && game.Outside,$"the glass is wet, {game.Visor.Wetness:F2}");
        }

        static IEnumerator IntoShip()
        {
            place(new Vector3(8.5f,0,KestrelWalk.Entrance),270);
            yield return Soak(270,WeatherPreset.Rain);
            save("wipe-ship-before");
            press(new[]{Key.W});
            string said="";
            for(int i=0;i<500 && game.Outside;i++)
            {
                Look(new Vector3(1,1.35f,KestrelWalk.Entrance));
                if(game.Prompt!=said) Debug.Log($"LOOK wipe prompt {said=game.Prompt} at {game.transform.position:F2}");
                if(said.Contains("Open hatch")) { press(Array.Empty<Key>()); yield return Tap(Key.E); yield return frames(40); press(new[]{Key.W}); }
                yield return frames(1);
            }
            for(int i=0;i<12;i++) yield return frames(1);
            press(Array.Empty<Key>());
            Require(!game.Outside,$"aboard at {game.transform.position:F2}, suit {game.OnSuit}");
            yield return Film("wipe-ship",4);
        }

        static IEnumerator IntoHome()
        {
            Clear();
            BinarySystem.Reset(0);
            var anchor=Find(2,2,1.3f);
            HomeSite site=null;
            Room(ref site,anchor,0,1,0,1,new Dictionary<ushort,HomeKind>{ [K(1,0,0,2)]=HomeKind.Door, [K(1,2,0,2)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.AirUnit,new Vector3(0,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(1.5f,0,4.2f),180,HomeMount.Floor);
            Fill(site,9);
            var outside=World(site,new Vector3(3,0,-4.2f));
            var inside=World(site,new Vector3(3,.05f,1));
            place(outside,0);
            yield return Settle(90);
            float yaw=anchor.Heading;
            if(Wanted("wipe-home"))
            {
                yield return Soak(yaw);
                Look(World(site,new Vector3(3,1.4f,3)));
                yield return frames(3);
                save("wipe-home-before");
                yield return Aim(World(site,new Vector3(3,1.2f,-1.5f)));
                press(new[]{Key.W});
                for(int i=0;i<300 && !Wipe.Active && game.Home.Into(site,game.transform.position).z<1.2f;i++)
                {
                    Look(World(site,new Vector3(3,1.4f,4)));
                    if(game.Prompt.Contains("Open door")) { press(Array.Empty<Key>()); yield return Tap(Key.E); yield return frames(25); press(new[]{Key.W}); }
                    yield return frames(1);
                }
                Require(game.Home.Into(site,game.transform.position).z>-1.5f && game.Home.Indoors,$"through the door on foot, {game.Home.Into(site,game.transform.position):F2}");
                yield return Film("wipe-home",4);
            }
            if(Wanted("wipe-hands"))
            {
                // A fuel cell takes both hands. The wipe waits until it is down.
                yield return Again(outside,yaw);
                var cell=game.Cells.Ledger.All[0];
                Require(game.Cells.Ledger.Take(cell.Id,cell.Revision,game.FreightPeer) && game.Cells.Held!=null,"a cell in hand");
                Stand(inside);
                for(int i=0;i<120;i++) { yield return frames(1); Require(!Wipe.Active && !game.Visor.Wiping,"both hands are busy"); }
                save("wipe-hands-cell");
                var spot=new FuelCell { Place=CellPlace.Ground, World=OceanWorld.World, East=anchor.East+30, North=anchor.North };
                cell=game.Cells.Held;
                Require(game.Cells.Ledger.SetDown(cell.Id,cell.Revision,game.FreightPeer,spot),"down again");
                yield return Film("wipe-hands-after",3);

                // So does a case.
                yield return Again(outside,yaw);
                Require(CourierManifest.CargoFixture.RestorePickup(game,(OceanWorld.World+1)%OceanWorld.WorldCount,FreightKind.Dispatch),"an order");
                var job=game.Freight.Focus;
                (job.Carrier,job.Stage)=(game.FreightPeer,FreightStage.Carried);
                Stand(inside);
                bool held=true;
                for(int i=0;i<150;i++) { yield return frames(1); held&=game.Tools.Carrying; Require(!Wipe.Active && !game.Visor.Wiping,"both hands are on the case"); }
                Require(held,"the case is in hand all the time");
                save("wipe-hands-case");
                (job.Carrier,job.Stage)=(-1,FreightStage.Pickup);

                // The scanner is in the right hand, so the left one comes up.
                yield return Again(outside,yaw);
                game.Pack.Reset();
                yield return Tap(Key.Digit1);
                Require(game.Tools.Current is not (Tool.None or Tool.Builder),"a tool in the right hand, "+game.Tools.Current);
                Stand(inside);
                yield return Film("wipe-left",4,-1);
                yield return Tap(Key.Digit1);
                Require(game.Tools.Current==Tool.None,"hands empty");

                // A tool drawn halfway takes the hand off the glass. Chance picks
                // the hand, so ask until it is the right one.
                for(int turn=0;turn<8;turn++)
                {
                    yield return Again(outside,yaw);
                    Require(game.Tools.Current==Tool.None,"hands empty");
                    Stand(inside);
                    for(int i=0;i<120 && !Wipe.Active;i++) yield return frames(1);
                    Require(Wipe.Active,"another wipe");
                    if(Wipe.Side<0) { while(Wipe.Active) yield return frames(1); continue; }
                    yield return frames(14);
                    press(new[]{Key.Digit1});
                    int n=0;
                    while(game.Tools.Current==Tool.None && n<30) { yield return frames(1); press(Array.Empty<Key>()); n++; }
                    Require(!Wipe.Active && !game.Visor.Wiping && n<9,$"the tool is in hand after {n} frames and the wipe is over");
                    yield return frames(8);
                    save("wipe-hands-tool");
                    yield return Tap(Key.Digit1);
                    break;
                }
            }
            if(Wanted("wipe-cost"))
            {
                yield return Again(outside,yaw);
                Stand(inside);
                yield return Price();
            }
            Clear();
            yield return frames(5);
        }

        static IEnumerator Again(Vector3 outside,float yaw)
        {
            yield return frames(3);
            while(Wipe.Active || game.Visor.Wiping) yield return frames(1);
            place(outside,yaw);
            yield return frames(5);
            yield return Soak(yaw);
            yield return frames(240);
        }

        // The hand on the main thread, and the glass over and over on the graphics card.
        static IEnumerator Price()
        {
            double Ticks(int n,out long bytes)
            {
                game.Tools.Tick(0);
                long heap=GC.GetAllocatedBytesForCurrentThread();
                var clock=Stopwatch.StartNew();
                for(int i=0;i<n;i++) game.Tools.Tick(0);
                double ms=clock.Elapsed.TotalMilliseconds/n;
                bytes=(GC.GetAllocatedBytesForCurrentThread()-heap)/n;
                return ms;
            }
            yield return frames(2);
            double idle=Ticks(2000,out long still);
            for(int i=0;i<120 && !Wipe.Active;i++) yield return frames(1);
            for(int i=0;i<17;i++) yield return frames(1);
            Require(Wipe.Active,"halfway across");
            double busy=Ticks(2000,out long moving);
            Debug.Log(FormattableString.Invariant($"LOOK wipe main thread {idle:F4} ms idle, {busy:F4} ms with the hand up, {still} and {moving} bytes a frame"));
            Time.timeScale=0;
            var visor=game.Visor;
            yield return frames(3);
            // Others work on this machine and one glass is too quick to time. So
            // two hundred are drawn at once and only the quickest set counts.
            var pass=typeof(Visor).GetField("pass",Hidden).GetValue(visor);
            var glass=(Material)pass.GetType().GetField("Glass",Hidden).GetValue(pass);
            // By turns into two pictures. In one, this card would only shade the last.
            RenderTexture target=new(1920,1080,0,RenderTextureFormat.RGB111110Float), other=new(1920,1080,0,RenderTextureFormat.RGB111110Float);
            var dot=new Texture2D(1,1,TextureFormat.RGBAFloat,false);
            Vector4 arc=glass.GetVector("_VisorPath"), swipe=glass.GetVector("_VisorSwipe"), state=glass.GetVector("_VisorState");
            var best=new[]{double.PositiveInfinity,double.PositiveInfinity,double.PositiveInfinity};
            const int times=200;
            for(int round=0;round<150;round++)
            {
                int kind=round%3; // halfway across, only wet, dry
                glass.SetVector("_VisorPath",kind==0?arc:default);
                glass.SetVector("_VisorSwipe",kind==0?swipe:default);
                glass.SetVector("_VisorState",new Vector4(state.x,kind==2?0:state.y,state.z,state.w));
                using var draw=new UnityEngine.Rendering.CommandBuffer();
                draw.SetGlobalTexture("_BlitTexture",Texture2D.grayTexture);
                draw.SetGlobalVector("_BlitScaleBias",new Vector4(1,1,0,0));
                for(int i=0;i<times;i++)
                {
                    draw.SetRenderTarget(i%2==0?other:target);
                    draw.DrawProcedural(Matrix4x4.identity,glass,1,MeshTopology.Triangles,3);
                }
                var before=RenderTexture.active;
                RenderTexture.active=target;
                dot.ReadPixels(new Rect(0,0,1,1),0,0);
                var clock=Stopwatch.StartNew();
                Graphics.ExecuteCommandBuffer(draw);
                RenderTexture.active=target;
                dot.ReadPixels(new Rect(0,0,1,1),0,0);
                best[kind]=Math.Min(best[kind],clock.Elapsed.TotalMilliseconds/times);
                RenderTexture.active=before;
                yield return frames(1);
            }
            Debug.Log(FormattableString.Invariant($"LOOK wipe graphics at 1080p {best[0]:F4} ms for the glass halfway across, {best[1]:F4} only wet, {best[2]:F4} dry"));
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(other);
            UnityEngine.Object.Destroy(dot);
            Time.timeScale=1;
        }
    }
}
#endif
