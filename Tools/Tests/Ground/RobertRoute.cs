#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class HomeViews
    {
        // Stop a failed leg without losing the rest of the timed playthrough.
        static IEnumerator TryLeg(string label,IEnumerator leg)
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(leg);
            Note($"begin {label}");
            while(stack.Count>0)
            {
                var step=stack.Peek();
                try
                {
                    if(!step.MoveNext()) { stack.Pop(); continue; }
                }
                catch(InvalidOperationException ex)
                {
                    Note($"stopped {label}: {ex.Message}");
                    Snap("stopped-"+label);
                    press(Array.Empty<Key>());
                    Pointer(false);
                    break;
                }
                if(step.Current is IEnumerator child) stack.Push(child);
                else yield return step.Current;
            }
            State("after "+label);
            if(game.Pack.Open) yield return Tap(Key.Tab);
            yield return HandsFree();
        }

        static IEnumerator PlayFor(float seconds,Func<bool> done=null,params Key[] keys)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while(Time.realtimeSinceStartupAsDouble<end && !(done?.Invoke()??false))
            {
                press(keys);
                yield return frames(1);
            }
            press(Array.Empty<Key>());
            yield return frames(2);
        }

        static IEnumerator RobertRoute()
        {
            yield return StartAtTitle();
            State("Continue");
            Require(game.Poor && !game.AtTitle && Lumps(Matter.Graphite)==14 && Lumps(Matter.Quartz)==10 &&
                Lumps(Matter.Iron)==19 && Ledger.Stock(0)==180 && Home1==null,"minute 15 cargo restored");
            yield return HandsFree();
            yield return Go("back with graphite",()=>new Vector3(17,0,-3),1.5f);
            if(Flat(game.transform.position,Yard1)>25)
                yield return Go("return via steps",()=>Yard1,2);
            bool oil=only=="home-hour-oil";
            yield return TryLeg("shelter",FirstShelter());
            if(Home1!=null && Home1.Has(HomeKind.Furnace))
            {
                if(oil) yield return TryLeg("early-oil",SeepVisit(false));
                if(Home1.Cable.Plugged)
                    yield return Wait("glass",()=>Bars(Substance.Glass)>0,180);
                yield return TryLeg("bars",Empty());
                yield return Leave();
                yield return Tap(Key.F1);
                if(game.Reading && game.Book.Page==null)
                {
                    foreach(char c in "stock")
                    {
                        InputSystem.QueueTextEvent(Keyboard.current,c);
                        yield return PlayFor(.2f);
                    }
                    Snap("stock-search");
                    yield return Tap(Key.Enter);
                }
                yield return PlayFor(6);
                Note($"Almanac open {game.Reading}, page '{game.Book?.Page?.name}'");
                Snap("almanac");
                if(game.Reading) yield return Tap(Key.F1);
                yield return TryLeg("stock",CheckPress());
            }
            yield return TryLeg("printer",VisitPrinter());
            if(oil)
            {
                yield return TryLeg("fill",SeepVisit(true));
                yield return TryLeg("iron",MoreIron());
            }
            yield return TryLeg("flight",FlySwift());
            Require(!game.Hovering && !game.InOrbit && !game.Lost,"on ground for prospecting");
            if(game.Seat==Expedition.Station.Helm) yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            yield return Aim(Hatch1);
            yield return PlayFor(2);
            Note($"at hatch after flight '{game.Prompt}', hull {game.damage.Integrity:F1}");
            Snap("after-flight");
            if(game.damage.Integrity<100) yield return PlayFor(6,null,Key.F);
            Require(game.Outside,"outside for prospecting");
            yield return Tap(Key.M);
            yield return PlayFor(5);
            Snap("second-map");
            yield return Tap(Key.M);
            // Continue can restore a mooring off the exact survey lattice. Use
            // the original survey marks even when the ship has moved away.
            var marks=LandingSite.Showings(null).GroupBy(m=>m.name).Select(group=>group.OrderBy(m=>
                Flat(Ground(m.latitude*OceanWorld.Radius,m.longitude*OceanWorld.Radius),Vector3.zero)).First())
                .OrderBy(m=>m.name=="Copper"?0:m.name=="Quartz"?1:2).ToArray();
            Require(marks.Length>0,"survey marks");
            for(int trip=0;;trip++)
            {
                var mark=marks[trip%marks.Length];
                var target=Ground(mark.latitude*OceanWorld.Radius,mark.longitude*OceanWorld.Radius);
                Note($"trip {trip+1}, {mark.name} at {target:F1}");
                yield return TryLeg(mark.name,Prospect(Enum.Parse<Matter>(mark.name),target));
            }
        }

        static IEnumerator CheckPress()
        {
            yield return DrawBuilder();
            yield return Take(HomeKind.Press);
            yield return Aim(game.transform.position+game.transform.forward*4);
            yield return PlayFor(4);
            Note($"press {game.Build.Ready} '{game.Build.Card}' '{game.Build.Note}' '{game.Build.Keys}'");
            Snap("press-stock");
        }

        static IEnumerator MoreIron()
        {
            var near=new List<Lode>();
            double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
            Strata.Near(0,e,n,300,near);
            // Continue restores the ship position, without surveying a new clearing.
            var iron=Reef(near,e,n,Matter.Iron,out float far,out _);
            Require(float.IsFinite(far),"iron near the Swift");
            yield return Go("more iron",()=>iron,2.6f,true,90);
            if(Flat(game.transform.position,iron)<8) yield return Dig(Matter.Iron,Lumps(Matter.Iron)+12);
            yield return HandsFree();
            yield return Go("loaded return",()=>Yard1,2,true,120);
        }

        static IEnumerator SeepVisit(bool fill)
        {
            var bed=game.Drill.Finder.First;
            Require(bed.Seep,"starter seep");
            Vector3 Vent()=>Ground(bed.East+4,bed.North+4);
            yield return Go("wet centre",Vent,1.4f,false,30);
            yield return Aim(Vent());
            yield return PlayFor(3);
            Note($"seep {Flat(game.transform.position,Vent()):F1} m, '{game.Prompt}'");
            Snap(fill?"late-seep":"early-seep");
            if(!fill)
            {
                yield return Go("crate site",()=>Yard1,1.9f,false,20);
                yield break;
            }
            int slot=game.Pack.CanisterSlot;
            Require(slot>=0,"canister on belt");
            if(game.Pack.Held!=Tool.Canister) yield return Tap(Key.Digit1+slot);
            yield return Aim(Vent());
            yield return PlayFor(1);
            Pointer(true);
            yield return PlayFor(25,()=>game.Pack.Store.Slots[slot].OilLevel>=1);
            Pointer(false);
            Note($"oil {game.Pack.Store.Slots[slot].Charge} g, '{game.Prompt}'");
            Snap("first-can");
            yield return Tap(Key.Digit1+slot);
        }

        static IEnumerator CheckPad()
        {
            yield return DrawBuilder();
            yield return Take(HomeKind.Pad);
            var foot=game.transform.position;
            // If the ship and shelter crowd the first circle, try farther out.
            for(int i=0;i<24;i++)
            {
                var turn=Quaternion.Euler(0,i*30,0);
                float reach=i<12?3:9;
                var start=foot+turn*new Vector3(-3,0,reach);
                var end=foot+turn*new Vector3(3,0,reach+6);
                yield return Aim(start);
                yield return frames(5);
                if(!game.Build.Aimed) continue;
                Note($"pad '{game.Build.Card}' '{game.Build.Note}', stock {Ledger.Stock(0)}");
                yield return Push();
                for(int k=1;k<=30;k++) { Look(Vector3.Lerp(start,end,k/30f)); yield return frames(1); }
                yield return PlayFor(1);
                Note($"drag {i}, {game.Build.Why} '{game.Build.Note}'");
                if(game.Build.Ready) Snap("pad-drag");
                Pointer(false);
                yield return PlayFor(1);
                if(Ledger.Sites.Any(site=>site.Has(HomeKind.Pad))) break;
            }
            Note($"pad outlines {Ledger.Sites.Sum(site=>site.Pads.Count)}, stock {Ledger.Stock(0)}");
            Require(Ledger.Sites.Any(site=>site.Has(HomeKind.Pad)),"pad outline placed");
        }

        static IEnumerator CheckCharger()
        {
            yield return DrawBuilder();
            yield return Take(HomeKind.Charger);
            for(int i=0;i<12;i++)
            {
                yield return Aim(game.transform.position+Quaternion.Euler(0,i*30,0)*Vector3.forward*4);
                yield return frames(5);
                if(game.Build.Ready || game.Build.Why==HomeRefusal.Stock) break;
            }
            Note($"robot '{game.Build.Card}' '{game.Build.Note}'");
            yield return Click();
            yield return PlayFor(2);
        }

        static IEnumerator VisitPrinter(Tool product=Tool.Canister)
        {
            yield return In();
            Require(MakerPlaces.Of(game.Hull,out var pose),"Swift printer");
            yield return Go("printer",()=>pose.position+pose.forward*1.1f,.45f,false,15,true);
            yield return Aim(pose.position+pose.up*.33f+pose.forward*.2f);
            yield return Tap(Key.E);
            yield return PlayFor(5);
            string stage=product==Tool.Lamp?"lamp-printer":only=="home-quest"?"after-steel":"after-glass";
            Note($"{stage}, printer open {game.Pack.Printer!=null}");
            Snap(stage);
            if(only is "home-hour-oil" or "home-quest")
            {
                Require(game.Pack.Printer!=null,"printer page");
                // Click the displayed row, including the printer's reordered Next suggestion.
                var rows=(List<int>)typeof(Instruments).GetField("prints",System.Reflection.BindingFlags.Instance|
                    System.Reflection.BindingFlags.NonPublic).GetValue(game.GetComponent<Instruments>());
                int recipe=Heliopause.Print.Row(product);
                int index=rows.IndexOf(recipe-1);
                Require(index>=0,product+" recipe visible");
                var page=typeof(Instruments).GetField("printTop",System.Reflection.BindingFlags.Instance|
                    System.Reflection.BindingFlags.NonPublic);
                int Top()=>(int)page.GetValue(game.GetComponent<Instruments>());
                for(int i=0;i<rows.Count && index>=Top()+7;i+=7)
                    yield return Choose(new Vector2(795,485));
                Require(index>=Top() && index<Top()+7,product+" on current printer page");
                yield return Choose(new Vector2(745,106+(index-Top())*54));
                yield return PlayFor(2);
                Snap(product+"-recipe");
                yield return Choose(new Vector2(998,688));
                Require(game.Goods.State.Recipe==recipe,"Print starts "+product);
                yield return Wait(product.ToString(),()=>game.Goods.State.Finished,90);
                Require(game.Goods.State.Finished,"finished "+product);
                if(only=="home-quest")
                {
                    var quest=product==Tool.Lamp?Quest.Lamp:Quest.SeatOrCanister;
                    var plan=game.QuestText((int)quest);
                    Require(!game.QuestDone(quest) && plan.Checked(1) && !plan.Checked(2) &&
                        plan.Current==plan.Steps[2],"printer waits for Take "+product);
                }
                yield return Choose(new Vector2(998,688));
                yield return PlayFor(2);
            }
            if(game.Pack.Printer!=null) yield return Tap(Key.Tab);
        }

        static IEnumerator Helm1()
        {
            if(game.Outside) yield return In();
            if(game.SideHatchOpen)
            {
                yield return Go("lobby",()=>Lobby-game.Hull.Side.Out*.9f,.25f,false,5,true);
                yield return Aim(Hatch1);
                yield return Tap(Key.E);
                yield return PlayFor(2);
            }
            var chair=game.Hull.Deck.Helm;
            var door=new Vector3(-.10f,1,1.13f);
            yield return Go("helm door",()=>door-Vector3.forward*.65f,.18f,false,4,true);
            yield return Aim(door);
            for(int i=0;i<80 && !game.Prompt.Contains("Take the helm");i++)
            {
                if(game.Prompt.Contains("Open door to the helm"))
                {
                    Note($"opening helm door from {game.transform.position:F2}");
                    yield return Tap(Key.E);
                    yield return PlayFor(1.5f);
                    yield return Go("through helm door",()=>door+Vector3.forward*.47f,.18f,false,4,true);
                    Note($"through at {game.transform.position:F2}");
                    yield return Aim(chair+Vector3.up);
                    continue;
                }
                face((i%10-7)*15,5+15*(i/10%4));
                yield return frames(3);
            }
            Require(game.Prompt.Contains("Take the helm"),$"found helm at {chair}, prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return PlayFor(3);
            Require(game.Seat==Expedition.Station.Helm,"took helm");
        }

        static IEnumerator FlySwift()
        {
            yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            double lat=game.Latitude,lon=game.SurfaceAngle;
            double Distance()=>OceanWorld.Radius*Math.Sqrt(Math.Pow(game.Latitude-lat,2)+Math.Pow((game.SurfaceAngle-lon)*Math.Cos(lat),2));
            yield return PlayFor(25,()=>game.Hovering && game.Local.Clearance>75,Key.Space);
            Note($"lift at {game.Altitude:F0}, hovering {game.Hovering}, engine {game.EngineOn}, clearance {game.Local.Clearance:F1}");
            Require(game.Hovering && game.Local.Clearance>10,"lifted");
            yield return PlayFor(6,null,Key.W);
            yield return PlayFor(20,()=>game.PilotVelocity.magnitude<2,Key.X);
            Note($"crossing {Distance():F0} m, clearance {game.Local.Clearance:F1}, speed {game.PilotVelocity.magnitude:F1}");
            Snap("crossing");
            yield return TouchDown(Distance);
            Require(!game.Hovering && !game.Lost && Distance()>30,"landed away from start");
        }

        static IEnumerator TouchDown(Func<double> distance=null)
        {
            if(!game.GearDown) yield return Tap(Key.L);
            for(int i=0;i<(distance==null?350:100) && game.Hovering;i++)
            {
                float h=game.Local.Clearance;
                float speed=distance==null && h>180?32:h>60?12:h>12?5:1.6f;
                if(game.VerticalSpeed < -speed) yield return PlayFor(.25f,null,Key.X);
                else yield return PlayFor(.25f,null,Key.C);
            }
            yield return PlayFor(3);
            string far=distance==null?"":$" {distance():F0} m";
            Note($"arrival{far}, hovering {game.Hovering}, clearance {game.Local.Clearance:F1}, hull {game.damage.Integrity:F1}");
            Snap("touchdown");
        }

        static IEnumerator Prospect(Matter ore,Vector3 target)
        {
            yield return Go(ore.ToString(),()=>target,2.7f);
            if(Flat(target,game.transform.position)<10)
            {
                yield return Dig(ore,Lumps(ore)+8);
                State("more "+ore);
                yield return HandsFree();
            }
            if(Home1!=null && Home1.Has(HomeKind.Furnace))
            {
                yield return Go("return to furnace",()=>World(Home1,Vector3.zero),5);
                if(Flat(game.transform.position,World(Home1,Vector3.zero))<12)
                {
                    yield return Stoke();
                    yield return Leave();
                    yield return TryLeg("robot with bars",CheckCharger());
                }
            }
            yield return Go("back to Swift",()=>Yard1,2);
        }
    }
}
#endif
