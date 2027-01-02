using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using Key=UnityEngine.InputSystem.Key;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("crate-refusal")]
        static IEnumerator CrateRefusal(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Pack.Reset();
            game.LoadPiles(null);
            var store=game.Pack.Store;
            store.Clear();
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*2,yaw);
            yield return Frames(55);
            store.Slots[0]=ItemStack.Of(Tool.Kit);
            store.Revision++;
            if(!game.Pack.GroundDrop(0,1,out string reason)) throw new InvalidOperationException(reason);
            Array.Fill(store.Slots,ItemStack.Of(Tool.Steel));
            store.Revision++;
            game.Pack.Recount();
            Face(yaw,58);
            yield return Frames(40);
            // Keep the real dropped crate targeted even if the slope shifts the reticle.
            Set(game,"aimedPile",Part<IList>(game,"piles")[0]);
            Call(game,"TakePile");
            yield return Frames(5);
            Expect(game.Answer==Expedition.CrateRefusal && game.SavePiles()[0].Count==1,"full pack leaves the crate");
            Save("crate-refusal");
        }

        [LookView("dropped-items")]
        static IEnumerator DroppedItems(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Pack.Reset();
            game.LoadPiles(null);
            var store=game.Pack.Store;
            store.Clear();

            IEnumerator Show(string label,ItemStack stack,float yaw)
            {
                yield return Frames(55);
                store.Slots[0]=stack;
                store.Revision++;
                if(!game.Pack.GroundDrop(0,stack.Count,out string reason))
                    throw new InvalidOperationException($"Drop at {label} {game.transform.position} failed: {reason}");
                var pile=game.SavePiles()[^1];
                Debug.Log($"DROP {label} ship {pile.Ship} home {pile.Home} at {pile.Local}");
                Face(yaw,58);
                yield return Frames(40);
                Debug.Log($"DROP {label} prompt {game.Prompt}");
                Save("drop-"+label);
            }

            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*2,yaw);
            yield return Show("grass",ItemStack.Of(Tool.Kit,3),yaw);
            var site=HomeViews.FirstNightShelter(game);
            game.Home.Locate(site,out var origin,out var axes);
            Stand(origin+axes*new Vector3(0,.07f,-.66f),axes.eulerAngles.y,0);
            yield return Show("shelter",ItemStack.Of(Tool.Canister),axes.eulerAngles.y);
            Stand(new Vector3(-.48f,.06f,0),90,0);
            yield return Show("swift",ItemStack.Of(Tool.Grip),90);
            var before=game.SavePiles();
            Expect(before[1].Home==site.Id && before[2].Ship==ShipType.Swift.Id,"floor ownership");

            game.Home.Settle();
            typeof(Expedition).GetMethod("Lift",Instance).Invoke(game,new object[]{true,false});
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+20,Vector3.down);
            yield return Frames(12);
            var record=Journey.Portrait(game);
            var sitePort=LandingSite.Current;
            record.Port=new Mooring { World=sitePort.World, East=sitePort.East, North=sitePort.North, Deck=sitePort.Deck, Pose=sitePort.Pose };
            var folder=Path.Combine(Folder,"flight");
            if(!new JourneyStore(folder).Write(record)) throw new InvalidOperationException("Drop checkpoint failed");
            game.LoadPiles(null);
            var read=new JourneyStore(folder).Latest;
            if(read==null || !game.Manifest.RestoreSaved(read)) throw new InvalidOperationException("Drop reload failed");
            game.RestoreJourney(read,read.Now);
            var after=game.SavePiles();
            if(after.Length!=3) throw new InvalidOperationException($"Restored {after.Length} piles instead of 3");
            var a=before[0].Spot;
            var b=after[0].Spot;
            // JsonUtility moved East by one double step (1.82e-12 m) at 15 km.
            const double jsonMetres=2e-12;
            Expect(b.World==a.World && Math.Abs(b.East-a.East)<=jsonMetres && Math.Abs(b.North-a.North)<=jsonMetres &&
                b.Level==a.Level && b.Pose==a.Pose && after[0].Count==3,
                $"grass count {after[0].Count} east {b.East-a.East:R} north {b.North-a.North:R} level {b.Level-a.Level:R} turn {Quaternion.Angle(a.Pose,b.Pose)}");
            Expect(after[1].Home==site.Id && after[1].Local==before[1].Local,
                $"shelter {after[1].Home} offset {after[1].Local-before[1].Local:F6}");
            Expect(after[2].Ship==ShipType.Swift.Id && after[2].Local==before[2].Local,
                $"ship {after[2].Ship} offset {after[2].Local-before[2].Local:F6}");
            Expect(game.Hovering,$"restored flight {read.Now.Lies} at {game.Altitude}");
            SitMinute(Expedition.Station.Walking);
            Stand(new Vector3(-.48f,.06f,0),90,58);
            yield return Frames(20);
            Press(Key.E);
            yield return Frames(2);
            Press();
            yield return Frames(5);
            Expect(store.Holds(Tool.Grip)==1 && game.SavePiles().Length==2,"take the same claw after Continue");
            Debug.Log($"DROP restored schema {read.Version}, after E {game.SavePiles().Length} piles, {store.Holds(Tool.Grip)} claws");
        }
    }
}
