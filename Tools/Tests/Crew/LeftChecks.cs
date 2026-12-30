using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // The captain lifts off without the trike and the guest keeps seeing it in
    // its place: from the captain's own deck, from their own ship, and after
    // they left the session and came back.
    public sealed partial class TwoPilots
    {
        bool Beside(Vehicle bike)
        {
            for(int i=0;i<60;i++)
            {
                float side=i%2==0?1:-1;
                if(bike.Park(new Vector3(side*(9+2.5f*(i/10)),0,-4+(i/2%5-2)*3),side>0?20:160)) return true;
            }
            return false;
        }

        void StandOutside() => Verify(Beside(game.Trike),"the captain's trike stands beside the ship at liftoff");

        // Compare by hand over what the wire says and what is drawn.
        IEnumerator LeftTrike(string when)
        {
            if(!Owns(host)) yield break;
            string file=Path.Combine(Run,"spot."+when);
            if(IsHost)
            {
                yield return new WaitForSeconds(.5f);
                Verify(game.Trike.Left is Perch && !game.Trike.Docked,"the captain's trike is on its own, "+when);
                var at=game.Trike.Left.Value;
                File.WriteAllText(file,FormattableString.Invariant($"{at.World} {at.East:R} {at.North:R} {at.Level:R}"));
                yield return Sync("spot-"+when);
            }
            else
            {
                yield return Sync("spot-"+when);
                var said=File.ReadAllText(file).Split(' ');
                double East() => double.Parse(said[1],CultureInfo.InvariantCulture);
                var tracks=crew.Get<CrewTrikes>();
                yield return Wait("the guest knows where it stands, "+when,()=>tracks.TryPose(host,0,out var pose) && pose.Left && pose.Spot.World==int.Parse(said[0]) &&
                    Math.Abs(pose.Spot.East-East())<.001 && Math.Abs(pose.Spot.North-double.Parse(said[2],CultureInfo.InvariantCulture))<.001);
                Transform Drawn() => GameObject.Find($"Crew trike frame {host}/Cargo trike")?.transform;
                yield return new WaitForSeconds(1);
                // Everything that can keep it out of sight, for a run that ends here.
                if(tracks.TryPose(host,0,out var late))
                {
                    bool here=late.Spot.Locate(game,out var place);
                    Debug.Log(FormattableString.Invariant($"CREW trike {when}: located {here}, level {late.Spot.Level:F2}, sunk {late.Spot.Sunk}, world {late.Spot.World} here {OceanWorld.World}, orbit {game.InOrbit}, route {game.Route.Active}, altitude {game.Altitude:F1}, {(here ? Vector3.Distance(game.eyes.transform.position,place.position) : -1):F1} m from the eye, drawn {(bool)Drawn()} {(here && Drawn() ? Vector3.Distance(Drawn().position,place.position) : -1):F3} m off, visiting {crew.Visiting}, lost {game.Lost}, enabled {game.enabled}"));
                }
                yield return Wait("and sees it there, "+when,()=>Drawn() && tracks.TryPose(host,0,out var pose) && pose.Spot.Locate(game,out var spot) &&
                    Vector3.Distance(Drawn().position,spot.position)<.03f);
                var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                Verify(Physics.Raycast(Drawn().position+up*3,-up,out _,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"over solid ground, "+when);
            }
            yield return Sync("spot-seen-"+when);
        }

        // The helper sets the captain's case down outside and picks it up again.
        IEnumerator CaseOnGround()
        {
            bool drilling=Part=="freight" && !Reverse;
            if(drilling)
            {
                if(IsHost)
                {
                    var site=game.Ashore(new Pose(new Vector3(10,0,4),Quaternion.identity));
                    site.Level-=LeftCases.Stoop;
                    site.Pose=Quaternion.identity;
                    var slots=game.Pack.Store.Slots;
                    int slot=Array.FindIndex(slots,s=>s.Empty);
                    slots[slot]=ItemStack.Of(Inventory.Tool.Tripod);
                    slots[slot].Charge=10;
                    game.Cutter.Deploy(site);
                    var saved=game.Cutter.SaveTripod();
                    saved.Bore.Depth=saved.Bore.Rods=31;
                    saved.Bore.Discharge=Stuff.LumpKg-WellState.Step;
                    saved.Bore.Cuttings[(int)Matter.Quartz]=new GroundJudge.Sample { volume=game.Goods.Face, assay=game.Goods.Face*.5 };
                    saved.Connected=true;
                    game.Cutter.RestoreTripod(JsonUtility.FromJson<GroundTripod.Record>(JsonUtility.ToJson(saved)));
                }
                yield return Wait("both see plugged tripod",()=>game.Cutter.Tripod is { Connected:true, OilMl:10 } rig && rig.Bore.Depth==31);
                yield return Sync("tripod-ready");
            }
            if(Helper) Verify(crew.RequestFreight(0,FreightAction.SetDown,drilling?1:0),"the helper asks to set the case down");
            yield return Wait("captain and helper see it on the ground",()=>game.Freight[0]?.Stage==FreightStage.Ground && game.Freight[0].Carrier<0);
            if(drilling)
            {
                yield return Wait("one lump under the chute",()=>game.Cutter.Tripod?.Catch() is { Filled:1 } box &&
                    box.Lumps[0].Charge==.5 && game.Cutter.Tripod.OilMl==10-WellState.Step);
                yield return Sync("tripod-paid");
                if(IsHost) game.Cutter.RestoreTripod(default);
                yield return Wait("both see folded tripod",()=>game.Cutter.Tripod==null);
            }
            var spot=game.Freight[0].Spot;
            yield return Wait("in the place that the captain gave it",()=>spot.Locate(game,out var at) && Array.Exists(FindObjectsByType<MeshFilter>(),m=>
                m.sharedMesh && m.sharedMesh.name=="Ore box" && Vector3.Distance(m.transform.position,at.position)<.01f));
            Verify(!game.Freight.Unsecured && game.Mass.CargoKg==0,"nobody has it in hand and no ship weighs it");
            yield return Sync("case-down");
            if(Helper) Verify(crew.RequestFreight(0,FreightAction.Lift),"the helper takes it again");
            yield return Wait("back in the helper's hands from the ground",()=>game.Freight[0]?.Carrier==Handler);
            yield return Sync("case-up");
        }

        // A guest who leaves takes what they own along, as they do their ship.
        IEnumerator GuestLeaves()
        {
            if(!Owns(guest)) yield break;
            if(!IsHost)
            {
                Verify(Beside(game.Trike),"the guest's trike stands outside as well");
                game.Trike.Leave();
            }
            yield return Wait("the captain is told of the guest's trike",()=>crew.Get<CrewTrikes>().TryPose(guest,0,out var pose) && pose.Left);
            yield return Sync("guest-left-it");
        }

        IEnumerator FetchTrike()
        {
            if(!Owns(host)) yield break;
            if(IsHost) Verify(game.Trike.ToBerth() && game.Trike.Docked && game.Trike.Left==null,"the captain's trike is winched home");
            yield return Wait("and is in the hold for both",()=>IsHost || crew.Get<CrewTrikes>().TryPose(host,0,out var pose) && pose.Docked && !pose.Left);
            yield return Sync("trike-home");
        }
    }
}
