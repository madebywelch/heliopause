using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Doors open where no sane pilot would: warp with a full hold, the stern at
    // 150 m/s, a step out of a ship in flight. Film strips, one name for each.
    public static partial class LookViews
    {
        static object Gone => Get(game,"Fall");
        static string Fallen => Get(Gone,"State").ToString();

        // From outside, with the clock stopped. Flakes last a single frame, so they
        // are drawn again for as long as the lens needs.
        static IEnumerator Film(string label,Vector3 eye,Vector3 target,float fov)
        {
            Helmet(true);
            var lens=game.eyes;
            Vector3 was=lens.transform.position;
            var look=lens.transform.rotation;
            float angle=lens.fieldOfView;
            var hud=game.GetComponent<Instruments>();
            game.enabled=false;
            hud.enabled=false;
            Time.timeScale=0;
            for(int i=0;i<36;i++)
            {
                lens.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                lens.fieldOfView=fov;
                var mist=Get(game,"mist");
                if(mist!=null) Call(mist,"Tick",0f);
                yield return Frames(1);
            }
            Save(label);
            lens.transform.SetPositionAndRotation(was,look);
            lens.fieldOfView=angle;
            Helmet(false);
            hud.enabled=true;
            game.enabled=true;
            Time.timeScale=1;
        }

        static void Ajar(bool hatch,bool stern)
        {
            typeof(Expedition).GetField("open",Instance).SetValue(game,hatch);
            typeof(Expedition).GetField("slide",Instance).SetValue(game,hatch?1f:0f);
            typeof(Expedition).GetField("spaceSteps",Instance).SetValue(game,hatch);
            if(hatch && !game.steps.Laddered) { Set(game.steps,"Deployment",1f); typeof(BoardingSteps).GetMethod("Pose",Instance,null,Type.EmptyTypes,null).Invoke(game.steps,null); }
            if(game.CargoRamp==null) return;
            Set(game,"RampRequested",stern);
            game.CargoRamp.Pose(stern?1:0,0);
            Physics.SyncTransforms();
        }

        // The same hold for every strip: three cases on deck and two loose cells.
        static void Load(bool loose)
        {
            var jobs=new Shipment[3];
            for(int i=0;i<3;i++)
            {
                jobs[i]=Shipment.EmptyBox();
                jobs[i].Rest=new(1.35f,ShipCargo.Feet,1-i);
                jobs[i].Turn=Quaternion.identity;
                jobs[i].Lashed=true;
                (jobs[i].Id,jobs[i].Slot,jobs[i].Stage,jobs[i].LoadedOnce)=(Guid.NewGuid().ToString("N"),i,FreightStage.Secured,true);
            }
            Expect(game.Manifest.Restore(jobs,900),"a full hold");
            if(!loose) return;
            var ledger=Get(Get(game,"Cells"),"Ledger");
            foreach(var (slot,at) in new[]{(0,new Vector3(-1.1f,.12f,-4.2f)),(1,new Vector3(.9f,.12f,-6.2f))})
            {
                var cell=(FuelCell)Call(ledger,"At",CellPlace.Dock,0,slot);
                if(cell==null) continue;
                Call(ledger,"Take",cell.Id,cell.Revision,0);
                Call(ledger,"SetDown",cell.Id,cell.Revision,0,new FuelCell { Place=CellPlace.Deck, Position=at, Rotation=Quaternion.Euler(0,40*slot,0) });
            }
        }

        static IEnumerator WarpStrip()
        {
            InSpace(145000,.35f);
            Load(true);
            Helmet(false);
            Stand(new Vector3(1.05f,.05f,-6.6f),180,8);
            game.OpenToSpace(ShipAir.Room.Cargo);
            yield return Until("an open stern",()=>game.CargoRamp.Open,900);
            Stand(new Vector3(.2f,.05f,-3.4f),180,8);
            yield return Frames(30);
            yield return Still("doors-warp-0-before");
            yield return Film("doors-warp-0-outside",new Vector3(9,4.2f,-20),new Vector3(0,.8f,-6),46);
            Expect(game.Route.Select(1),"a world to go to");
            for(int turn=0;turn<12;turn++)
            {
                Set("Path",new Orbit(turn*Math.PI/6,0,0));
                game.Route.Observe(game.Path,Vector2.zero);
                if(game.Route.Clear && !game.Route.WaitRequired) break;
            }
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            yield return Frames(2);
            game.Route.Observe(game.Path,game.Attitude);
            Expect(game.Route.Begin(game.Path,game.Rotation),"the warp begins with the stern open");
            Call(game,"WarnOpen");
            int frame=0;
            foreach(int at in new[]{4,14,26,40,60,90,130})
            {
                for(;frame<at;frame++) { Press(); yield return Frames(1); }
                yield return Still($"doors-warp-{at:000}");
                Log($"doors warp frame {at} {Phase} feet {game.transform.position} pull {Get(game.Feet,"Draught")} said {game.Message}");
                if(at is 14 or 26 or 60) yield return Film($"doors-warp-{at:000}-outside",new Vector3(9,4.2f,-20),new Vector3(0,.8f,-6),46);
            }
            Expect(Phase=="Clipped" && !game.Outside,"the line holds the pilot at the sill");
            yield return Film("doors-warp-held",new Vector3(1.4f,1.9f,-11.6f),new Vector3(0,1,-7.6f),52);
            yield return Beside("doors-warp-hold-after",new Vector3(.3f,1.75f,-7.9f),new Vector3(0,.9f,-2),70);
            Set("Path",game.Route.Drop(game.Path));
            Call(game,"EndTransfer");
            Call(Walk,"Release");
        }

        static void Cruise(float height,float speed,float nose=0)
        {
            var site=LandingSite.Current;
            double r=OceanWorld.Radius;
            Set(game,"InOrbit",false);
            OceanWorld.World=0;
            game.Atmosphere.Reset(101,100);
            game.Local.ManualEntry(site.East/r,site.North/r,site.Deck+height,new Vector3(0,0,speed));
            game.StopTurn(Quaternion.Euler(-nose,0,0));
            game.damage.Service();
            Set(game,"GearDown",false);
            Set(game,"EngineOn",true);
            Set(game,"EngineSpool",1f);
            Set(game,"ThrustCut",false);
            Set(game,"Holding",speed==0);
            game.SetLimiter(Expedition.LimiterAt(Mathf.Max(20,speed)));
            Set(game,"Cruising",speed>0);
            typeof(Expedition).GetField("cruiseSpeed",Instance).SetValue(game,speed);
            game.weather.Simulate(game,1e-4f);
        }

        static IEnumerator SpeedStrip()
        {
            Load(false);
            Cruise(260,150);
            Ajar(false,true);
            Helmet(false);
            Stand(new Vector3(.4f,.05f,-3.2f),180,4);
            yield return Frames(40);
            for(int i=0;i<4;i++)
            {
                Press(); yield return Frames(6);
                yield return Still("doors-speed-inside-"+i);
            }
            Log($"doors speed {game.PilotSpeed:F0} m/s ram {Get(game,"Ram")} ramp {game.CargoRamp.SlopeDegrees:F2} drag {game.Mass.DragScale:F2}");
            yield return Film("doors-speed-outside",new Vector3(11,3.4f,-21),new Vector3(0,.7f,-5),46);
            yield return Film("doors-speed-outside-low",new Vector3(-7,-2.2f,-17),new Vector3(0,.4f,-8),52);
            // Walk towards it upright. Boots do not hold.
            Stand(new Vector3(.2f,.05f,-6.6f),180,12);
            int n=0;
            for(int i=0;i<260 && Fallen=="Aboard";i++)
            {
                Press(Key.W); yield return Frames(1);
                if(i%9==0 && n<6) { yield return Still("doors-speed-walk-"+n); Log($"doors walk {n} {game.transform.position} pull {Get(game.Feet,"Draught")}"); n++; }
            }
            Expect(Fallen=="Falling","at 150 m/s the wind takes an upright pilot out of the stern");
            for(int i=0;i<5;i++) { Press(); yield return Frames(i==0?2:7); yield return Still("doors-speed-out-"+i); }
            Log($"doors out {game.transform.position} {Get(Gone,"Speed")}");
            yield return Until("a landing",()=>Fallen=="Aboard",1500);
            yield return Frames(3);
            yield return Still("doors-speed-returned");
            Expect(!game.Outside && game.Message.Contains("picked you up"),"the ship picks them up and it ends in the cabin, "+game.Message);
        }

        static IEnumerator StepStrip()
        {
            Load(false);
            Cruise(150,0);
            Ajar(false,true);
            Helmet(false);
            Stand(new Vector3(0,.05f,-12.5f),180,24);
            yield return Frames(40);
            yield return Still("doors-step-0-on-the-ramp");
            yield return Until("the edge",()=>Fallen=="Falling",240,Key.W);
            for(int i=0;i<8;i++)
            {
                yield return Still("doors-step-fall-"+i);
                if(i==1) yield return Film("doors-step-outside",game.transform.position+new Vector3(5,1.6f,-7),Vector3.Lerp(game.transform.position,new Vector3(0,0,-7),.35f),58);
                // Over the shoulder at the ship, then back to the ground.
                for(int k=0;k<9;k++) { Call(Gone,"Look",new Vector2(i is 2 or 3 ? 9 : i is 5 or 6 ? 9 : 0,i is 2 or 3 ? 4 : i==5 ? -5 : 0)); Press(); yield return Frames(1); }
            }
            Log($"doors fall {Get(Gone,"Height")} {Get(Gone,"Speed")}");
            yield return Until("the ground",()=>Fallen=="Aboard",900);
            yield return Frames(3);
            yield return Still("doors-step-returned");
            // Low enough to land on the feet.
            Cruise(7,0);
            Ajar(false,true);
            Stand(game.CargoRamp.Tip+new Vector3(0,.05f,.5f),180,30);
            yield return Frames(10);
            yield return Until("the edge",()=>Fallen=="Falling",240,Key.W);
            yield return Until("the ground",()=>Fallen=="Afoot",240);
            for(int i=0;i<70;i++) { Press(Key.W); yield return Frames(1); }
            Face((float)typeof(Expedition).GetField("yaw",Instance).GetValue(game)+180,-18);
            Press(); yield return Frames(20);
            yield return Still("doors-step-under-the-ship");
            yield return Film("doors-step-under-outside",game.transform.position+new Vector3(4,1.5f,-5),game.transform.position+new Vector3(0,2.2f,3),62);
            Expect(Fallen=="Afoot" && game.Prompt.Length>0,"on foot below the ship with a way back, "+game.Prompt);
        }

        static IEnumerator SeaStrip()
        {
            Set(game,"InOrbit",false);
            OceanWorld.World=0;
            game.Atmosphere.Reset(101,100);
            game.Local.ManualEntry(0,DryChecks.SeaStation(),2,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            Set(game,"EngineOn",false);
            yield return Frames(240);
            Expect(game.Afloat,"afloat");
            Ajar(true,true);
            Helmet(false);
            Stand(game.Hull.Side.Landing,270,16);
            yield return Frames(20);
            yield return Still("doors-sea-hatch");
            yield return Film("doors-sea-outside",new Vector3(-15,3.4f,-4),new Vector3(-3,-.4f,6),52);
            Stand(new Vector3(0,.05f,-5.5f),180,10);
            yield return Frames(20);
            yield return Still("doors-sea-stern");
            yield return Film("doors-sea-ramp",new Vector3(7,2.4f,-20),new Vector3(0,0,-9),50);
            Stand(game.steps.RampTip,270,20);
            yield return Until("the water",()=>game.Feet.Swimming,400,Key.W);
            for(int i=0;i<150;i++) { Press(Key.W); yield return Frames(1); }
            for(int i=0;i<45;i++) { Call(Gone,"Look",new Vector2(4,0)); Press(); yield return Frames(1); }
            yield return Still("doors-sea-swimming");
            yield return Film("doors-sea-swimmer",game.transform.position+new Vector3(3.5f,2.6f,3),game.transform.position+new Vector3(0,1.2f,0),46);
        }

        // Reverse at the bottom without a pause, another E or an extra tap of W.
        static IEnumerator CrewReturn(bool hold)
        {
            if(!game.steps.Hoisted && !game.steps.Kestrel)
                throw new InvalidOperationException("Set HELIOPAUSE_SHIP to Swift, Kestrel, Heron, Dray or Turnstone for doors-return");
            var door=game.Hull.Entry;
            Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z),90*door.Out,19);
            game.Feet.Reset();
            game.SetHabit(ShipAir.Control.Hatch,true);
            yield return Frames(18);
            yield return Tap(Key.E);
            yield return Frames(76);
            Expect(game.HatchAperture>.99f,"crew hatch opened");
            if(game.steps.Laddered)
            {
                yield return Until("top rung",()=>game.Feet.OnDoorLadder,65,Key.W);
                yield return Until("foot of the ladder",()=>!game.Feet.OnDoorLadder,240,hold ? Key.W : Key.S);
                Expect(game.Outside && game.Feet.Grounded,"stood below the ladder");
                if(hold)
                {
                    yield return Frames(15);
                    Expect(!game.Feet.OnDoorLadder,"holding W never reverses the climb");
                    Press();
                    yield return Frames(2);
                }
                Press(Key.W);
                yield return Frames(1);
                Expect(game.Feet.OnDoorLadder,"the first new W takes the ladder");
            }
            else
            {
                yield return Until("foot of the folding stair",()=>game.transform.position.x*door.Out>Mathf.Abs(game.steps.RampTip.x)+.21f,100,Key.W);
                Face(-90*door.Out,16);
                Press(Key.W);
            }
            float clear=1;
            for(int i=0;i<220 && game.transform.position.x*door.Out>=door.Seal+.4f;i++)
            {
                yield return Frames(1);
                clear=Mathf.Min(clear,game.HatchAperture);
            }
            Expect(clear>.98f,"the door stays clear while the pilot turns on the steps");
            Expect(game.transform.position.x*door.Out<door.Seal+.4f && game.HatchAperture>.98f,"crew hatch clear on return");
            yield return Until("inside the cabin",()=>game.transform.position.x*door.Out<door.Inside-.15f,60,Key.W);
            Press();
            // The door waits until the pilot is clear, then takes its stroke.
            yield return Frames(100);
            Expect(!game.Outside && !game.SideHatchOpen,"crew hatch closed behind the pilot");
            Save(hold?"doors-return-held":"doors-return");
        }

        // A missed foothold calls for the line even on an unburied hull.
        static IEnumerator StrandedStair()
        {
            var door=game.Hull.Entry;
            Stand(game.steps.RampTip+new Vector3(.3f*door.Out,.1f,0),-90*door.Out,-10);
            game.Feet.Reset();
            yield return Frames(40);
            Look(game.steps.HatchBounds.center);
            Set(game.steps,"Fallback",true);
            yield return Frames(1);
            Expect(game.Outside && game.Prompt.Contains("Climb aboard"),"the line is within reach");
            var start=game.transform.position;
            yield return Tap(Key.E);
            Expect(game.ChangingSeat && (game.transform.position-start).magnitude<.1f,"E takes the line without snapping to the cabin");
            yield return Until("through the hatch",()=>!game.ChangingSeat,180);
            Expect(!game.Outside && !game.Lost && game.Recovery==0,"the line reaches the deck without a rescue");
        }

        // The parts of the ladder as they hang now, each a rod of its own transform:
        // two ends, half the thickness, and whether hands and boots belong on it.
        static List<(string name,Transform on,Vector3 a,Vector3 b,float half)> Rods()
        {
            var ladder=game.steps.Ladder;
            float first=(float)Get(ladder,"first");
            var rods=new List<(string,Transform,Vector3,Vector3,float)>();
            var sections=(Transform[])Get(ladder,"sections");
            for(int i=0;i<sections.Length;i++)
            {
                for(int s=-1;s<=1;s+=2) rods.Add(("upright",sections[i],new(s*.205f,0,0),new(s*.205f,-BoardingLadder.Length,0),.012f));
                for(float y=first;y<BoardingLadder.Length-.03f;y+=BoardingLadder.Pitch) rods.Add(("rung",sections[i],new(-.205f,-y,0),new(.205f,-y,0),.013f));
                if(i==0) rods.Add(("rung",sections[i],new(-.205f,0,0),new(.205f,0,0),.015f));
            }
            float high=.86f-ladder.Hinge.y-.065f;
            foreach(var rail in (Transform[])Get(ladder,"rails")) rods.Add(("rail",rail,Vector3.zero,Vector3.up*high,.015f));
            return rods;
        }

        // Corners of a drawn mesh, also of one that only the graphics card still has.
        static readonly Dictionary<Mesh,Vector3[]> corners=new();
        static Vector3[] Corners(Mesh mesh)
        {
            if(corners.TryGetValue(mesh,out var known)) return known;
            if(mesh.isReadable) return corners[mesh]=mesh.vertices;
            Expect(mesh.GetVertexAttributeFormat(VertexAttribute.Position)==VertexAttributeFormat.Float32,"plain positions in "+mesh.name);
            int stream=mesh.GetVertexAttributeStream(VertexAttribute.Position), stride=mesh.GetVertexBufferStride(stream)/4, offset=mesh.GetVertexAttributeOffset(VertexAttribute.Position)/4;
            using var buffer=mesh.GetVertexBuffer(stream);
            var raw=new float[mesh.vertexCount*stride];
            buffer.GetData(raw);
            var points=new Vector3[mesh.vertexCount];
            for(int i=0;i<points.Length;i++) points[i]=new(raw[i*stride+offset],raw[i*stride+offset+1],raw[i*stride+offset+2]);
            return corners[mesh]=points;
        }

        // How far every part of the suit is from every kind of rod, in millimetres.
        // Below zero it is inside. The sill is the deck behind the edge.
        static SortedDictionary<string,float> Gaps(Rungway way)
        {
            var gaps=new SortedDictionary<string,float>(StringComparer.Ordinal);
            var rods=Rods();
            void Measure(string part,Transform on,Vector3[] points)
            {
                void Keep(string kind,float gap)
                {
                    string key=part+" "+kind;
                    if(!gaps.TryGetValue(key,out float least) || gap<least) gaps[key]=gap;
                }
                foreach(var rod in rods)
                {
                    var to=rod.on.worldToLocalMatrix*on.localToWorldMatrix;
                    var line=rod.b-rod.a;
                    float square=line.sqrMagnitude, least=float.PositiveInfinity;
                    foreach(var point in points)
                    {
                        var p=to.MultiplyPoint3x4(point)-rod.a;
                        float t=Mathf.Clamp01(Vector3.Dot(p,line)/square);
                        least=Mathf.Min(least,(p-line*t).sqrMagnitude);
                    }
                    Keep(rod.name,1000*(Mathf.Sqrt(least)-rod.half));
                }
                foreach(var point in points)
                {
                    var p=on.TransformPoint(point)-way.Edge;
                    float inside=-Vector3.Dot(p,way.Out);
                    if(inside>0) Keep("sill",1000*Mathf.Max(p.y,-inside));
                }
            }
            foreach(var part in game.transform.GetComponentsInChildren<MeshRenderer>())
                if(!part.forceRenderingOff && Array.IndexOf(SuitModel.Limbs,part.name)>=0 && part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    Measure(part.name,part.transform,Corners(filter.sharedMesh));
            foreach(var skin in game.transform.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if(skin.name!="Working hand" || !skin.sharedMesh.isReadable) continue;
                var baked=new Mesh();
                skin.BakeMesh(baked,true);
                Measure(skin.transform.parent.name.StartsWith("Left",StringComparison.Ordinal) ? "LeftGrip" : "RightGrip",skin.transform,baked.vertices);
                UnityEngine.Object.Destroy(baked);
            }
            return gaps;
        }

        // Down the ladder and up again, from the side: he is stopped in mid step, on
        // the rungs and while he crosses the edge, and every frame is measured.
        static IEnumerator LadderStrip(bool loads=false)
        {
            if(!game.steps.Laddered) throw new InvalidOperationException("Choose a ship with a boarding ladder for doors-ladder");
            var door=game.Hull.Entry;
            Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z),90*door.Out,19);
            game.Feet.Reset();
            yield return Frames(18);
            bool porch=Wanted("doors-kestrel");
            if(porch) game.SetHabit(ShipAir.Control.Hatch,false);
            var target=game.steps.RampStart+Vector3.down*.04f;
            var eye=target+new Vector3(5.2f,.42f,2.25f);
            // Across the pad, where one judges the hull round the door.
            var pad=target+new Vector3(9.4f,.25f,3.4f);
            if(porch)
            {
                yield return Film("doors-kestrel-shut",eye,target,52);
                yield return Film("doors-kestrel-shut-10m",pad,target,40);
            }
            yield return Tap(Key.E);
            yield return Frames(90);
            Expect(game.HatchAperture>.99f,"crew hatch opened");
            if(porch)
            {
                yield return Until("ladder down",()=>game.steps.Ladder.Out==1,100);
                yield return Film("doors-kestrel-open",eye,target,52);
                yield return Film("doors-kestrel-open-10m",pad,target,40);
            }
            if(!loads) { yield return LadderTrip(); yield break; }

            var baseline=new int[2];
            var cargo=game.Freight.Snapshot();
            game.Pack.Store.Clear();
            foreach(string load in Wanted("doors-canister") ? new[]{"free","canister"} : porch ? new[]{"free","case"} : new[]{"free","case","kit","cell"})
            {
                Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z),90*door.Out,19);
                game.Feet.Reset();
                yield return Frames(20);
                int peer=game.FreightPeer;
                Lift(load);
                yield return Frames(20);
                yield return LadderTrip(load,baseline,!porch && Environment.GetEnvironmentVariable("HELIOPAUSE_GAPS_ONLY")!="1");
                if(!porch)
                {
                    Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z-.24f*door.Out),90*door.Out,19);
                    game.Feet.Reset();
                    yield return Frames(20);
                    Log($"ladder offset 240 mm {load}");
                    yield return LadderTrip(load,baseline,false);
                }
                if(load=="case")
                {
                    var job=game.Freight.CarriedBy(peer);
                    Expect(job!=null && game.Tools.Carrying,"case in hand again");
                    Expect(game.Freight.Restore(cargo,game.Freight.Credits),"restore hold after case climb");
                }
                if(load is "kit" or "canister")
                {
                    var tool=load=="kit" ? Inventory.Tool.Kit : Inventory.Tool.Canister;
                    Expect(game.Pack.Held==tool && game.Tools.Current==tool,load+" in hand again");
                    game.Pack.Stow();
                    game.Pack.Store.Clear();
                }
                if(load=="cell")
                {
                    var held=game.Cells.Held;
                    Expect(held!=null,"cell in hand again");
                    Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z),90*door.Out,19);
                    game.Feet.Reset();
                    yield return Frames(20);
                    yield return Until("descending",()=>game.Feet.OnDoorLadder && Get(Get(game.Feet,"climber"),"phase").ToString()=="On",160,Key.W);
                    Press(Key.Space);
                    yield return Frames(1);
                    Expect(!game.Feet.OnRungs && game.Feet.OnBack,"cell stays on back in fall");
                    Press();
                    yield return Until("landed with cell",()=>game.Feet.Grounded,120);
                    Expect(!game.Feet.OnBack && game.Cells.Held==held,"same cell after landing");
                }
            }
            if(porch) yield return Porch(door);
        }

        static void Lift(string load)
        {
            int peer=game.FreightPeer;
            if(load=="case")
            {
                Expect(game.Freight.Box(peer),"lift ore box");
                var box=game.Freight.CarriedBy(peer);
                for(int i=0;i<5;i++) Expect(box.Take(Stuff.Lump(Matter.Iron,.6f))==1,"load ore box");
            }
            if(load=="canister")
            {
                var can=ItemStack.Of(Inventory.Tool.Canister);
                can.Charge=ItemStack.OilCapacity;
                Expect(game.Pack.Store.Add(can),"pack full canister");
                game.Pack.Use(game,0);
                Expect(game.Pack.LadderTool==can.Item,"lift canister");
            }
            if(load=="kit")
            {
                Expect(game.Pack.Store.Add(Inventory.Tool.Kit),"pack kit");
                game.Pack.Use(game,0);
                Expect(game.Pack.KitInHand,"lift kit");
            }
            if(load=="cell")
            {
                var ledger=game.Cells.Ledger;
                if(ledger.All.Count==0) ledger.Issue(peer);
                var cell=ledger.All[0];
                int revision=cell.Revision;
                Expect(ledger.Take(cell.Id,revision,peer) && !ledger.Take(cell.Id,revision,peer+1),"one pilot gets cell");
            }
        }

        // His, and there once: the box and the cell by their number, the kit by its count.
        static string InHands(string load)
        {
            int n=0;
            if(load=="case") for(int i=0;i<game.Freight.Capacity;i++) if(game.Freight[i]!=null) n++;
            if(load=="cell") foreach(var cell in game.Cells.Ledger.All) if(cell.Place==CellPlace.Hands) n++;
            if(load=="kit") n=game.Pack.Store.Holds(Inventory.Tool.Kit);
            string id=load=="case" ? game.Freight.CarriedBy(game.FreightPeer)?.Id : load=="cell" ? game.Cells.Held?.Id.ToString() : game.Pack.KitInHand ? "kit" : null;
            return $"{id??"nobody"} of {n}";
        }

        // A load on the back through a whole save, a ship that flies off and the sea.
        static IEnumerator LadderKept()
        {
            if(!game.steps.Laddered) throw new InvalidOperationException("Set HELIOPAUSE_SHIP to Dray or Turnstone for doors-keep");
            var door=game.Hull.Entry;
            void AtDoor() { Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z),90*door.Out,19); game.Feet.Reset(); }
            AtDoor();
            yield return Frames(18);
            yield return Tap(Key.E);
            yield return Frames(90);
            Expect(game.HatchAperture>.99f,"crew hatch opened");
            game.Pack.Store.Clear();
            foreach(string load in new[]{"case","kit","cell"})
            {
                Expect(game.Manifest.Restore(new Shipment[0],900),"an empty hold");
                game.Pack.Store.Clear();
                AtDoor();
                yield return Frames(20);
                Lift(load);
                string mine=InHands(load);
                IEnumerator Down()
                {
                    yield return Until("half way down",()=>game.Feet.OnDoorLadder && Get(Get(game.Feet,"climber"),"phase").ToString()=="On" &&
                        (float)Get(Get(game.Feet,"climber"),"u")<.6f*((Rungway)Get(Get(game.Feet,"climber"),"way")).Most,200,Key.W);
                    Press();
                    yield return Frames(15);
                }
                yield return Down();
                var hung=game.transform.position;
                string text=JsonUtility.ToJson(Journey.Portrait(game));
                IEnumerator Back()
                {
                    game.Fall.End();
                    var state=JsonUtility.FromJson<JourneyRecord>(text);
                    Expect(state.Now.Valid && state.Now.Pilot.Ladder==1,"the save knows the ladder");
                    Expect(game.Manifest.RestoreSaved(state),"the freight of the save");
                    game.RestoreJourney(state,state.Now);
                    yield return Frames(60);
                }
                yield return Back();
                float off=(game.transform.position-hung).magnitude;
                Log($"kept {load} {InHands(load)} was {mine}, {1000*off:F0} mm from the rung, on {game.Feet.OnDoorLadder} back {game.Feet.OnBack}");
                Expect(game.Feet.OnDoorLadder && game.Feet.OnBack && !game.Tools.Carrying && off<.05f,"wakes on the rung with the load on the back");
                Expect(InHands(load)==mine,"the same load, once, after the save");
                yield return Until("up after the save",()=>!game.Feet.OnDoorLadder,300,Key.W);
                Press();
                yield return Frames(20);
                Expect(!game.Outside && game.Feet.Grounded && !game.Feet.OnBack && InHands(load)==mine,"aboard with it in the hands");

                // She hovers with him on the rungs, then flies off and draws the ladder in.
                yield return Back();
                Cruise(9,0);
                yield return Frames(30);
                Expect(game.Feet.OnDoorLadder && game.Feet.OnBack,"he rides on the ladder of a hovering ship");
                Cruise(9,Expedition.Brisk+5);
                yield return Until("the ladder goes",()=>!game.Feet.OnRungs,200);
                Expect(game.Feet.OnBack && InHands(load)==mine,"it stays on the back as he falls");
                yield return Until("the ground",()=>Fallen=="Afoot" && game.Feet.Grounded,400);
                yield return Frames(3);
                Log($"flown {load} {InHands(load)}, {Fallen}, back {game.Feet.OnBack}");
                Expect(!game.Feet.OnBack && InHands(load)==mine,"in the hands on the ground");

                yield return Back();
                AtDoor();
                game.Local.ManualEntry(0,DryChecks.SeaStation(),2,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                Set(game,"EngineOn",false);
                yield return Frames(240);
                Expect(game.Afloat,"afloat");
                AtDoor();
                yield return Frames(20);
                yield return Until("the ladder over the sea",()=>game.Feet.OnDoorLadder && Get(Get(game.Feet,"climber"),"phase").ToString()=="On",200,Key.W);
                Press(Key.Space);
                yield return Frames(1);
                Press();
                Expect(game.Feet.OnBack && !game.Feet.OnRungs,"it stays on the back as he drops to the sea");
                yield return Until("the sea",()=>game.Feet.Swimming,200);
                yield return Frames(3);
                Log($"sea {load} {InHands(load)}, back {game.Feet.OnBack}");
                Expect(!game.Feet.OnBack && InHands(load)==mine,"a swimmer has it in his hands again");
                yield return Back();
                yield return Until("up again",()=>!game.Feet.OnDoorLadder,300,Key.W);
                Press();
                yield return Frames(10);
            }
        }

        // Between the pressure door and the cover nobody is shut in, by hand or by
        // the setting. From the ground the open hatch can be shut.
        static IEnumerator Porch(ShipType.Doorway door)
        {
            game.SetHabit(ShipAir.Control.Hatch,true);
            foreach(float x in new[]{3.35f,3.7f,4.05f})
            {
                Stand(new Vector3(x,.04f,door.Z),90,19);
                game.Feet.Reset();
                yield return Frames(75);
                Expect(game.HatchBlocked && game.HatchAperture>.99f,$"hatch waits for the pilot on the porch at {x}");
            }
            game.SetHabit(ShipAir.Control.Hatch,false);
            yield return Until("the ladder from the porch",()=>game.Feet.OnDoorLadder,90,Key.W);
            yield return Until("the ground",()=>!game.Feet.OnDoorLadder,200,Key.W);
            Press();
            yield return Frames(75);
            Expect(game.HatchAperture>.99f,"hatch stays open unless set to close");
            var ground=game.transform.position;
            Stand(new Vector3(5.9f,ground.y+.05f,door.Z),-90,0);
            game.Feet.Reset();
            yield return Frames(20);
            Log($"porch: on the ground at {game.transform.position:F2}, prompt {game.Prompt}");
            Expect(game.Outside && game.Prompt.Contains("Close side door"),"the open hatch is in reach from the ground");
            yield return Tap(Key.E);
            yield return Frames(120);
            Expect(!game.SideHatchOpen && game.steps.Ladder.Rails==0,"hatch shut and ladder away from the ground");
            Expect(game.Prompt.Contains("Open side door"),"the same place opens it again");
        }

        // Work in the moving load's axes. Include the web outside the back corners.
        static void LoadGaps(string load,string phase,string at,SortedDictionary<string,(float gap,string at)> least)
        {
            // Film freezes the game before LateUpdate can put the load in place.
            if(!game.enabled) return;
            var spine=game.Feet.Spine;
            var mount=spine.parent.parent.Find("Ladder load");
            var back=(LadderLoad)Get(game.Tools,"back");
            bool held=back.Swing==0;
            var item=load switch
            {
                "case"=>held ? (Transform)Get(game.Tools,"cargo") : (Transform)Get(back,"parcel"),
                "canister"=>held ? ((Transform[])Get(game.Tools,"items"))[(int)Inventory.Tool.Canister] : (Transform)Get(back,"canister"),
                "kit"=>held ? ((Transform[])Get(game.Tools,"items"))[(int)Inventory.Tool.Kit] : (Transform)Get(back,"bundle"),
                _=>held ? ((CellHands)Get(game.Tools,"cells")).HeldCell : ((FuelCellBody)Get(back,"battery")).Root
            };
            Expect(item && item.gameObject.activeInHierarchy,"visible "+load+" during "+phase);
            if(held) mount=item;
            at+=$" swing {back.Swing:F3}";
            var half=load=="case" ? FreightCase.Size*.5f : load=="cell" ? FuelCellKit.Half : new Vector3(.084f,.084f,.046f);
            var center=held ? item.TransformPoint(0,load=="kit"?-.037f:0,0) : mount.TransformPoint(0,0,-half.z-.002f);
            if(load=="canister")
            {
                var bounds=item.GetComponent<MeshFilter>().sharedMesh.bounds;
                center=item.TransformPoint(bounds.center);
                half=bounds.extents;
                var can=game.Pack.Store.Slots[0];
                Expect(can.Charge==ItemStack.OilCapacity && Mathf.Abs(game.Load.Kg-can.Kg)<.001f,"one full canister");
                if(game.Feet.LadderGrip) Expect(!game.Tools.Visible && game.Pack.Held==Inventory.Tool.None,"both hands free");
            }
            if(held) half=Vector3.Scale(half,item.lossyScale);
            else half+=new Vector3(0,.004f,.002f);
            if(back.Swing<=.81f)
            {
                var handle=item.TransformPoint(load=="case" ? FreightCase.Handle : load=="cell" ? FuelCellKit.Handle : Vector3.zero);
                Vector3 grip;
                if(held)
                {
                    var glove=((Transform)Get(game.Tools,"mount")).Find("Right grip");
                    Expect(glove && glove.GetComponent<MeshRenderer>().enabled && glove.gameObject.activeInHierarchy,"first-person grip on "+load);
                    grip=glove.position;
                    // CellHands grips the bail two centimetres towards the shoulder.
                    if(load=="cell") handle=item.TransformPoint(FuelCellKit.Grip(FuelCellKit.Raised)+Vector3.right*.02f);
                }
                else
                {
                    var palm=game.Feet.LoadRig.Right.Wrist.Find("Working hand");
                    Expect(palm && palm.gameObject.activeInHierarchy,"working glove on "+load);
                    grip=palm.TransformPoint(Glove.Grip(Glove.Shape.Handle).position+new Vector3(-.001f,0,.003f));
                }
                Keep("grip error (negative)",-Vector3.Distance(grip,handle));
                if(held ? !least.ContainsKey(load+" held pack") : back.Swing<.12f) Log($"handoff {load} {at} grip {spine.InverseTransformPoint(handle):F3}");
            }
            void Keep(string kind,float metres)
            {
                string key=load+" "+(held ? "held" : phase)+" "+kind;
                if(!least.TryGetValue(key,out var was) || metres*1000<was.gap) least[key]=(metres*1000,at);
            }
            var inverse=Quaternion.Inverse(mount.rotation);
            float Gap(Vector3 point)
            {
                var p=inverse*(point-center);
                var d=new Vector3(Mathf.Abs(p.x),Mathf.Abs(p.y),Mathf.Abs(p.z))-half;
                return Vector3.Max(d,Vector3.zero).magnitude+Mathf.Min(0,Mathf.Max(d.x,Mathf.Max(d.y,d.z)));
            }
            var chest=spine.Find("Chest").GetComponent<MeshFilter>();
            float pack=float.PositiveInfinity;
            foreach(var p in Corners(chest.sharedMesh)) pack=Mathf.Min(pack,Gap(chest.transform.TransformPoint(p)));
            Keep("pack",pack);
            foreach(var rod in Rods())
            {
                var a=rod.on.TransformPoint(rod.a);
                var b=rod.on.TransformPoint(rod.b);
                // Distance to a box is convex along a straight rail.
                float lo=0,hi=1;
                for(int i=0;i<24;i++)
                {
                    float d=(hi-lo)/3;
                    if(Gap(Vector3.Lerp(a,b,lo+d))<Gap(Vector3.Lerp(a,b,hi-d))) hi-=d;
                    else lo+=d;
                }
                Keep(rod.name,Gap(Vector3.Lerp(a,b,(lo+hi)*.5f))-rod.half);
            }
            // Door gasket dimensions from DrayWalls and DrillerWalls.
            var door=game.Hull.Entry;
            bool dray=game.Hull==ShipType.Dray;
            for(int side=-1;side<=1;side+=2)
                for(int i=0;i<=220;i++)
                    Keep("jamb",Gap(new(door.Out*door.Seal,i*.01f,door.Z+side*(dray?.58f:.5f))));
            // Conservative clearance to solid hull colliders, expanding all faces together.
            string obstacle="";
            bool Hits(float extra)
            {
                foreach(var hit in Physics.OverlapBox(center,half+Vector3.one*extra,mount.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(!hit.transform.IsChildOf(game.transform)) { obstacle=hit.name; return true; }
                return false;
            }
            float low=-half.z+.001f,high=.5f;
            for(int i=0;i<14;i++)
            {
                float mid=(low+high)*.5f;
                if(Hits(mid)) high=mid;
                else low=mid;
            }
            at+=" "+obstacle;
            Keep("hull",low);
        }

        static IEnumerator LadderTrip(string load=null,int[] baseline=null,bool pictures=true)
        {
            foreach(bool down in new[]{true,false})
            {
                string way=down ? "down" : "up";
                var least=new SortedDictionary<string,(float gap,string at)>(StringComparer.Ordinal);
                var taken=new HashSet<string>();
                var after=load!=null && load!="free" ? game.gameObject.AddComponent<Afterwards>() : null;
                Press(Key.W);
                yield return Until("the ladder "+way,()=>game.Feet.OnDoorLadder,90,Key.W);
                int frames=0;
                for(;frames<600 && game.Feet.OnDoorLadder;frames++)
                {
                    var climber=Get(game.Feet,"climber");
                    var rungs=(Rungway)Get(climber,"way");
                    string phase=Get(climber,"phase").ToString();
                    float u=(float)Get(climber,"u"), t=(float)Get(climber,"t");
                    string at=FormattableString.Invariant($"{phase} u {u:F2} t {t:F2}");
                    if(load!=null)
                    {
                        // The coroutine resumes after Walk but before LateUpdate moves the load.
                        if(frames>0) Expect(game.Feet.OnBack && !game.Tools.Carrying,"hands free on ladder");
                        if(after)
                        {
                            after.Then=()=>LoadGaps(load,phase,at,least);
                            var swing=((LadderLoad)Get(game.Tools,"back")).Swing;
                            if(game.Feet.LadderGrip) Expect(swing==1,"load strapped before first grip");
                            if(pictures && !down && load=="case" && phase=="Take" && swing is >.40f and <.62f && taken.Add("swing"))
                            {
                                var hip=game.Feet.Spine.position+Vector3.up*.14f;
                                yield return Film("doors-load-swing",hip+(game.Hull==ShipType.Turnstone ? Vector3.back : Vector3.forward)*2.8f+rungs.Out*1.4f+Vector3.up*.35f,hip,48);
                            }
                        }
                        string shot=phase=="Over" && t>.55f ? "door" : phase=="On" ?
                            u>=rungs.Most*.5f ? "middle" : "bottom" : null;
                        if(pictures && !down && shot!=null && taken.Add(shot))
                        {
                            var middle=game.transform.position+Vector3.up*1.03f;
                            var offset=(game.Hull==ShipType.Turnstone?Vector3.back:Vector3.forward)*2.8f+rungs.Out*1.4f+Vector3.up*.35f;
                            if(load=="canister" && shot=="middle")
                                yield return Film("doors-canister",middle+offset,middle,47);
                            if(load=="case")
                            {
                                var manifest=game.Freight;
                                string id=manifest.CarriedBy(game.FreightPeer).Id;
                                Expect(manifest.Restore(manifest.Snapshot(),manifest.Credits) && manifest.CarriedBy(game.FreightPeer)?.Id==id,"case survives manifest restore");
                                yield return Film("doors-load-"+shot,middle+offset,middle,47);
                            }
                        }
                        Press(Key.W);
                        yield return Frames(1);
                        continue;
                    }
                    var gaps=Gaps(rungs);
                    // The rungs and the edge apart, or one hides what the other does.
                    foreach(var (part,gap) in gaps)
                    {
                        string key=(phase is "Over" or "Back" ? "edge " : "rungs ")+part;
                        if(!least.TryGetValue(key,out var was) || gap<was.gap) least[key]=(gap,at);
                    }
                    // Quarters of the way over the edge, and halves of a step on the rungs.
                    string stop=phase=="On" ? "step-"+Mathf.RoundToInt(2*u) : phase.ToLowerInvariant()+"-"+Mathf.RoundToInt(4*t);
                    if(taken.Add(stop))
                    {
                        Log($"ladder {way} {taken.Count:00} {stop} at {at} feet {game.transform.position:F3}");
                        foreach(var (key,gap) in gaps) if(gap<3 || key.Contains("Grip") || key.Contains("Boot")) Log($"ladder {way} {stop} {key} {gap:F1} mm");
                        var middle=new Vector3(rungs.Edge.x,0,rungs.Edge.z)+rungs.Out*.28f+Vector3.up*(game.transform.position.y+.95f);
                        // Turnstone's door slides forward. Look down from aft and outboard to see the gloves clear the rails.
                        var offset=game.Hull==ShipType.Turnstone
                            ? Vector3.back*2.1f+rungs.Out*2.3f+Vector3.up*.9f
                            : Vector3.forward*3.1f+rungs.Out*.9f;
                        yield return Film($"doors-ladder-{way}-{taken.Count:00}-{stop}",middle+offset,middle,44);
                    }
                    Press(Key.W);
                    yield return Frames(1);
                }
                Press();
                if(after)
                {
                    for(int i=0;i<30;i++)
                    {
                        string at="return "+i;
                        after.Then=()=>LoadGaps(load,"return",at,least);
                        yield return Frames(1);
                    }
                    UnityEngine.Object.Destroy(after);
                }
                else yield return Frames(20);
                if(load!=null)
                {
                    int at=down?0:1;
                    Log($"load {load} {way} {game.Load.Kg} kg {frames} frames");
                    if(load=="free") baseline[at]=frames;
                    Expect(!game.Feet.OnDoorLadder && (load=="free" || frames>baseline[at]),"ladder pace "+load+" "+way);
                }
                Expect(!game.Feet.OnDoorLadder,"came off the ladder on the way "+way);
                foreach(var (key,(gap,at)) in least) Log($"ladder {way} least {key} {gap:F1} mm at {at}");

                if(load!=null && load!="free")
                    Expect(((LadderLoad)Get(game.Tools,"back")).Swing==0,"load returned after standing");
            }
        }

        static IEnumerator Doorways()
        {
            deadline+=1800;
            game.GetComponent<Instruments>().enabled=true;
            if(Wanted("doors-dig"))
            {
                yield return Home();
                Stand(new Vector3(.76f,.04f,.14f),94.48f,12.18f);
                game.Feet.Reset();
                yield return Frames(24);
                if(!game.HatchRequested) yield return Tap(Key.E);
                yield return Frames(100);
                yield return TakeMultiTool();
                SetMode(HeldTools.ClawMode.Dig);
                yield return Frames(60);
                Log($"doors-dig eye {game.eyes.transform.position:F3} open {game.HatchAperture} ready {game.Cutter.Ready} prompt {game.Prompt}");
                Expect(game.HatchAperture>.98f && !game.PointingAtDoor && game.Cutter.Ready,"aim through Swift's open door with Dig");
                yield return Still("doors-dig");
            }
            if(Wanted("doors-return"))
            {
                yield return CrewReturn(false);
                if(game.steps.Laddered) yield return CrewReturn(true);
                else if(game.steps.Hoisted) yield return StrandedStair();
            }
            if(Wanted("doors-keep")) yield return LadderKept();
            if(Wanted("doors-canister") || Wanted("doors-load") || Wanted("doors-kestrel")) yield return LadderStrip(true);
            if(Wanted("doors-ladder")) yield return LadderStrip();
            if(Wanted("doors-warp")) yield return WarpStrip();
            if(Wanted("doors-speed")) yield return SpeedStrip();
            if(Wanted("doors-step")) yield return StepStrip();
            if(Wanted("doors-sea")) yield return SeaStrip();
        }
    }
}
