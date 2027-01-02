using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // The lever of a cutter, or the plate at the helm of a hull with a plan.
        void Breaker() { if(game.Hull.Plan!=null) game.Bay.Isolate(); else game.Bay.Toggle(); }

        IEnumerator Systems()
        {
            var replica=crew.Get<CrewSystems>();
            yield return Wait("both ships have independent switch panels",()=>
                replica.Revision(host)>=0 && replica.Revision(guest)>=0);
            int revision=replica.Revision(Other);
            bool Accept(uint mask,float celsius,byte flags,int extra=0)
            {
                using var stream=new MemoryStream();
                using var output=new BinaryWriter(stream);
                output.Write(mask);
                for(int i=0;i<4;i++) output.Write(celsius);
                output.Write(flags);
                output.Write((byte)0);
                output.Write(new byte[(game.joinery.FittingCount+7)/8+extra]);
                stream.Position=0;
                using var reader=new BinaryReader(stream);
                return replica.Receive(Other,reader)!=Verdict.Malformed;
            }
            Verify(!Accept(uint.MaxValue,20,0) && !Accept(0,float.NaN,0) && !Accept(0,20,8) &&
                !Accept(0,20,0,-1) && !Accept(0,20,0,1) && revision==replica.Revision(Other),
                "invalid system snapshots leave ship state unchanged");
            // A fresh Swift starts in night mode. A restored ship can start bright.
            bool cabin=replica.IsOn(host,"Cabin",false);
            bool parked=replica.IsOn(guest,"Cabin",false);
            bool CabinMatches(bool on) => game.systems.IsOn("Cabin")==on && replica.IsOn(host,"Cabin",!on)==on;
            yield return Sync("switches-ready");
            if(IsHost)
            {
                game.systems.Toggle("Cabin");
                game.systems.Toggle("Heater");
                Breaker();
            }
            yield return Wait("passenger sees cabin lights change, heater off and drive isolated",()=>
                CabinMatches(!cabin) && !game.systems.IsOn("Heater") && game.Bay.Isolated &&
                !replica.IsOn(host,"Heater",true));
            Verify(replica.IsOn(guest,"Cabin",!parked)==parked && replica.IsOn(guest,"Heater",false),
                "parked ship keeps independent cabin switches");
            yield return Sync("isolated");
            if(IsHost)
            {
                yield return new WaitForSeconds(.35f);
                Breaker();
                game.systems.Toggle("Heater");
                game.systems.Toggle("Cabin");
            }
            yield return Wait("owner restores circuits",()=>CabinMatches(cabin) &&
                game.systems.IsOn("Heater") && replica.IsOn(host,"Heater",false) && !game.Bay.Isolated);
            // The galley drawer is a cutter's.
            if(game.ObservedHull!=ShipType.Kestrel) { yield return Sync("circuits-restored"); yield break; }
            var aisle=game.transform.position;
            var drawer=game.Interior.Root.Find("Pan41");
            var bounds=game.Interior.Envelope("Pan41");
            var center=bounds.center;
            center.x=bounds.max.x; // The drawer above occludes the back of this tray.
            if(!IsHost)
            {
                Place(new Vector3(-1.3f,.055f,center.z));
                yield return AimControl(center);
                yield return Wait("visitor can reach galley drawer",()=>game.Target=="Open galley drawer");
                crew.CabinControl(true);
                crew.CabinControl(true);
            }
            yield return Wait("duplicate requests open one drawer once",()=>drawer.localPosition.x>.33f &&
                replica.TryFitting(host,"Pan41",out var pose,out _) && pose.x>.33f);
            yield return Sync("drawer-open");
            if(!IsHost)
            {
                yield return AimControl(drawer.TransformPoint(center));
                yield return Wait("visitor can close galley drawer",()=>game.Target=="Close galley drawer");
                yield return Tap(Key.E);
            }
            yield return Wait("both decks see drawer latch",()=>drawer.localPosition.x==0 &&
                replica.TryFitting(host,"Pan41",out var pose,out _) && pose.x==0);
            if(!IsHost) Place(aisle);
            yield return Sync("drawer-closed");
        }
    }
}
