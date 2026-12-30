#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The Turnstone's model against its drawing: poses, orders, levels, what one walks on and the doors. Copied
    // beside the runtime by Look/render.sh and run as the view turnstone-checks. The poses and the ways on foot
    // come from Tools/Blender/turnstone/check.py.
    static class TurnstoneChecks
    {
        [Serializable] sealed class Placed { public string name; public float[] m; }
        [Serializable] sealed class PoseRow { public string name; public float[] values; public Placed[] bodies; public Vector3[] hose; }
        [Serializable] sealed class PoseFile { public PoseRow[] poses; }
        [Serializable] sealed class Way { public string name; public float height; public Vector3[] points; }
        [Serializable] sealed class WayFile { public Way[] routes; }

        static int failures;
        // Counts and goes on, so that one run tells everything.
        static void Expect(bool ok,FormattableString what)
        {
            string text=FormattableString.Invariant(what);
            Debug.Log($"LOOK turnstone {(ok?"PASS":"FAIL")} {text}");
            if(!ok) failures++;
        }

        static void Require(bool ok,FormattableString what)
        {
            string text=FormattableString.Invariant(what);
            if(!ok) throw new InvalidOperationException("Turnstone check failed: "+text);
            Debug.Log("LOOK turnstone PASS "+text);
        }

        static T Read<T>(string file) => JsonUtility.FromJson<T>(File.ReadAllText(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE")??".","Tools/Tests/Turnstone",file)));

        internal static IEnumerator Run(Expedition game)
        {
            // High above the site, where nothing else is solid.
            var berth=new GameObject("Turnstone berth").transform;
            berth.position=new(0,900,0);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var ship=TurnstoneModel.Build(berth);
            Debug.Log(FormattableString.Invariant($"LOOK turnstone loads in {clock.Elapsed.TotalMilliseconds:F0} ms"));
            ship.enabled=false;
            Table(ship);
            Shipyard();
            MastContacts();
            Poses(ship);
            Orders(ship);
            Levels(ship);
            Cargo(ship);
            ship.Solidify();
            yield return Walks(ship);
            yield return Falls(ship);
            if(game.Hull==ShipType.Turnstone)
            {
                var faces=game.Foam.Drawn;
                for(int i=0;i<300 && !faces.Ready;i++) yield return null;
                Require(faces.Cast(new(.82f,8,-4),Vector3.down,4,out var hit) &&
                    faces.Of(hit.collider,out var hold) && hold.Body==game.Model.Rig.Body("Tower"),
                    $"foam on the folded starboard post belongs to the moving mast");
            }
            Object.Destroy(berth.gameObject);
            Require(failures==0,$"{failures} of the checks on foot failed");
        }



        static void WellAdvice(Expedition game,CrewFrame frame)
        {
            Require(game.Drill.Over(frame,out var bed),$"the starter bed is under the drill");
            frame.Rotation=Quaternion.AngleAxis(9.93f,Vector3.right);
            Require(game.Drill.Over(frame,out _) && Avionics.WellCue(game,frame,bed,true).cue=="SELECT DRILL TO START PUMPING",
                $"just inside the tilt limit the pilot can drill");
            frame.Rotation=Quaternion.AngleAxis(9.94f,Vector3.right);
            Require(!game.Drill.Over(frame,out _) && Avionics.WellCue(game,frame,bed,true)==("TOO STEEP TO DRILL","TRY FLATTER GROUND OR LEVEL A PAD"),
                $"just beyond the tilt limit the pilot gets a way to proceed");
            frame.Landed=false;
            Require(Avionics.WellCue(game,frame,bed,true).cue=="LAND LEVEL ON ALL FOUR FEET",
                $"banking in flight says nothing about the slope below");
        }

        // Drive the actual host and guest decoders without sockets, a flight
        // store, or a live crew. Let the hull pose come from the landed ship.
        internal static void CrewWell(Expedition game)
        {
            WellAdvice(game,game.WellFrame);
            var snapshot=game.Drill.Capture();
            var pilot=new CrewPilot { Peer=1, Aboard=1, Name="Rowan", Ship=game.Hull.Id, Heard=true, Frame=game.WellFrame };
            var home=new CrewPilot { Peer=0, Aboard=0, Name="Home", Ship=game.Hull.Id, Heard=true };
            CrewWells Machine(bool host)
            {
                var crew=new CrewSession(game);
                typeof(CrewSession).GetProperty("IsHost").SetValue(crew,host);
                typeof(CrewSession).GetProperty("Me").SetValue(crew,host?home:pilot);
                typeof(CrewSession).GetProperty("Pilots").SetValue(crew,new[]{home,pilot});
                return new CrewWells(crew,game);
            }
            using var host=Machine(true);
            using var guest=Machine(false);
            static Verdict Hear(CrewWells side,int from,params byte[] payload)
            {
                using var r=new BinaryReader(new MemoryStream(payload));
                return side.Receive(from,r);
            }
            host.Joined(1);
            byte start=(byte)WellOrder.Start;
            Require(Hear(host,1,start,0)==Verdict.Malformed && Hear(host,1,start)==Verdict.Ignored &&
                !host.See(1).Attached,$"malformed and unseated wishes leave the well untouched");
            pilot.Frame.Seated=true;
            Require(Hear(host,1,start)==Verdict.Applied,$"a seated guest may start a drill on its own bed");
            for(int i=0;i<54;i++) host.Tick(WellState.Step,false);
            Require(Hear(host,1,(byte)WellOrder.Halt)==Verdict.Applied,$"pilot stops the mast halfway");
            host.Tick(1,false);
            var halfway=host.See(1);
            Require(halfway.Clock==13.5f && Hear(guest,0,CrewWells.Encode(1,halfway))==Verdict.Applied,
                $"guest receives the stopped clock");
            using var motion=new WellMotion();
            var ship=game.Model.Rig;
            motion.Show(ship,null,guest.See(1),0);
            Require(ship.Works["tower"]==.5f,$"guest sees the mast at 45 degrees");
            Require(Hear(host,1,(byte)WellOrder.Resume)==Verdict.Applied,$"pilot continues from halfway");
            host.Tick(WellState.Step,false);
            Require(host.See(1).Clock==13.75f,$"mast continues without starting over");
            Require(Hear(host,1,(byte)WellOrder.Pull)==Verdict.Applied,$"pilot reverses from halfway");
            for(int i=0;i<55;i++) host.Tick(WellState.Step,false);
            motion.Show(ship,null,host.See(1),0);
            Require(!host.See(1).Attached && ship.Works["tower"]==0,$"mast folds flat again");
            game.Drill.Own=snapshot.Own;
            Require(Hear(host,1,start)==Verdict.Applied,$"pilot starts again");
            for(int i=0;i<100;i++) host.Tick(1,false);
            var loaded=host.See(1);
            var bytes=CrewWells.Encode(1,loaded);
            // Both machines share the fixture. Empty the guest view before replay.
            game.Drill.Store.Restore(null);
            Require(loaded.Grams>0 && Hear(guest,1,bytes)==Verdict.Malformed && game.Drill.Store.Used(loaded.Bed)==0 &&
                Hear(guest,0,bytes)==Verdict.Applied && guest.See(1).Grams==loaded.Grams &&
                loaded.Grams==game.Drill.Store.Used(loaded.Bed),$"only the host can deliver the load {loaded.Grams} g");
            // Build 0255 well record, two pipes out and the third stroke underway.
            var saved=JsonUtility.FromJson<WellRecord>(
                @"{""Own"":{""Bed"":{""Kind"":2,""Seep"":true},""Clock"":50.25,""Phase"":1}}");
            var reopened=new Drilling();
            reopened.Open(default,saved);
            motion.Show(ship,null,reopened.Own,0);
            Require(saved.Valid(ShipType.Turnstone) && reopened.Own.Phase==Pump.Stopped && reopened.Own.Stock==74 &&
                reopened.Own.Depth==saved.Own.Depth &&
                ship.Works["tower"]==1,$"saved pipes reopen at depth with the mast upright");
            motion.Show(ship,null,snapshot.Own,0);
            host.Left(1);
            host.Joined(1);
            var restored=host.See(1);
            Require(!restored.Running && restored.Grams==loaded.Grams && restored.Valid,$"returning guest recovers the same load with pump stopped");
            var dry=restored;
            dry.Phase=Pump.Dry;
            dry.Used=dry.Bed.Stock;
            dry.Grams=dry.Kind=0;
            game.Drill.Own=dry;
            game.Drill.Store.Restore(new[] { new Drawdown { Bed=dry.Bed, Grams=dry.Used } });
            host.Tick(0,false);
            Require(host.See(1).Used==dry.Used && Hear(host,1,(byte)WellOrder.Return)==Verdict.Applied,
                $"the idle guest sees the exhausted bed and can return oil");
            host.Tick(WellState.Step,false);
            int returned=restored.Grams-host.See(1).Grams;
            Require(returned>0 && game.Drill.Own.Phase==Pump.Stopped && game.Drill.Own.Grams==0 &&
                game.Drill.Own.Used==dry.Used-returned && game.Drill.Own.Used==host.See(1).Used,
                $"the other dry rig sees the return and waits for its pilot");
            var previous=game.Drill.Capture();
            previous.Own=dry;
            game.Drill.Open(default,previous);
            Require(game.Drill.Own.Phase==Pump.Stopped && game.Drill.Own.Used==dry.Used-returned,
                $"an older stale gauge recovers from the recorded drawdown");
            game.Drill.Open(default,snapshot);
        }

        internal static void Grips(Expedition game)
        {
            var ship=game.Model.Rig;
            var drawing=TurnstonePlan.Load();
            var motion=new WellMotion();
            var model=game.Model.GetComponent<TurnstoneModel>();
            float miss=0;
            for(int i=0;i<=76;i++)
            {
                var drum=drawing.drums[i%2];
                var state=new WellState { Phase=Pump.Stopped, Clock=WellState.Raise+i*WellState.Feed+.24f };
                motion.Show(ship,model,state,0);
                var pick=i==0 ? drum.head : drum.places[37-(i-1)/2];
                var grip=ship.Works.At(drum.hand).TransformPoint(drum.grip);
                miss=Mathf.Max(miss,(grip-ship.Works.At(drum.body).TransformPoint(pick)).magnitude);
                state.Clock=WellState.Raise+i*WellState.Feed+1.86f;
                motion.Show(ship,model,state,0);
                grip=ship.Works.At(drum.hand).TransformPoint(drum.grip);
                var axis=ship.Root.TransformPoint(drawing.pipe.well);
                miss=Mathf.Max(miss,new Vector2(grip.x-axis.x,grip.z-axis.z).magnitude);
            }
            // Synthetic stopped strokes also cover the last length in the
            // drums, beyond the beds a pilot can reach at the first landing.
            var prior=game.Drill.Own;
            try
            {
                foreach(int rod in new[]{0,10,76,10,0})
                {
                    float clock=WellState.Raise+rod*WellState.Feed+(WellState.Joint+WellState.Feed)*.5f;
                    var state=new WellState { Phase=Pump.Stopped, Clock=clock };
                    game.Drill.Own=state;
                    motion.Show(ship,model,state,0);
                    game.damage.SetSurvey(game,true);
                    var skin=ship.Works.At("String").Find("Survey string")?.GetComponent<MeshRenderer>();
                    Require(skin && skin.enabled && !skin.forceRenderingOff,$"survey shows the head after {rod} pipes");
                    var mesh=skin.GetComponent<MeshFilter>().sharedMesh;
                    var vertices=mesh.vertices;
                    var indices=mesh.GetIndices(0);
                    var top=indices.Max(i=>vertices[i].y);
                    float foot=drawing.pipe.tip-(rod+.5f)*drawing.pipe.length;
                    Require(Mathf.Abs(top-(rod+1)*drawing.pipe.length)<.001f && Mathf.Abs(skin.transform.position.y-foot)<.001f,
                        $"survey reaches from the drive to the head at {foot:0.00} m");
                    game.damage.SetSurvey(game,false);
                    Require(!skin.enabled && !model.All.Any(p=>p.Body=="String" && p.Skin.forceRenderingOff),
                        $"ordinary collar restored after {rod} pipes");
                }
            }
            finally
            {
                game.damage.SetSurvey(game,false);
                game.Drill.Own=prior;
                motion.Show(ship,model,prior,0);
            }
            Require(miss<.008f,$"77 grips from slot to well, worst offset {miss*1000:0.0} mm");
        }

        internal static void Wells()
        {
            var well=new WellState();
            var store=new PoolStore();
            var bed=new Pool { Kind=Pool.Brine, East=44, North=-122 };
            var oil=new Pool { Kind=Pool.Oil, East=12, North=-64, Seep=true };
            Sound(oil);
            bool Ask(WellOrder action,Pool pool) => well.Order(action,store,pool,true);
            Require(well.Valid && !well.Order(WellOrder.Start,store,bed,false) &&
                !Ask(WellOrder.Start,default) && !Ask(WellOrder.Resume,bed),$"dry land without a signal and unsupported hulls cannot start a well");
            Require(Ask(WellOrder.Start,bed) && !Ask(WellOrder.Start,bed),$"the screws are set once");
            well.Advance(store,true,false);
            Require(well.Phase==Pump.Stopped && well.Grams==0 && !Ask(WellOrder.Resume,oil) && Ask(WellOrder.Resume,bed),
                $"a power loss holds the rig, and only the same hole resumes");
            int ticks=0;
            while(well.Phase==Pump.Sinking && ticks++<1000) well.Advance(store,true,true);
            Require(well.Phase==Pump.Drawing && well.Grams==0 && well.Valid && Math.Abs(well.Depth-bed.Depth)<.01f,
                $"the bit reaches {well.Depth} m before the first gram");
            while(well.Grams==0 && ticks++<1000) well.Advance(store,true,true);
            Require(well.Grams==12500 && Ask(WellOrder.Rate,bed),$"first quarter second {well.Grams} g");
            int before=well.Grams;
            well.Advance(store,true,true);
            Require(well.Grams-before is >6100 and <=6250 && Ask(WellOrder.Rate,bed),$"half flow {well.Grams-before} g");
            while(well.Running && ticks++<4000) well.Advance(store,true,true);
            Require(well.Phase==Pump.Full && well.Valid && well.Grams==WellState.Load && well.Volume==10000 &&
                well.Grams==store.Used(bed),$"brine stops at {well.Kg} kg in {well.Volume} L after {ticks*WellState.Step} s");
            var save=new WellRecord { First=oil, Beds=store.Capture(), Own=well };
            var read=JsonUtility.FromJson<WellRecord>(JsonUtility.ToJson(save));
            var again=new Drilling();
            again.Open(default,read);
            Require(read.Valid(ShipType.Turnstone) && !read.Valid(ShipType.Kestrel) && again.Own.Grams==well.Grams &&
                again.Store.Used(bed)==well.Grams,$"both sides of the transfer survive a save");
            read.Beds[0].Grams=-1;
            Require(!read.Valid(ShipType.Turnstone),$"negative drawdown is rejected");
            Require(Ask(WellOrder.Return,bed),$"the ship can return its load");
            for(int t=0;t<1500 && well.Running;t++) well.Advance(store,true,true);
            Require(well.Grams==0 && store.Used(bed)==0 && Ask(WellOrder.Pull,bed),$"return is lossless");
            for(int t=0;t<400 && well.Running;t++) well.Advance(store,true,true);
            Require(!well.Attached && well.Valid && Ask(WellOrder.Start,oil),$"after recovery both feet and tanks are free");
            for(int t=0;t<4000 && well.Running;t++) well.Advance(store,true,true);
            Require(well.Phase==Pump.Full && well.Valid && well.Grams==11620000 && well.Volume==WellState.Litres && well.Stock==71 &&
                store.Move(bed,1000,ref well)==0,$"light oil reaches {well.Volume} L before the weight limit and will not mix with brine");
            var first=default(WellState);
            var second=default(WellState);
            store.Restore(new[]{new Drawdown { Bed=bed, Grams=bed.Stock-2700 }});
            store.Move(bed,1700,ref first);
            store.Move(bed,1700,ref second);
            Require(first.Grams==1700 && second.Grams==1000 && store.Used(bed)==bed.Stock &&
                !second.Order(WellOrder.Start,store,bed,false),$"two crews share the last {first.Grams+second.Grams} g exactly");
        }

        static void Sound(Pool bed)
        {
            var store=new PoolStore();
            var well=new WellState { Bed=bed, Phase=Pump.Sinking };
            var rig=new RigSound();
            int joints=0;
            for(int tick=0;tick<301;tick++)
            {
                rig.Tick(well,1,WellState.Step);
                if(rig.Strike) joints++;
                if((rig.Oil+rig.Draw>0)!=(well.Front>0) || rig.Feed>0 && well.StrokeShare==0)
                    throw new InvalidOperationException($"well sound disagrees with movement at {tick}");
                well.Advance(store,true,true);
            }
            rig.Tick(well,1,WellState.Step);
            Require(joints==6 && well.Grams==7262 && rig.Oil>0 && rig.Draw==0,$"head and five pipes, full flow on arrival");
            well.Throttled=true;
            well.Advance(store,true,true);
            rig.Tick(well,1,WellState.Step);
            Require(rig.Oil>0 && rig.Draw>0,$"half flow mixes rush and draw");
            var pull=well;
            var draining=rig;
            pull.Order(WellOrder.Pull,store,bed,true);
            while(pull.Front>0)
            {
                float level=draining.Oil+draining.Draw;
                pull.Advance(store,true,true);
                draining.Tick(pull,1,WellState.Step);
                float next=draining.Oil+draining.Draw;
                if(next>=level || (next>0)!=(pull.Front>0))
                    throw new InvalidOperationException($"oil did not fade with the glass at {pull.Front}");
            }

            var back=well;
            var reverse=new RigSound();
            back.Order(WellOrder.Return,store,bed,true);
            reverse.Tick(back,1,WellState.Step);
            back.Advance(store,true,true);
            reverse.Tick(back,1,WellState.Step);
            Require(back.Grams<well.Grams && reverse.Oil>0 && reverse.Draw>0,$"oil pumped back through the glass");

            store.Restore(new[]{new Drawdown { Bed=bed, Grams=bed.Stock-300 }});
            well.Throttled=false;
            well.Advance(store,true,true);
            rig.Tick(well,1,WellState.Step);
            Require(rig.Oil==0 && rig.Draw>0,$"a depleted seep draws air");
            well.Advance(store,true,true);
            rig.Tick(well,1,WellState.Step);
            Require(well.Phase==Pump.Dry && rig.Draw+rig.Oil==0,$"the last ten grams end the draw");

            // The last joint on this 20 m bed is less than a work step above bottom.
            var shortBed=new Pool { Kind=Pool.Oil, East=-16502, North=11136 };
            well=new WellState { Bed=shortBed, Phase=Pump.Sinking, Clock=76.25f };
            rig.Tick(well,1,WellState.Step);
            well.Advance(store,true,true);
            well.Advance(store,true,true);
            rig.Tick(well,1,2*WellState.Step);
            Require(well.Phase==Pump.Drawing && rig.Strike && rig.Feed==0,$"a missed update still seats the final section");
            rig.Tick(well,1,WellState.Step);
            Require(!rig.Strike,$"the last section seats only once");

            // Soil gives way to rock in the middle of a stroke.
            well=new WellState { Bed=bed, Phase=Pump.Sinking, Clock=WellState.Raise+WellState.Joint+1 };
            rig=new RigSound();
            rig.Tick(well,1,WellState.Step);
            well.Advance(store,true,true);
            rig.Tick(well,1,WellState.Step);
            Require(rig.Feed>0 && rig.Stone==0,$"soil keeps the soft feed");
            well.Advance(store,true,true);
            rig.Tick(well,1,WellState.Step,true);
            Require(rig.Feed==0 && rig.Stone>0,$"rock takes the place of the soft feed");
            well.Phase=Pump.Stopped;
            rig.Tick(well,1,WellState.Step,true);
            Require(rig.Feed+rig.Stone==0,$"a halted bit is silent");
        }

        static void Table(TurnstoneModel ship)
        {
            var plan=ship.Rig.Plan;
            var type=ShipType.Turnstone;
            for(int i=0;i<4;i++)
                Require((type.Legs[i].Sole-plan.legs[i].sole).magnitude<.002f && (type.Legs[i].Socket-plan.legs[i].socket).magnitude<.002f,$"ShipType and the plan agree on leg {plan.legs[i].name}");
            Require((type.Deck.Spawn-plan.spawn).magnitude<.02f && (type.Deck.Helm-plan.seats[0].position).magnitude<.02f && (type.Deck.Helm+type.Deck.Eye-plan.seats[0].eye).magnitude<.02f && (type.Deck.HelmExit-plan.seats[0].exit).magnitude<.03f,$"ShipType and the plan agree on spawn and helm");
            foreach(var part in ship.Parts.Parts) if(part.Path=="") throw new InvalidOperationException("A part without a path");
            foreach(var solid in plan.colliders) if(!ship.Rig.At(solid.body)) throw new InvalidOperationException("No body "+solid.body);
            foreach(var lamp in plan.lamps) if(!ship.Rig.At(lamp.body)) throw new InvalidOperationException("No body "+lamp.body);
            Require(plan.rooms.All(r=>ship.Parts.Parts.Any(p=>p.Path==r.path)),$"every room has parts of its own");
        }

        // What the loader of hulls with a plan makes of the same table.
        static void Shipyard()
        {
            var ship=ShipType.Turnstone;
            var plan=ShipPlan.Load(ship.Plan);
            Require(plan.bodies.Length==TurnstonePlan.Load().motion.Length && plan.main.Length==2 && plan.lift.Length==4 && plan.openings.Length==4 && plan.legs.Length==4,$"ShipPlan reads the table: {plan.bodies.Length} bodies, {plan.colliders.Length} solids, {plan.openings.Length} doors");
            var form=ship.Form;
            Require(form.Hull.Length==plan.sweep.Length && form.Hull.Max(b=>(new Vector3(Mathf.Abs(b.center.x),Mathf.Abs(b.center.y),Mathf.Abs(b.center.z))+b.extents).magnitude)<ship.Reach,$"{form.Hull.Length} boxes for flight with {form.Stations.Length} bearings lie within {ship.Reach} m");
            foreach(var (at,room) in new[]{(new Vector3(1.35f,1.2f,5.4f),ShipAir.Room.Engineering),(new Vector3(-1,1.2f,5.4f),ShipAir.Room.Cabin),(new Vector3(1.4f,3,5.7f),ShipAir.Room.Cabin),(new Vector3(0,2.5f,9.4f),ShipAir.Room.Cabin),(new Vector3(1.2f,2.4f,7.3f),ShipAir.Room.WetRoom)})
                Require(ship.Air.At(at)==room,$"{at:F1} belongs to {room}");
            for(int i=0;i<4;i++) Require((ship.Outlets[4+i].Point-plan.lift[i].point).magnitude<.01f && ship.Outlets[4+i].Body==plan.lift[i].body,$"{plan.lift[i].name} blows where the table says");
        }

        static void MastContacts()
        {
            var ship=ShipType.Turnstone;
            var line=new HullShape();
            var across=Vector3.right*15;
            void Pass(Vector3 at,float raised,bool expected)
            {
                bool hit=CrewContacts.Sweep(ship,ShipType.Swift,at-across,at+across,Quaternion.identity,out var contact,raised);
                Require(hit==expected && (!hit || contact.A.y>5),$"Swift crossing at {at} with mast {raised} strikes {expected} at {contact.A}");
                line.Fit(ship,0,raised);
                Require(line.Meets(at-across,at+across,.02f,out _,out _)==expected,$"line at {at} with mast {raised} meets steel {expected}");
            }
            var aft=new Vector3(0,5.9f,-6);
            var high=new Vector3(0,12,2.3f);
            Pass(high,0,false);
            Pass(aft,0,true);
            Pass(aft,1,false);
            Pass(high,1,true);
            Pass(new(0,10,-2.6f),WellMotion.Tower(13.5f),true);
            Pass(high,0,false);
        }

        static float Apart(Matrix4x4 a,float[] m)
        {
            float worst=0;
            for(int r=0;r<3;r++) for(int c=0;c<4;c++) worst=Mathf.Max(worst,Mathf.Abs(a[r,c]-m[r*4+c]));
            return worst;
        }

        static void Poses(TurnstoneModel ship)
        {
            var rig=ship.Rig;
            var file=Read<PoseFile>("poses.json");
            float worst=0, bow=0;
            string where="";
            int count=0;
            var hose=ship.GetComponentsInChildren<MeshFilter>(true).First(f=>f.name=="Drive hose");
            foreach(var pose in file.poses)
            {
                for(int i=0;i<pose.values.Length;i++) rig[rig.Plan.channels[i].name]=pose.values[i];
                rig.Pose();
                var home=rig.Root.worldToLocalMatrix;
                foreach(var body in pose.bodies)
                {
                    float d=Apart(home*rig.At(body.name).localToWorldMatrix,body.m);
                    count++;
                    if(d>worst) (worst,where)=(d,body.name+" in "+pose.name);
                }
                // The middle of a ring of the hose is the mean of its twelve points.
                ship.SendMessage("LateUpdate");
                var points=hose.sharedMesh.vertices;
                for(int k=0;k<pose.hose.Length;k++)
                {
                    var middle=Vector3.zero;
                    for(int j=0;j<12;j++) middle+=points[k*7*12+j]/12;
                    bow=Mathf.Max(bow,(middle-pose.hose[k]).magnitude);
                }
            }
            Require(worst<.0006f,$"{file.poses.Length} poses, {count} bodies stand where the drawing has them, worst {worst*1000:F2} mm at {where}");
            Require(bow<.0005f,$"the drive hose hangs as drawn, worst {bow*1000:F2} mm");
        }

        static void Orders(TurnstoneModel ship)
        {
            var rig=ship.Rig;
            foreach(var (order,from,to) in new[]{("work","parked","work"),("leave","work","flight"),("search","flight","search")})
            {
                rig.Set(from);
                // The orders move the rig. The drill seat stays where it was.
                float seat=rig["drill seat"]=1;
                rig.Begin(order);
                float seconds=0;
                while(rig.Working && seconds<120)
                {
                    rig.Tick(1f/60);
                    seconds+=1f/60;
                }
                var end=rig.Plan.states.First(s=>s.name==to).values;
                var off=rig.Plan.channels.Where((channel,i)=>
                {
                    if(channel.name is "drive" or "string" or "arm starboard" or "arm port") return false;
                    float expected=channel.name=="drill seat"?seat:end[i];
                    return Mathf.Abs(rig[channel.name]-expected)>.001f;
                }).Select(channel=>channel.name).ToArray();
                Require(!rig.Working && off.Length==0,$"order {order} ends in {to} after {seconds:F0} s{(off.Length==0?"":", but not "+string.Join(", ",off))}");
            }
            // An order at the wrong moment must stop, not break anything.
            rig.Set("work");
            Require(rig.Refusal("leg Fore port",1)=="screws",$"the leg waits for the screws to retract");
            rig.Set("parked");
            Require(rig.Refusal("well",0)=="screws",$"the seal waits for the screws to deploy");
            Require(rig.Refusal("leg Fore port",1)==null,$"the parked leg can retract without the obsolete stair");
            rig.Set("flight");
            Require(rig.Refusal("crew door",1)==null,$"the crew door is independent of the obsolete stair");
            Require(rig.Refusal("drive",5.4f)=="tower" && rig.Refusal("arm port",55)=="tower",$"drive and arms wait for the tower");
            rig.Set("work");
            bool between=rig.Refusal("reach port",.3f)=="arm port";
            rig["arm port"]=145.4f;
            Require(between && rig.Refusal("reach port",.3f)==null && rig.Refusal("reach port",0)==null,$"an arm reaches out only at the well and at its drum");
            rig.Set("parked");
            rig["screws"]=1;
            var orders=rig.Plan.orders.First(o=>o.name=="work");
            Require(orders.steps[0].set[0].channel=="screws",$"work begins with the screws");
            bool refused=false;
            try { rig["drive"]=float.NaN; } catch(ArgumentException) { refused=true; }
            rig["drive"]=99;
            Require(refused && rig["drive"]==rig.Plan.channels.First(c=>c.name=="drive").max,$"a channel refuses nonsense and stops at its end");
            rig.Set("work");
        }

        static void Levels(TurnstoneModel ship)
        {
            var detail=ship.Detail;
            var plan=ship.Rig.Plan;
            var costs=new List<(int triangles,int batches)>();
            for(int i=0;i<plan.levels.Length;i++)
            {
                Require(ship.All.Any(part=>part.Level==i && part.Body=="Tower"),$"{plan.levels[i].asset} carries the moving mast");
                detail.Force(i);
                costs.Add(detail.Cost());
                Debug.Log($"LOOK turnstone level {plan.levels[i].asset} draws {costs[i].triangles} triangles in {costs[i].batches} batches");
            }
            // What stands on the field of view of the owner's window.
            float grain=2000*Mathf.Tan(30*Mathf.Deg2Rad)/1466;
            var seen=new List<(float away,int triangles,int batches)>();
            foreach(var (name,eye) in new[]{("at the drill",new Vector3(1.42f,1.8f,3.9f)),("at the helm",new Vector3(0,2.52f,9.45f)),("at the door",new Vector3(6.5f,.5f,5)),("5 m off",new Vector3(10.4f,.5f,2)),
                ("20 m off",new Vector3(25.5f,.5f,2)),("30 m off",new Vector3(35.5f,.5f,2)),("80 m off",new Vector3(85,1,2)),("150 m off",new Vector3(155,2,2)),("200 m off",new Vector3(205,2,2))})
            {
                detail.Refresh(ship.transform.TransformPoint(eye),grain);
                var (triangles,batches)=detail.Cost();
                seen.Add((eye.x,triangles,batches));
                Debug.Log($"LOOK turnstone {name}: {triangles} triangles in {batches} batches, {(detail.Whole<0?"each group for itself":plan.levels[detail.Whole].asset)}");
            }
            Require(seen.Take(4).All(s=>s.triangles<2657889 && s.batches<1472),$"no place is dearer than Kestrel's 2657889 triangles in 1472 batches");
            Require(seen[4].triangles*4<seen.Take(3).Max(s=>s.triangles),$"a quarter from 20 m: {seen[4].triangles} of {seen.Take(3).Max(s=>s.triangles)}");
            Require(seen[7].triangles<8000,$"few triangles from 150 m: {seen[7].triangles}");
            // Walk away and back in small steps. A level may change once each way at every boundary.
            int changes=0, was=int.MinValue;
            for(float x=6;x<240;x+=.05f)
            {
                detail.Refresh(ship.transform.TransformPoint(new(x+.12f*Mathf.Sin(x*40),1,2)),grain);
                if(detail.Whole!=was) (was,changes)=(detail.Whole,changes+1);
            }
            Require(changes==plan.levels.Count(l=>l.whole)+1,$"{changes-1} changes of the whole ship on the way out, none back and forth");
        }

        static void Cargo(TurnstoneModel ship)
        {
            var detail=ship.Detail;
            detail.Force(1);
            ship.Pipes(ship.Plan.pipe.count);
            int full=detail.Cost().triangles;
            ship.Pipes(0);
            int none=detail.Cost().triangles;
            ship.Pipes(37);
            int some=detail.Cost().triangles;
            Require(full>none && Mathf.Abs((some-none)*(ship.Plan.pipe.count/37f)-(full-none))<2*ship.Plan.pipe.count,$"the drums empty one by one, {(full-none)/ship.Plan.pipe.count} triangles a pipe, from one mesh");
            ship.Pipes(ship.Plan.pipe.count);
        }

        const int Layer=0;
        static IEnumerator Walks(TurnstoneModel ship)
        {
            var rig=ship.Rig;
            var ground=new GameObject("Ground").AddComponent<BoxCollider>();
            ground.transform.SetParent(ship.transform.parent,false);
            ground.center=new(0,-1.72f,0);
            ground.size=new(60,1,60);
            foreach(string state in new[]{"parked","work"})
            {
                rig.Set(state);
                foreach(string door in new[]{"crew door","pool door","shop door","toilet door"}) rig[door]=1;
                rig.Pose();
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                Ways(ship,state);
            }
            // Whatever the drill does, the way to its screen stays open: tower rising, first
            // pipes, a later joint as after Continue, and the same clocks again on recovery.
            var crew=new GameObject("Crew").transform;
            crew.SetParent(ship.transform.parent,false);
            var driven=ShipRig.Of(crew,ShipType.Turnstone);
            using(var motion=new WellMotion())
                foreach(float at in new[]{15,29.5f,WellState.Raise+1,WellState.Raise+4*WellState.Feed+3})
                {
                    motion.Show(driven,null,new WellState { Phase=Pump.Stopped, Clock=at },0);
                    foreach(var channel in rig.Plan.channels) if(!channel.name.EndsWith(" door")) rig[channel.name]=driven.Works[channel.name];
                    rig.Pose();
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                    Ways(ship,FormattableString.Invariant($"drill at {at:0.0} s"),"drill");
                }
            Object.Destroy(crew.gameObject);
            foreach(string door in new[]{"crew door","pool door","shop door","toilet door"})
            {
                rig[door]=0;
                rig.Pose();
                Physics.SyncTransforms();
                var opening=rig.Plan.openings.First(o=>o.channel==door);
                var at=ship.transform.TransformPoint(opening.center-Vector3.up*(opening.size.y*.5f-.95f));
                Expect(Physics.CheckCapsule(at-Vector3.up*.55f,at+Vector3.up*.55f,.2f),$"{door} shuts its opening");
            }
        }

        static void Ways(TurnstoneModel ship,string state,string only="")
        {
            foreach(var way in Read<WayFile>("routes.json").routes.Where(w=>w.name.Contains(only)))
                foreach(bool back in new[]{false,true})
                {
                    var points=back ? way.points.Reverse().ToArray() : way.points;
                    var start=ship.transform.TransformPoint(points[0]);
                    if(back)
                    {
                        // Only the first point has its height. Find the floor under the last one.
                        float from=way.name.StartsWith("deck") ? 2.6f : way.name.Contains("loft") ? 3.4f : way.name.Contains("cab") ? 2.9f : 1.7f;
                        start=ship.transform.TransformPoint(new(points[0].x,from,points[0].z));
                        Physics.SphereCast(start,.25f,Vector3.down,out var under,4);
                        start=under.point;
                        start.x=ship.transform.TransformPoint(points[0]).x;
                        start.z=ship.transform.TransformPoint(points[0]).z;
                    }
                    var pilot=Pilot(ship,start+Vector3.up*.06f,way.height);
                    // Footing on a level ship at 60 Hz, fully crouched and supported.
                    bool crouched=way.height<1.76f;
                    if(crouched) pilot.center=Vector3.up*(.89f-(1.76f-way.height)*.5f);
                    float stride=(crouched ? 1.02f : 1.6f)/60;
                    float down=crouched ? .025f : .05f;
                    string stuck="";
                    for(int i=1;i<points.Length && stuck=="";i++)
                    {
                        var goal=ship.transform.TransformPoint(points[i]);
                        float left=12;
                        while(true)
                        {
                            var way3=goal-pilot.transform.position;
                            way3.y=0;
                            if(way3.magnitude<.09f) break;
                            left-=1f/60;
                            if(left<0) { stuck=$" stuck at {ship.transform.InverseTransformPoint(pilot.transform.position):F2} before point {i}"; break; }
                            pilot.Move(way3.normalized*Mathf.Min(way3.magnitude,stride)+Vector3.down*down);
                        }
                    }
                    Expect(stuck=="",$"{state}: {way.name}{(back?", back":"")} on foot{stuck}, ends at {ship.transform.InverseTransformPoint(pilot.transform.position):F2}");
                    Object.DestroyImmediate(pilot.gameObject);
                }
        }

        static CharacterController Pilot(TurnstoneModel ship,Vector3 feet,float height=1.76f)
        {
            var pilot=new GameObject("Walker").AddComponent<CharacterController>();
            (pilot.radius,pilot.height,pilot.center,pilot.slopeLimit,pilot.stepOffset,pilot.skinWidth)=(.285f,height,new(0,.5f*height+.022f,0),45,.25f,.022f);
            pilot.enabled=false;
            pilot.transform.position=feet;
            pilot.enabled=true;
            Physics.SyncTransforms();
            return pilot;
        }

        // Push a suit in every direction from many places. Nobody may end up in the well, under a floor or inside a wall.
        static IEnumerator Falls(TurnstoneModel ship)
        {
            var random=new System.Random(11);
            foreach(string state in new[]{"work","parked"})
            {
                ship.Rig.Set(state);
                Physics.SyncTransforms();
                int count=0;
                var lost=new List<string>();
                foreach(var (from,low) in new[]{(new Vector3(-1.53f,.2f,2.9f),.1f),(new Vector3(1.5f,.2f,1.2f),.1f),(new Vector3(1.3f,.05f,5.05f),-.05f),(new Vector3(-.7f,1.3f,8.3f),-.05f),(new Vector3(1.76f,2.3f,3f),-1.3f),(new Vector3(-1.76f,2.3f,1f),-1.3f)})
                    for(int k=0;k<24;k++)
                    {
                        var pilot=Pilot(ship,ship.transform.TransformPoint(from)+Vector3.up*.05f);
                        float turn=(float)random.NextDouble()*360;
                        for(int i=0;i<420;i++)
                        {
                            if(i%70==0) turn+=(float)random.NextDouble()*200-100;
                            pilot.Move(Quaternion.Euler(0,turn,0)*Vector3.forward*(3f/60)+Vector3.down*.06f);
                        }
                        var at=ship.transform.InverseTransformPoint(pilot.transform.position);
                        bool well=Mathf.Abs(at.x)<.72f && at.z is >1.62f and <3.08f && at.y<2;
                        // The drill room steps down to y=.05 before the pool door (turnstone/facts.py, LANDING).
                        bool landing=at.x is >=1.18f and <=2.10f && at.z is >=3.56f and <=4.10f && at.y>=0;
                        if(well || (at.y<low && !landing)) lost.Add($"from {from} to {at:F2}");
                        count++;
                        Object.DestroyImmediate(pilot.gameObject);
                    }
                Expect(lost.Count==0,$"{state}: {count-lost.Count} of {count} walks at random stay on their floors and out of the well {string.Join(", ",lost.Take(6))}");
                yield return null;
            }
        }
    }
}
#endif
