#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Fills cans at the socket and walks through foam, with keys and mouse.
    static partial class FoamTrial
    {
        static IEnumerator Use(string wanted)
        {
            strip="use-"+game.Hull.Name.ToLowerInvariant();
            yield return Play(1.5f);
            if(wanted.Contains("loose")) yield return LooseTrial();
            if(wanted.Contains("crate")) yield return CrateFaces();
            if(wanted.Contains("arms")) yield return Arms();
            if(wanted.Contains("survey")) yield return Survey();
            if(wanted.Contains("belt")) yield return FoamBelt();
            if(wanted.Contains("fill")) yield return Filling();
            if(wanted.Contains("keys")) yield return Keys();
            if(wanted.Contains("crane")) yield return Crane();
            if(wanted.Contains("body")) yield return Bodies();
            if(wanted.Contains("move")) yield return Moving(wanted);
            if(wanted.Contains("shed")) yield return Shed();
            if(wanted.Contains("lost")) yield return Lost();
            if(wanted.Contains("fuel")) yield return FuelFaces();
        }

        // dig-trial-foam-use-crate on Dray. The walking box covers the opening under the grip.
        static IEnumerator CrateFaces()
        {
            var job=Shipment.EmptyBox();
            (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Condition,job.Rest)=(Guid.NewGuid().ToString("N"),0,FreightStage.Secured,true,0,new Vector3(.15f,.18f,-6.1f));
            var ore=new Shipment { Id=Guid.NewGuid().ToString("N"), Slot=1, Name=Shipment.OreBox, Kind=FreightKind.Ore, Origin=-1, Destination=-1,
                Stage=FreightStage.Secured, LoadedOnce=true, Condition=0, Rest=job.Rest+Vector3.left*.6f };
            var jobs=new[]{job,ore};
            if(!game.Manifest.Restore(jobs,5000)) throw new Exception("Could not place deck cases");
            Stand(job.Rest+new Vector3(0,-.13f,1));
            yield return Take();
            var drawn=game.Foam.Drawn;
            var cast=typeof(FoamYard).GetMethod("Cast",Any);
            foreach(var order in jobs)
            {
                var root=game.Cargo.Body(order);
                var box=root.GetComponent<BoxCollider>();
                for(int i=0;i<600 && !drawn.Encloses(box);i++) yield return Play(.03f);
                if(!drawn.Encloses(box)) throw new Exception("Case faces never loaded: "+order.Kind);
                bool Aim(float y,out RaycastHit hit)
                {
                    var args=new object[]{root.TransformPoint(new Vector3(0,y,-.20f)),root.forward,.40f,null,null};
                    bool met=(bool)cast.Invoke(game.Foam,args);
                    hit=(RaycastHit)args[3];
                    return met;
                }
                bool gap=!Aim(.125f,out _);
                bool grip=Aim(FreightCase.Handle.y,out var hit) && drawn.Of(hit.collider,out var hold) && hold.Body==root &&
                    hit.distance is >.180f and <.184f && Vector3.Dot(hit.normal,root.forward)<0;
                if(grip) game.Foam.CoatForTest(hit,root.forward);
                yield return Play(.2f);
                bool stuck=game.Foam.All.Any(c=>!c.Loose && c.Holds.Any(h=>h.Body==root));
                Say($"crate {order.Kind} gap {gap} grip {grip} at {hit.distance:F4} stuck {stuck}");
                if(!gap || !grip || !stuck) throw new Exception("Foam missed a case or filled the handle opening");
            }
        }

        // dig-trial-foam-use-fuel on Dray. The folded grip is proud of
        // the cabinet. A loose cell has no walking collider at all.
        static IEnumerator FuelFaces()
        {
            var socket=game.Cells.Sockets.First(s=>s.Place==CellPlace.Dock && s.Cell!=null);
            var mount=socket.Mount;
            var feet=mount.TransformPoint(new(0,0,-1.25f)); feet.y=.05f; Stand(feet);
            yield return Take();
            var drawn=game.Foam.Drawn;
            for(int i=0;i<600 && !drawn.Ready;i++) yield return Play(.03f);
            if(!drawn.Ready) throw new Exception("Ship faces never ready");
            yield return Play(4);
            var cast=typeof(FoamYard).GetMethod("Cast",Any);
            bool Contact(Transform root,Vector3 aim,Transform expected,bool stick=false)
            {
                var way=root.forward;
                var args=new object[]{root.TransformPoint(aim)-way*.12f,way,.16f,null,null};
                bool met=(bool)cast.Invoke(game.Foam,args);
                var hit=(RaycastHit)args[3];
                bool ok=met && drawn.Of(hit.collider,out var hold) && hold.Body==expected && Vector3.Dot(hit.normal,way)<0;
                Say($"fuel {expected.name} got {hit.collider} at {hit.distance:F4} match {ok}");
                if(ok && stick) game.Foam.CoatForTest(hit,way);
                return ok;
            }
            var mounted=mount.Find("Fuel cell Cell");
            bool dock=Contact(mounted,FuelCellKit.Grip(0),mounted.Find("Fuel cell Bail"));
            var ledger=game.Cells.Ledger;
            var cell=socket.Cell;
            int peer=game.FreightPeer;
            // Leave one case spacing clear of the trade case in CrateFaces.
            var spot=new FuelCell { Place=CellPlace.Deck, Ship=peer, Position=new(.75f,.0982f,-6.1f), Rotation=Quaternion.Euler(0,30,0) };
            if(!ledger.Take(cell.Id,cell.Revision,peer) || !ledger.SetDown(cell.Id,cell.Revision,peer,spot))
                throw new Exception("Could not set down fuel cell");
            Stand(spot.Position+new Vector3(0,0,1));
            yield return Play(4);
            var loose=game.Cells.Body(cell.Id);
            bool grip=Contact(loose,FuelCellKit.Grip(0),loose.Find("Fuel cell Bail"));
            bool face=Contact(loose,Vector3.zero,loose,true);
            yield return Play(.2f);
            bool stuck=game.Foam.All.Any(c=>!c.Loose && c.Holds.Any(h=>h.Body==loose));
            Say($"fuel dock {dock} grip {grip} face {face} stuck {stuck}");
            if(!dock || !grip || !face || !stuck) throw new Exception("Foam missed a fuel cell");
        }

        // dig-trial-foam-use-arms on Dray. Cross both legs and the opening
        // of each wishbone in its own frame. Dimensions from drover.py.
        static IEnumerator Arms()
        {
            var rover=game.Drover;
            Stand(rover.Root.TransformPoint(new(-1.25f,.05f,0)));
            yield return Take();
            var drawn=game.Foam.Drawn;
            var box=rover.Root.GetComponent<BoxCollider>();
            for(int i=0;i<600 && !drawn.Encloses(box);i++) yield return Play(.03f);
            if(!drawn.Encloses(box)) throw new Exception("Drover faces were never loaded");
            var cast=typeof(FoamYard).GetMethod("Cast",Any);
            int legs=0,gaps=0;
            foreach(var end in new[]{"Front ","Rear "})
            foreach(var side in new[]{"port","starboard"})
            foreach(bool upper in new[]{false,true})
            {
                var arm=rover.Frame.Body.Find(end+side+" corner/"+(upper?"Upper":"Lower")+" arm");
                var way=arm.TransformVector(Vector3.down).normalized;
                foreach(int sign in new[]{-1,0,1})
                {
                    var target=sign==0 ? new Vector3(.065f,-.022f,.045f) :
                        upper ? new Vector3(.094f,-.027f,.101f*sign) : new Vector3(.119f,-.0465f,.082f*sign);
                    var args=new object[]{arm.TransformPoint(target)-way*.04f,way,.08f,null,null};
                    bool met=(bool)cast.Invoke(game.Foam,args);
                    var hit=(RaycastHit)args[3];
                    if(sign==0 && !met) { gaps++; continue; }
                    if(sign!=0 && met && drawn.Of(hit.collider,out var hold) && hold.Body==arm &&
                        hit.distance is >.015f and <.034f && Vector3.Dot(way,hit.normal)<0)
                    {
                        if(legs++==0) game.Foam.CoatForTest(hit,way);
                        continue;
                    }
                    Say($"miss {end}{side} {arm.name} leg {sign} got {hit.collider} at {hit.distance:F4}");
                }
            }
            yield return Play(.2f);
            bool stuck=game.Foam.All.Any(c=>!c.Loose && c.Holds.Any(h=>h.Body==rover.Frame.Body.Find("Front port corner/Lower arm")));
            Say($"Drover legs {legs}/16 gaps {gaps}/8 stuck {stuck}");
            if(legs!=16 || gaps!=8 || !stuck) throw new Exception("Foam missed a Drover arm or filled an opening");
        }

        static void Charge(double left)
        {
            var slots=game.Pack.Store.Slots;
            for(int i=0;i<slots.Length;i++) if(slots[i].Item==Inventory.Tool.Foam) slots[i].Charge=Items.Can*(1-left);
        }

        static IEnumerator FoamBelt()
        {
            var filler=game.Foam.Filler;
            var pack=game.Pack;
            var store=pack.Store;
            var hold=game.Stores;
            var pose=game.Hull.Foam.Value;
            var feet=pose.position+pose.rotation*new Vector3(.10f,0,1.05f);
            feet.y=.05f;
            Stand(feet);
            var plate=game.Model.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Foam socket");
            var gun=plate.TransformPoint(-.212f,-.024f,-.15f);
            var socket=plate.TransformPoint(-.058f,.052f,-.03f);
            pack.Stow();
            // Remove the trial's spray gun and fill the belt with ordinary tools.
            while(store.Take(Inventory.Tool.Foam)) {}
            for(int i=0;i<Inventory.BeltSize;i++)
                if(store.Slots[i].Empty) store.Slots[i]=ItemStack.Of(Inventory.Tool.Lamp);
            store.Revision++;
            void Check(bool ok,string step)
            {
                if(!ok) throw new Exception($"Foam belt {step}: '{game.Prompt}', filler '{filler.Prompt}', gun {filler.Gun}, in pack {store.Holds(Inventory.Tool.Foam)}");
            }
            foreach(var target in new[]{gun,socket})
            {
                yield return Play(.6f,0,_=>target);
                Check(filler.AtHolder && game.Prompt=="Free a belt slot","full belt at "+target);
                if(target==gun) Film("full-belt");
                int before=store.Revision;
                yield return Tap(Key.E);
                Check(filler.Gun==0 && store.Revision==before && store.Holds(Inventory.Tool.Foam)==0,"refusal");
            }
            const int slot=Inventory.BeltSize-1;
            Check(Items.Move(store,slot,store.Revision,hold,hold.Free(store.Slots[slot].Item),hold.Revision),"move to hold");
            var eye=game.eyes.transform.position;
            bool Says(Vector3 target,string line) => filler.Aim(new Ray(eye,target-eye)) && filler.Prompt==line;
            pack.Busy=true;
            Check(Says(gun,"Free your hands first"),"busy");
            filler.UseHolder();
            pack.Busy=false;
            store.Reserved=slot;
            Check(Says(socket,"Waiting for item transfer"),"reserved");
            filler.UseHolder();
            store.Reserved=-1;
            // Only presence is known on a friend's ship. Restore the solo pilot before the next frame.
            var me=typeof(CrewSession).GetProperty("Me",Any);
            var pilot=game.Crew.Me;
            try
            {
                me.SetValue(game.Crew,new CrewPilot { Peer=1,Aboard=2 });
                filler.Guns.Add(2);
                foreach(var target in new[]{gun,socket})
                    Check(Says(target,"E   Take foam gun to check level"),"guest");
            }
            finally
            {
                filler.Guns.Remove(2);
                me.SetValue(game.Crew,pilot);
            }
            yield return Play(.5f,0,_=>socket);
            Check(game.Prompt=="E   Take foam gun","room");
            yield return Tap(Key.E);
            Check(!filler.HasGun && pack.Held==Inventory.Tool.Foam && store.Holds(Inventory.Tool.Foam)==1 && game.Foam.Level==1,"take");
            yield return Play(.6f,0,_=>gun);
            Check(game.Prompt=="E   Hang foam gun","return with full belt");
            // Check the exact charge before the next frame starts refilling it.
            double spent=Items.Can*.375;
            store.Slots[slot].Charge=spent;
            filler.UseHolder();
            Check(filler.Gun==spent && store.Holds(Inventory.Tool.Foam)==0 && pack.Held==Inventory.Tool.None,"hang");
            Say($"belt: both targets refused, guest prompt checked, took one gun and returned it with {spent} spent");
        }

        static IEnumerator Filling()
        {
            strip="fill-"+game.Hull.Name.ToLowerInvariant();
            if(!FoamPlaces.Of(game.Hull,out var pose)) yield break;
            var at=pose.position;
            var feet=at+pose.rotation*new Vector3(game.Hull==ShipType.Turnstone?.15f:-.12f,0,.85f);
            feet.y=.05f;
            Stand(at+pose.rotation*new Vector3(.3f,-at.y+.05f,1.5f));
            yield return Play(1,0,_=>at);
            Film("a-from-afar");
            yield return Look("b-near",at+pose.rotation*new Vector3(-.35f,.1f,.75f),at,46);
            Stand(feet);
            yield return Play(.4f,0,_=>at);
            Say($"fill: without can '{game.Prompt}'");
            Film("c-empty-hand");
            Charge(0);
            yield return Take();
            yield return Play(.4f,0,_=>at+Vector3.up*.6f);
            left=true;
            yield return Play(.12f);
            Film("d-sputter");
            yield return Play(.5f);
            Film("e-drip");
            Say($"fill: empty says '{game.Message}'");
            left=false;
            yield return Play(3.5f,0,_=>at);
            Say($"fill: with can '{game.Prompt}' at {game.transform.position:F2}");
            Film("f-aim");
            game.Foam.Filler.Reserve=6.5f;
            held.Add(Key.E);
            yield return Play(.22f); Film("g-on-the-way");
            float began=Time.time;
            for(int i=0;i<4;i++) { yield return Play(1.4f); Film($"h-{i}"); Say($"fill: {Time.time-began:F1} s level {game.Foam.Level:F2} reserve {game.Foam.Filler.Reserve:F2} docked {game.Foam.Filler.Held:F2} prompt '{game.Prompt}'"); }
            yield return Play(2.5f);
            Say($"fill: at the end level {game.Foam.Level:F3} reserve {game.Foam.Filler.Reserve:F2} prompt '{game.Prompt}'");
            Film("i-full");
            held.Clear();
            yield return Play(.6f);
            Film("j-back-in-hand");
            // A refill from the printer.
            Say($"print: started {game.Goods.Start(Print.Row(Inventory.Tool.FoamCharge))}");
            for(int i=0;i<60 && !game.Goods.State.Finished;i++) yield return Play(1);
            Say($"print: finished {game.Goods.State.Finished} taken {game.Goods.Take()} says '{game.Message}'");
            yield return Tap(Key.Digit6);
            yield return Play(.6f,0,_=>at);
            Say($"fill: refill says '{game.Prompt}', {game.Pack.Store.Holds(Inventory.Tool.FoamCharge)} in the pack, reserve {game.Foam.Filler.Reserve:F2}");
            Film("k-refill");
            yield return Tap(Key.E);
            Film("l-refill-in");
            yield return Play(.5f); Film("m-refill-in");
            yield return Play(1.4f); Film("n-refill-done");
            Say($"fill: after the refill {game.Pack.Store.Holds(Inventory.Tool.FoamCharge)} in the pack, reserve {game.Foam.Filler.Reserve:F2} '{game.Prompt}'");
            game.Pack.Store.Add(Inventory.Tool.FoamCharge);
            yield return Tap(Key.Tab);
            yield return Play(.6f); Film("o-pack");
            yield return Tap(Key.Tab);
            string saved=game.Foam.Capture();
            game.Foam.Restore(saved);
            Say($"fill: reserve after save {game.Foam.Filler.Reserve:F2}");
        }

        // As a player does it: spray over a door, E on it, E again, then a step into fresh foam.
        static IEnumerator Keys()
        {
            strip="keys-"+game.Hull.Name.ToLowerInvariant();
            game.Foam.Scrub();
            Charge(1);
            Field("doorsLocked",false);
            bool dray=game.Hull==ShipType.Dray;
            var feet=dray?new Vector3(.2f,.05f,6.3f):new Vector3(1.5f,.05f,4.92f);
            var door=dray?new Vector3(.1f,1.3f,7.7f):new Vector3(.39f,1.2f,4.92f);
            var wide=dray?Vector3.right*.62f:Vector3.forward*.5f;
            Stand(feet);
            yield return Play(.4f,0,_=>door);
            yield return Take();
            left=true;
            yield return Play(2.6f,0,t=>door+wide*Mathf.Sin(t*2.4f)+Vector3.up*(.2f*Mathf.Sin(t*5)));
            left=false;
            yield return Play(2.4f,0,_=>door);
            Film("a-foamed");
            Say($"keys: sprayed {Report()} prompt '{game.Prompt}'");
            for(int i=0;i<4;i++)
            {
                // The leaf is gone when it is open, so the plate beside it shuts it.
                var at=door;
                if(i%2==1)
                {
                    var name=game.Hull.Air.Leaf(ShipAir.Control.Engineering);
                    var panel=game.Model.Rig.Plan.Door(name).panels[0].position;
                    foreach(var p in game.Model.Rig.Plan.Door(name).panels) if((p.position-feet).sqrMagnitude<(panel-feet).sqrMagnitude) panel=p.position;
                    at=panel;
                }
                yield return Play(.5f,0,_=>at);
                string says=game.Prompt;
                bool was=game.Bay.Door.Open;
                held.Add(Key.E); yield return Play(.07f,0,_=>at); held.Clear();
                if(i==0) { yield return Play(.3f,0,_=>door); Film("b-opening"); }
                yield return Play(1.5f,0,_=>door);
                Film($"c-{i}");
                Say($"keys: '{says}' was {was} now {game.Bay.Door.Open} {Report()}");
            }
            // A patch on the floor by spray, and a walk through it.
            game.Foam.Scrub();
            var way=dray?Vector3.forward:Vector3.left;
            var patch=feet+way*(dray?.75f:.6f);
            left=true;
            yield return Play(1.6f,0,t=>patch+Vector3.Cross(Vector3.up,way)*(.25f*Mathf.Sin(t*4))+way*(.12f*Mathf.Cos(t*3)));
            left=false;
            yield return Play(2,0,_=>patch);
            Film("d-patch");
            var from=game.transform.position;
            held.Add(Key.W);
            for(int i=0;i<40 && Vector3.Dot(game.transform.position-patch,way)<0;i++) yield return Play(.034f,.1f,_=>patch+way*.6f);
            held.Clear();
            yield return Play(.8f,0,_=>game.transform.position+way*.15f);
            Film("e-in-it");
            Say($"keys: walked {(game.transform.position-from).magnitude:F2} m, {game.Foam.All.Sum(c=>c.Dents.Count)} marks {Report()}");
            held.Add(Key.S);
            yield return Play(1.1f,0,_=>patch);
            held.Clear();
            yield return Play(.8f,0,_=>patch);
            Film("f-prints");
        }

        // A foamed case is hooked, lifted and carried, and the foam aimed at the hook itself.
        static IEnumerator Crane()
        {
            strip="crane";
            game.Foam.Scrub();
            var job=Shipment.EmptyBox();
            (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Condition,job.Rest,job.Turn)=(Guid.NewGuid().ToString("N"),0,FreightStage.Secured,true,0,new Vector3(.9f,.18f,1.9f),Quaternion.identity);
            Say($"crane: case there {game.Manifest.Restore(new[]{ job },5000)}");
            game.Settings.craneEyes=false;
            var hoist=game.Cargo.Crane;
            Stand(new Vector3(.75f,.05f,3.55f));
            yield return Play(1,0,_=>job.Rest);
            int n=Coat(game.eyes.transform.position,job.Rest+Vector3.up*.15f,Vector3.right*.35f,Vector3.up*.18f);
            yield return Play(2.4f,0,_=>job.Rest);
            Film("a-foamed");
            Say($"crane: {n} hits on the case {Report()}");
            yield return Play(.6f,0,_=>hoist.Control);
            yield return Tap(Key.E);
            yield return Play(1.5f);
            Say($"crane: craning {game.Craning} prompt '{game.Prompt}'");
            hoist.Settle(new CranePose { At=new Vector2(.9f,1.9f) });
            yield return Play(.8f);
            held.Add(Key.F);
            for(int i=0;i<240 && game.Manifest.Hoisted==null;i++) yield return Play(.034f);
            held.Clear();
            Film("b-hooked");
            Say($"crane: hooked {game.Manifest.Hoisted!=null} {Report()}");
            yield return Play(3);
            Film("c-up");
            Say($"crane: up {Report()}");
            held.Add(Key.S); yield return Play(1.6f); held.Clear();
            yield return Play(1.5f);
            Say($"crane: at {hoist.Pose.At:F2} drop {hoist.Pose.Drop:F2} {Report()}");
            var at=hoist.Case().position;
            yield return Look("d-carried",at+new Vector3(-1.1f,.35f,1.5f),at,60);
            game.Foam.Scrub();
            n=Coat(hoist.Hook+new Vector3(0,.15f,1.2f),hoist.Hook+Vector3.up*.12f,Vector3.right*.08f,Vector3.up*.08f);
            yield return Play(2);
            Say($"crane: {n} hits past the hook {Report()}");
            yield return Look("e-hook",at+new Vector3(-1.1f,.6f,1.5f),hoist.Hook,60);
        }

        static void Lump(Vector3 at,Vector3 normal,float seconds=.06f,bool outer=false) => game.Foam.Take(FoamClump.Mine,new FoamYard.Drop { At=at, Normal=normal, Seconds=seconds, Outer=outer });

        // As in his picture: foam across the sill and up the frame of the open door.
        static void Dress(float x,float z,float half,int side)
        {
            for(float s=-half;s<=half;s+=.03f)
                if(Physics.Raycast(new Vector3(x,.6f,z+s),Vector3.down,out var floor,1.2f)) { Lump(floor.point,floor.normal,.09f); Lump(floor.point+new Vector3(.05f*side,.02f,.01f),floor.normal,.07f); }
            for(int e=-1;e<=1;e+=2)
            for(float y=.1f;y<1.5f;y+=.035f)
                if(Physics.Raycast(new Vector3(x+.02f*side,y,z),Vector3.forward*e,out var jamb,1.4f)) Lump(jamb.point,jamb.normal,.10f);
        }

        static IEnumerator Bodies()
        {
            strip="body-"+game.Hull.Name.ToLowerInvariant();
            film=0;
            var door=game.Hull.Entry;
            int side=door.Out;
            game.Foam.Scrub();
            Charge(1);
            float sill=door.Seal*side;
            Stand(new Vector3(sill-1.3f*side,.05f,door.Z));
            Field("open",true); Field("slide",1f); Field("doorsLocked",false);
            yield return Play(1.2f,0,t=>new Vector3(sill+2*side,.4f,door.Z));
            Say($"body: hatch {game.HatchAperture:F2} sill {sill:F2}");
            Dress(sill-.02f*side,door.Z,.42f,side);
            yield return Play(2.6f,0,t=>new Vector3(sill,.05f,door.Z));
            Film("a-before");
            Say($"body: {game.Foam.All.Count} clumps {game.Foam.All.Sum(c=>c.Blobs.Count)} blobs");
            yield return Clock("idle");
            // Up to the sill and stop on it, eyes down.
            held.Add(Key.W);
            for(int i=0;i<60 && (game.transform.position.x-sill)*side<-.06f;i++) yield return Play(.034f,.1f,_=>new Vector3(sill,.0f,door.Z));
            held.Clear();
            Film("b-stop");
            yield return Play(.8f,0,_=>game.transform.position+new Vector3(.12f*side,-.0f,0));
            Film("c-standing");
            yield return Marks("standing");
            Say($"body: at {game.transform.position:F3}, {game.Foam.All.Sum(c=>c.Dents.Count)} marks");
            yield return Look("d-outside",new Vector3(sill+.9f*side,.55f,door.Z+.55f),new Vector3(sill,.15f,door.Z),52);
            yield return Look("e-low",new Vector3(sill+.55f*side,.12f,door.Z-.25f),new Vector3(sill,.05f,door.Z),52);
            held.Add(Key.LeftCtrl);
            yield return Play(1,0,_=>game.transform.position+new Vector3(.15f*side,0,0));
            Film("f-crouched");
            yield return Look("g-crouched-outside",new Vector3(sill+1.3f*side,.8f,door.Z+.7f),new Vector3(sill,.4f,door.Z),52);
            held.Clear();
            yield return Play(.6f);
            // Back in and look at the prints.
            held.Add(Key.S);
            yield return Play(.7f,.1f,_=>new Vector3(sill,.0f,door.Z));
            held.Clear();
            yield return Play(1,0,_=>new Vector3(sill,.0f,door.Z));
            Film("h-prints");
            yield return Look("i-prints-near",new Vector3(sill-.5f*side,.65f,door.Z+.1f),new Vector3(sill,.02f,door.Z),50);
            // The door cuts through.
            Stand(new Vector3(sill-1.2f*side,.05f,door.Z));
            Field("open",false);
            yield return Play(1.6f,.15f,_=>new Vector3(sill,.5f,door.Z));
            Film("j-door-shut");
            Say($"body: door {game.HatchAperture:F2}, {game.Foam.All.Sum(c=>c.Dents.Count)} marks");
            Field("open",true);
            yield return Play(2,0,_=>new Vector3(sill,.5f,door.Z));
            Film("k-door-open");
            string saved=game.Foam.Capture();
            int marks=game.Foam.All.Sum(c=>c.Dents.Count);
            game.Foam.Restore(saved);
            yield return Play(.5f,0,_=>new Vector3(sill,.0f,door.Z));
            Film("l-after-save");
            Say($"body: saved {saved.Length} letters, marks {marks} and {game.Foam.All.Sum(c=>c.Dents.Count)}, again {game.Foam.Capture()==saved}");
            // Prints in a fresh patch on the deck.
            game.Foam.Scrub();
            Field("open",true);
            float strip_=sill-1.1f*side;
            for(int i=0;i<13;i++) for(int j=0;j<13;j++) if(Physics.Raycast(new Vector3(strip_-.3f+.05f*i,.6f,door.Z-.3f+.05f*j),Vector3.down,out var deck,1)) Lump(deck.point,deck.normal,.07f);
            Stand(new Vector3(strip_-.75f*side,.05f,door.Z));
            yield return Play(2.6f,0,_=>new Vector3(strip_,.0f,door.Z));
            Film("q-patch");
            held.Add(Key.W);
            for(int i=0;i<40 && (game.transform.position.x-strip_)*side<.02f;i++) yield return Play(.034f,.1f,_=>new Vector3(strip_+side,.0f,door.Z));
            held.Clear();
            yield return Play(.8f,0,_=>game.transform.position+new Vector3(.16f*side,0,0));
            Film("r-in-the-patch");
            yield return Look("s-in-the-patch",new Vector3(strip_+.55f*side,.22f,door.Z+.55f),new Vector3(strip_,.05f,door.Z),48);
            held.Add(Key.S);
            yield return Play(1.1f,0,_=>new Vector3(strip_,.0f,door.Z));
            held.Clear();
            yield return Play(1,0,_=>new Vector3(strip_,.0f,door.Z));
            Film("t-prints");
            yield return Look("u-prints",new Vector3(strip_-.45f*side,.55f,door.Z+.3f),new Vector3(strip_,.0f,door.Z),50);
            // Hard foam, a fresh heap on the floor inside.
            game.Foam.Scrub();
            float away=sill-.9f*side;
            for(int i=0;i<9;i++) for(int j=0;j<6;j++) Lump(new Vector3(away-.12f+.05f*j,.02f+(i%3)*.035f,door.Z-.18f+.045f*i),Vector3.up,.12f);
            Dress(sill-.02f*side,door.Z,.42f,side);
            Stand(new Vector3(sill-1.9f*side,.05f,door.Z));
            yield return Play(2.6f);
            foreach(var c in game.Foam.All) c.Age=62;
            yield return Play(1,0,_=>new Vector3(away,.1f,door.Z));
            Film("m-hard");
            Say($"body: solid {game.Foam.All.Count(c=>c.Solid)} of {game.Foam.All.Count}, level {game.Foam.All.Count(c=>c.Up.y>.6f)}");
            held.Add(Key.W);
            float top=0;
            for(int i=0;i<45;i++) { yield return Play(.034f,.15f,_=>new Vector3(sill+side,.4f,door.Z)); top=Mathf.Max(top,game.transform.position.y); if((game.transform.position.x-away)*side>-.02f) break; }
            held.Clear();
            yield return Play(.6f,0,_=>game.transform.position+new Vector3(.12f*side,0,0));
            Say($"body: on hard foam at {game.transform.position:F3}, highest {top:F3}");
            Film("n-on-top");
            yield return Look("o-on-top-outside",new Vector3(away+.8f*side,.5f,door.Z+.8f),new Vector3(away,.1f,door.Z),52);
            Field("open",false);
            yield return Play(1.6f,.15f,_=>new Vector3(sill,.4f,door.Z));
            Film("p-hard-door-shut");
            yield return Clock("hard");
        }

        // How far any sole is under the skin of a clump right now.
        static IEnumerator Marks(string when)
        {
            foreach(bool side in new[]{ true,false })
                if(game.Feet.TryLeg(side,out var knee,out var sole)) Say($"{when}: sole {(side?"left":"right")} {sole:F3} knee {knee:F3} toe {game.Feet.Toe(side):F2}");
            yield break;
        }

        static IEnumerator Clock(string when)
        {

            var watch=new System.Diagnostics.Stopwatch();
            double most=0;
            for(int i=0;i<40;i++)
            {
                watch.Restart();
                game.Foam.Tick(game.Hands,0);
                most=Math.Max(most,watch.Elapsed.TotalMilliseconds);
                yield return Play(.034f);

            }

            watch.Restart();
            for(int i=0;i<60;i++) game.Foam.Tick(game.Hands,0);
            Say($"cost {when}: {watch.Elapsed.TotalMilliseconds/60:F3} ms a frame, worst {most:F2} ms, {game.Foam.All.Count} clumps");
        }


        static IEnumerator Survey()
        {
            bool dray=game.Hull==ShipType.Dray;
            var spots=dray ? new[]{ (new Vector3(0,.05f,6.2f),new Vector3(-2.5f,1.2f,5.4f)),(new Vector3(0,.05f,6.2f),new Vector3(-2.5f,1.2f,7.4f)),(new Vector3(-1,.05f,6.4f),new Vector3(2.4f,1.2f,5.2f)),(new Vector3(-.8f,.05f,6.6f),new Vector3(-1.6f,1.2f,4.6f)) } :
                new[]{ (new Vector3(.9f,.05f,-4.1f),new Vector3(2.6f,1.2f,-3.2f)),(new Vector3(.9f,.05f,-4.1f),new Vector3(2.6f,1.2f,-5.2f)),(new Vector3(1.4f,.05f,-3.4f),new Vector3(.2f,1.2f,-6)),(new Vector3(0,.05f,-3.6f),new Vector3(1.4f,1.2f,-1.4f)),(new Vector3(1,.05f,-3),new Vector3(-1.3f,1.2f,-3.3f)) };
            int n=0;
            foreach(var (feet,at) in spots)
            {
                Stand(feet);
                yield return Play(.8f,0,_=>at);
                Film("survey-"+n++);
            }
            for(float y=.9f;y<1.6f;y+=.3f)
            for(int way=0;way<4;way++)
            for(float s=-8;s<9;s+=.25f)
            {
                var dir=way switch { 0=>Vector3.left, 1=>Vector3.right, 2=>Vector3.forward, _=>Vector3.back };
                foreach(var center in dray ? new[]{ new Vector3(-.6f,y,6.2f) } : new[]{ new Vector3(.9f,y,-4) })
                {
                    var from=center+(way<2 ? Vector3.forward : Vector3.right)*(s*.25f);
                    if(Physics.Raycast(from,dir,out var hit,4)) Say($"wall {way} from {from:F2} hit {hit.point:F3} normal {hit.normal:F2} {hit.collider.name}");
                }
            }
        }
    }
}
#endif
