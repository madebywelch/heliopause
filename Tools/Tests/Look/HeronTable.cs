using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Heron HELIOPAUSE_LOOK_VIEWS=heron-table
        internal static IEnumerator HeronTable()
        {
            if(game.Hull!=ShipType.Heron) throw new InvalidOperationException("Select the Heron for heron-table.");
            OceanWorld.World=2;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            BinarySystem.Reset(953179); // Starboard daylight at the Lumen landing site.
            yield return Frames(90);

            var eye=game.eyes.transform;
            Ray Sight() => new(eye.position,eye.forward);
            void Require(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException($"Heron {what} at {game.transform.position:F3}, outside {game.Outside}, prompt '{game.Prompt}' / '{game.Target}'");
            }
            IEnumerator Aim(Vector3 at)
            {
                for(int i=0;i<4;i++) { Look(at); yield return Frames(1); }
                yield return Frames(24);
                Debug.Log($"LOOK Heron at {game.transform.position:F2} toward {at:F2}, range {Vector3.Distance(eye.position,at):F2}, '{game.Prompt}'");
                Require(game.Feet.Grounded && game.Seat==Expedition.Station.Walking,"lost footing");
            }

            // Aim from the aisle at the drawing, independent of the installed poses.
            Require(game.FreightLanded && !game.Outside && game.AirRoom==ShipAir.Room.Cabin,"cabin spawn");
            yield return Aim(new(-1.27f,3.68f,10.03f));
            Require(game.Goods.Aim(Sight()) && game.Prompt.Contains(game.Goods.Prompt),"printer out of reach");
            Save("heron-printer");
            yield return Tap(Key.E);
            Require(game.Pack.Open && game.Pack.Printer==game.Goods,"printer did not open");
            yield return Tap(Key.E);
            Require(!game.Pack.Open,"printer did not close");

            Board(new(-.36f,2.50f,8.84f),270,14);
            yield return Frames(15);
            game.Pack.Store.Add(Inventory.Tool.Foam,5);
            var slots=game.Pack.Store.Slots;
            int can=Array.FindIndex(slots,0,Inventory.BeltSize,s=>s.Item==Inventory.Tool.Foam);
            Require(can>=0,"no foam can on belt");
            slots[can].Charge=Items.Can*.5;
            game.Pack.Use(game,can);
            yield return Aim(new(-1.64f,3.75f,8.78f));
            var foam=game.Foam;
            Require(game.Pack.Held==Inventory.Tool.Foam && foam.Filler.Aim(Sight()) && game.Prompt.Contains(foam.Filler.Prompt),"foam socket out of reach");
            float before=foam.Level;
            Press(Key.E);
            yield return Frames(30);
            Press();
            Require(foam.Filler.Held==1 && foam.Level>before,"foam did not flow");
            Debug.Log($"LOOK Heron foam {before:P1} to {foam.Level:P1}");
            Save("heron-foam");
            yield return Frames(15);
            Require(foam.Filler.Held==0,"foam can still docked");
            game.Pack.Use(game,can);

            // The cap is on the starboard skin, just aft of the boarding rail.
            Place(new(2.7f,0,8.60f),270);
            yield return Frames(30);
            yield return Aim(new(1.90f,2.95f,8.86f));
            Require(game.Outside && game.Home.AimPort(Sight(),out int ship) && ship==game.FreightPeer &&
                game.Prompt.Contains("Ship socket"),"ground power socket out of reach");
            Save("heron-port");
        }
    }
}
