// Swift to a parked Dray at home and back, twice, through the door, the save and the
// real scene load. Then once more through Continue.
using System;
using System.Reflection;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        const int Swaps=4;
        const float SwapPatience=120;
        static int swapped;
        static float swapSince;
        static Expedition swapFrom;
        static ShipRecord[] swapShips; // Swift, Dray

        public static void SwapShips() => Launch(5);

        static ShipRecord Marked(ShipType type,ShipRecord from,double fresh,float speed)
        {
            var ship=new ShipRecord();
            from.CopyShipTo(ship);
            var box=Shipment.EmptyBox();
            box.Rest=type.Floor;
            ship.Ship=type.Id;
            ship.Cargo=new[]{ box };
            ship.Tanks=new WaterState { Fresh=fresh, Grey=WaterState.FreshCapacity-fresh };
            ship.Strikes=new[]{ new HullDamage.StrikeRecord {
                Point=new Vector3(-type.Entry.Out*type.Entry.Seal,1.2f,0), Normal=Vector3.right*type.Entry.Out, Speed=speed, Direct=true } };
            return ship;
        }

        static void BeginSwap(Expedition game)
        {
            Require(game.Hull==ShipType.Swift,"start in the Swift");
            game.OpenTitle();
            game.BeginSession();
            Journey.Start(game,Seed,true);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            game.Home.Ledger.Provision(game.FreightPeer,HomeLedger.Issued); // A poor start carries nothing to build with.
            // The floor stands a little above the flat ground of the check.
            var refusal=HomeRefusal.Steep;
            for(double level=5.2;level<7 && refusal!=HomeRefusal.None;level+=.2)
                refusal=game.Home.Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor,
                    Anchor=new HomeAnchor { World=OceanWorld.World, East=east, North=north+25, Level=(float)level } },new JourneyChecks.Flat(),out _);
            Require(refusal==HomeRefusal.None,$"a home beside the Swift: {refusal}");
            Journey.Save(game);
            var flight=new JourneyStore(DirectoryPath).Latest;
            Marked(ShipType.Swift,flight,80,9).CopyShipTo(flight);
            var dray=Marked(ShipType.Dray,flight,40,17);
            bool found=false;
            for(int x=20;x<=40 && !found;x+=4)
            for(int z=-12;z<=12 && !found;z+=4)
            {
                if(!OceanWorld.TryLand(flight.Port.World,flight.Port.East+x,flight.Port.North+z,out float deck,out var normal)) continue;
                dray.Port=new Mooring { World=flight.Port.World, East=flight.Port.East+x, North=flight.Port.North+z,
                    Deck=deck+LandingGear.Feet[0].y-ShipType.Dray.Gear.Feet[0].y, // TryLand answers for the default legs.
                    Pose=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,35,0) };
                found=true;
            }
            Require(found,"dry ground for the Dray");
            dray.Now=default;
            dray.Air=default;
            dray.Vessel=default;
            dray.Trike=dray.Drover=default;
            dray.Cells=null;
            dray.Stores=dray.Closet=null;
            flight.Parked=new[]{ dray };
            Require(new JourneyStore(DirectoryPath).Write(flight),"a journey with a parked Dray");
            swapShips=new ShipRecord[]{ new(), dray };
            flight.CopyShipTo(swapShips[0]);
            foreach(string name in new[]{"store","owner","saved"})
                typeof(Journey).GetField(name,BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,null);
            swapped=0;
            JourneyRunner.Tick=Swap;
            Reopen(game);
        }

        static void Reopen(Expedition game)
        {
            game.OpenTitle();
            Leave(game);
            game.ContinueJourney();
        }

        static void Leave(Expedition game)
        {
            swapFrom=game;
            swapSince=Time.realtimeSinceStartup;
        }

        static void Same(ShipRecord now,ShipRecord was,string where)
        {
            float metres=(float)Math.Max(Math.Abs(now.Port.East-was.Port.East),Math.Abs(now.Port.North-was.Port.North));
            float turned=Quaternion.Angle(now.Port.Pose,was.Port.Pose);
            Require(now.Ship==was.Ship && now.Cargo?.Length==1 && now.Cargo[0].Id==was.Cargo[0].Id &&
                (now.Cargo[0].Rest-was.Cargo[0].Rest).magnitude<.1f &&
                now.Strikes?.Length==1 && now.Strikes[0].Speed==was.Strikes[0].Speed && now.Strikes[0].Point==was.Strikes[0].Point &&
                Math.Abs(now.Tanks.Fresh-was.Tanks.Fresh)<.5 && metres<.05f && Mathf.Abs(now.Port.Deck-was.Port.Deck)<.05f && turned<.5f,
                $"{ShipType.Find(was.Ship).Name} {where}: cargo {now.Cargo?.Length}, dents {now.Strikes?.Length}, water {now.Tanks.Fresh:F1}, " +
                $"moved {metres:F3} m, deck {now.Port.Deck-was.Port.Deck:F3} m, turned {turned:F2}");
        }

        static void Swap()
        {
            try
            {
                var game=Object.FindAnyObjectByType<Expedition>();
                if(game && game.Way?.Fault!=null)
                    throw new InvalidOperationException($"leg {swapped} failed: {game.Waiting}");
                // The first change of hull also warms the player's graphics pipelines.
                float patience=!Application.isEditor && swapped==1 ? 300 : SwapPatience;
                if(Time.realtimeSinceStartup-swapSince>patience)
                    throw new TimeoutException($"leg {swapped} did not arrive: {(game ? game.Waiting : "no expedition")}");
                // Continue may keep the scene, a step into the other hull never does.
                if(!game || game.Crew==null || game.AtTitle || game.Boarding || swapped>0 && ReferenceEquals(game,swapFrom)) return;
                // In the player, Update can follow Continue in the same frame.
                // Let Unity destroy the old title before boarding reuses it.
                if(swapped==0 && TitleView.Current) return;
                bool last=swapped>Swaps;
                int flown=last?0:swapped%2;
                var type=ShipType.Find(swapShips[flown].Ship);
                Require(game.Hull==type && string.IsNullOrEmpty(game.JourneyError),$"leg {swapped} arrives in {type.Name}");
                Journey.Save(game);
                var kept=new JourneyStore(DirectoryPath).Latest;
                Same(kept,swapShips[flown],"flown");
                Require(kept.Parked.Length==1,"one ship stays parked");
                Same(kept.Parked[0],swapShips[1-flown],"parked");
                if(last)
                {
                    Debug.Log("PASS ships swapped");
                    JourneyRunner.Exit(0);
                    return;
                }
                if(swapped==Swaps)
                {
                    swapped++;
                    Reopen(game);
                    return;
                }
                var other=kept.Parked[0];
                var hull=ShipType.Find(other.Ship);
                var mark=other.Port;
                Require(CrewCoordinates.Relative(game.Berth,new Place(mark.World,mark.East,mark.North,mark.Deck),out var at,out var basis),"the parked ship is near");
                basis*=mark.Pose;
                Doors(game,true,false);
                // On the ground, more than a step out from the shut door.
                Ashore(game,at+basis*new Vector3(hull.Entry.Out*(hull.Entry.Seal+1.3f),hull.Gear.Feet[0].y,hull.Entry.Z));
                game.Crew.PresentParked();
                // Look from where the feet stand to the middle of the door.
                var eyes=game.eyes.transform;
                var door=at+basis*new Vector3(hull.Entry.Out*hull.Entry.Seal,1.2f,hull.Entry.Z);
                eyes.rotation=Quaternion.LookRotation(door-eyes.position);
                Call(game,"Aim");
                Require(game.Prompt=="E   Board "+hull.Name,$"at the door of {hull.Name}, {Vector3.Distance(door,eyes.position):F1} m off, outside {game.Outside}: '{game.Prompt}'");
                swapped++;
                Leave(game);
                Call(game,"Interact");
                Require(game.Boarding,$"E steps over, else it says why: '{Said(game)}'");
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                JourneyRunner.Exit(1);
            }
        }
    }
}
