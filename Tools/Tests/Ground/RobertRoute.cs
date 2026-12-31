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
            if(oil) yield return TryLeg("pad",CheckPad());
            yield return TryLeg("printer",VisitPrinter());
            if(oil)
            {
                yield return TryLeg("fill",SeepVisit(true));
                yield return TryLeg("iron",MoreIron());
            }
            yield return TryLeg("flight",FlySwift());
            // Inspect the ship on the ground, including the repair prompt after an impact.
            if(!game.Hovering && !game.InOrbit && !game.Lost)
            {
                if(game.Seat==Expedition.Station.Helm) yield return Tap(Key.F);
                yield return PlayFor(3);
                yield return LeaveShip1();
                yield return Aim(Hatch1);
                yield return PlayFor(2);
                Note($"at hatch after flight '{game.Prompt}', hull {game.damage.Integrity:F1}");
                Snap("after-flight");
                if(game.damage.Integrity<100) yield return PlayFor(6,null,Key.F);
                yield return TryLeg("prospect",Prospect());
            }
            Note($"end of scripted input, observation only");
            while(true) yield return frames(1);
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
            for(int i=0;i<12;i++)
            {
                yield return Aim(game.transform.position+Quaternion.Euler(0,i*30,0)*Vector3.forward*5);
                yield return frames(6);
                if(game.Build.Ready || game.Build.Why.ToString().Contains("Stock")) break;
            }
            Note($"pad {game.Build.Ready} '{game.Build.Card}' '{game.Build.Note}' '{game.Build.Keys}'");
            yield return PlayFor(3);
            Snap("pad-price");
            yield return Click();
            yield return PlayFor(3);
            Note($"pad after click '{game.Build.Note}', stock {Ledger.Stock(0)}");
        }

        static IEnumerator VisitPrinter()
        {
            yield return In();
            Require(MakerPlaces.Of(game.Hull,out var pose),"Swift printer");
            yield return Go("printer",()=>pose.position+pose.forward*1.1f,.45f,false,15,true);
            yield return Aim(pose.position+pose.up*.33f+pose.forward*.2f);
            yield return Tap(Key.E);
            yield return PlayFor(5);
            Note($"after glass, printer open {game.Pack.Printer!=null}");
            Snap("after-glass");
            if(only=="home-hour-oil")
            {
                Require(game.Pack.Printer!=null,"printer page");
                // Click the displayed row, including the printer's reordered Next suggestion.
                var rows=(List<int>)typeof(Instruments).GetField("prints",System.Reflection.BindingFlags.Instance|
                    System.Reflection.BindingFlags.NonPublic).GetValue(game.GetComponent<Instruments>());
                int recipe=Heliopause.Print.Row(Tool.Canister);
                int index=rows.IndexOf(recipe-1);
                Require(index>=0,"oil canister recipe visible");
                var page=typeof(Instruments).GetField("printTop",System.Reflection.BindingFlags.Instance|
                    System.Reflection.BindingFlags.NonPublic);
                int Top()=>(int)page.GetValue(game.GetComponent<Instruments>());
                for(int i=0;i<rows.Count && index>=Top()+7;i+=7)
                    yield return Choose(new Vector2(795,485));
                Require(index>=Top() && index<Top()+7,"canister on current printer page");
                yield return Choose(new Vector2(745,106+(index-Top())*54));
                yield return PlayFor(2);
                Snap("can-recipe");
                yield return Choose(new Vector2(998,688));
                Require(game.Goods.State.Recipe==recipe,"Print starts the can");
                yield return Wait("canister",()=>game.Goods.State.Finished,90);
                Require(game.Goods.State.Finished,"finished canister");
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
            yield return Go("helm",()=>chair-Vector3.forward*.85f,.4f,false,8,true);
            yield return Aim(chair+Vector3.up);
            yield return frames(5);
            if(game.Prompt.Contains("Open door to the helm"))
            {
                yield return Tap(Key.E);
                yield return PlayFor(2);
                yield return Go("through helm door",()=>chair-Vector3.forward*.65f,.25f,false,5,true);
            }
            foreach(var c in UnityEngine.Object.FindObjectsByType<Collider>())
            {
                if(c.name!="Helm" || c.isTrigger) continue;
                yield return Aim(c.bounds.center);
                if(game.Prompt.Contains("Take the helm")) break;
            }
            for(int i=0;i<32 && !game.Prompt.Contains("Take the helm");i++)
            {
                face((i%8-4)*14,10+15*(i/8));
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
            yield return PlayFor(25,()=>game.Altitude>100,Key.Space);
            Note($"lift at {game.Altitude:F0}, hovering {game.Hovering}, engine {game.EngineOn}");
            Require(game.Hovering,"lifted");
            if(game.GearDown) yield return Tap(Key.L);
            yield return Tap(Key.N);
            yield return Tap(Key.Tab);
            yield return PlayFor(6,()=>game.InOrbit,Key.Space,Key.W);
            yield return PlayFor(450,()=>game.InOrbit,Key.Space,Key.LeftShift);
            Note($"climb to {game.Altitude:F0}, orbit {game.InOrbit}");
            Snap("top");
            yield return PlayFor(20,()=>game.PilotVelocity.magnitude<2,Key.X);
            if(game.InOrbit)
            {
                yield return Tap(Key.F);
                yield return PlayFor(3);
                yield return LeaveShip1();
                yield return PlayFor(8,null,Key.W);
                Note($"walk outside {game.Outside}, air {game.SuitSeconds:F0}");
                Snap("spacewalk");
                yield return PlayFor(35,()=>!game.Outside,Key.F);
                yield return Helm1();
            }
            yield return PlayFor(450,()=>!game.InOrbit && game.Local.Clearance<800,Key.C);
            yield return PlayFor(20,()=>game.PilotVelocity.magnitude<15 || !game.Hovering,Key.X);
            if(!game.GearDown) yield return Tap(Key.L);
            yield return PlayFor(120,()=>!game.Hovering || game.Local.Clearance<40,Key.C);
            yield return PlayFor(8,()=>!game.Hovering || game.PilotVelocity.magnitude<4,Key.X);
            yield return PlayFor(30,()=>!game.Hovering,Key.C);
            yield return PlayFor(5);
            Note($"descent at {game.Altitude:F0}, hovering {game.Hovering}, hull {game.damage.Integrity:F1}");
            Snap("touchdown");
        }

        static IEnumerator Prospect()
        {
            yield return Tap(Key.M);
            yield return PlayFor(5);
            Snap("second-map");
            yield return Tap(Key.M);
            var here=LandingSite.Current;
            foreach(var pin in here.Finds.OrderBy(f=>f.name=="Copper"?0:1))
            {
                var ore=Enum.Parse<Matter>(pin.name);
                Vector3 Target()=>Ground(here.East+pin.east,here.North+pin.north);
                yield return Go(pin.name,Target,3);
                if(Flat(Target(),game.transform.position)>10) continue;
                yield return Dig(ore,Lumps(ore)+5);
                State("more "+ore);
                yield return HandsFree();
                yield return Go("back with "+ore,()=>Yard1,2);
            }
        }
    }
}
#endif
