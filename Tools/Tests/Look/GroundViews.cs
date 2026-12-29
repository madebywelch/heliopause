using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // What the feet meet against what the eye sees. HELIOPAUSE_LOOK_VIEWS=ground
    // measures both at random places on every world, after approaches that change
    // their mind while the terrain is still hidden and after long low flights.
    // Then it flies the owner's landing on Rime from Vesper with real keys.
    // ground-survey and ground-land run those parts alone.
    public static partial class LookViews
    {
        // Reads the position of every drawn pixel of the pilot's camera.
        sealed class SeenGround : ScriptableRenderPass, IDisposable
        {
            const int Width=48, Height=27;
            readonly Material material=new(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/SeenGround.shader"));
            readonly RTHandle sheet=RTHandles.Alloc(Width,Height,UnityEngine.Experimental.Rendering.GraphicsFormat.R32G32B32A32_SFloat,name:"Seen ground");

            internal SeenGround()
            {
                renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
                RenderPipelineManager.beginCameraRendering+=Begin;
            }

            void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera==game.eyes) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                var target=graph.ImportTexture(sheet);
                var blit=new RenderGraphUtils.BlitMaterialParameters(resources.activeColorTexture,target,material,0);
                using var builder=graph.AddBlitPass(blit,passName:"Seen ground",returnBuilder:true);
                builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
            }

            // Positions in the ship's frame. Sky has no depth and is left out.
            internal IEnumerable<Vector3> Read()
            {
                var read=AsyncGPUReadback.Request(sheet.rt,0);
                read.WaitForCompletion();
                if(read.hasError) throw new InvalidOperationException("Cannot read the drawn ground.");
                return read.GetData<Vector4>().ToArray().Where(p=>p.w>0).Select(p=>(Vector3)p);
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering-=Begin;
                sheet.Release();
                UnityEngine.Object.Destroy(material);
            }
        }

        static Vector3 Plumb => Quaternion.Inverse(game.Rotation)*Vector3.up;
        static (double east,double north) Under(Vector3 local)
        {
            var arm=game.Rotation*local;
            return (game.Local.Latitude*OceanWorld.Radius+arm.x,game.Local.Longitude*OceanWorld.Radius+arm.z);
        }
        static float HeightOf(Vector3 local) => game.Local.Position.y+(game.Rotation*local).y;

        // The first streamed ground or rock on a ray, as wheels and boots find it.
        static bool Felt(Vector3 from,Vector3 way,float reach,out RaycastHit nearest)
        {
            nearest=default;
            bool found=false;
            foreach(var hit in Physics.RaycastAll(from,way,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider is MeshCollider && hit.collider.name is "Ocean island" or "Fractured basalt" && (!found || hit.distance<nearest.distance))
                    (nearest,found)=(hit,true);
            return found;
        }

        // Height of the walked ground above the published floor, or infinity
        // where there is nothing to stand on within two hundred metres.
        static float Step(Vector3 local)
        {
            var (east,north)=Under(local);
            if(!OceanWorld.TryFloor(east,north,out float floor)) return float.PositiveInfinity;
            float worst=float.PositiveInfinity;
            var start=local+Plumb*(floor+100-HeightOf(local));
            foreach(var hit in Physics.RaycastAll(start,-Plumb,200,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider.name=="Ocean island" && Mathf.Abs(100-hit.distance)<Mathf.Abs(worst)) worst=100-hit.distance;
            return worst;
        }

        // Largest gaps in metres between the solid ground and the drawn ground,
        // the drawn rocks and the published floor.
        struct GroundGap { internal float seen,rock,floor,slope; internal int pixels,rocks; }

        // Look straight down at one spot beside the hull and compare every pixel
        // with the solid ground on the same ray.
        static IEnumerator Compare(SeenGround eye,Vector3 local,Action<GroundGap> done)
        {
            var (east,north)=Under(local);
            if(!OceanWorld.TryFloor(east,north,out float floor)) floor=OceanWorld.Height(east,north);
            var camera=local+Plumb*(floor+12-HeightOf(local));
            game.eyes.transform.SetPositionAndRotation(camera,Quaternion.LookRotation(-Plumb,Vector3.ProjectOnPlane(Vector3.forward,Plumb)));
            game.eyes.fieldOfView=60;
            yield return Frames(2);
            Physics.SyncTransforms();
            var result=new GroundGap { floor=Mathf.Abs(Step(local)) };
            List<float> bed=new(),rock=new();
            foreach(var pixel in eye.Read())
            {
                result.pixels++;
                // Nothing solid on the ray counts as a fall of a hundred metres.
                if(!Felt(camera,(pixel-camera).normalized,100,out var hit)) { bed.Add(100); continue; }
                // Square to the surface, so half a pixel on a cliff stays small.
                (hit.collider.name=="Ocean island"?bed:rock).Add(Mathf.Abs(Vector3.Dot(hit.point-pixel,hit.normal)));
                result.slope=Mathf.Max(result.slope,Vector3.Angle(hit.normal,Plumb));
            }
            // An outline covers part of a pixel. A tile that is wrong is wrong all over.
            float Most(List<float> gaps)
            {
                gaps.Sort();
                return gaps.Count>0 ? gaps[(int)(.9f*(gaps.Count-1))] : 0;
            }
            result.seen=Most(bed);
            result.rock=Most(rock);
            result.rocks=rock.Count;
            done(result);
        }

        static void Glide(double east,double north,float height,Vector3 velocity,int frames)
        {
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,velocity);
            for(int i=0;i<frames;i++) game.weather.Simulate(game,1f/30);
        }

        static IEnumerator GroundSurvey()
        {
            const int Places=110, Legs=14;
            var random=new System.Random(20261227);
            double Unit() => random.NextDouble();
            var flora=game.weather.GetComponent<FloraField>();
            using var eye=new SeenGround();
            game.enabled=false;
            flora.enabled=false;
            Set("InOrbit",false);
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                OceanWorld.World=world;
                string name=OceanWorld.Name(world);
                // The finer sand near the eye may stand 15 cm off the solid mesh, and grit lies on it,
                // while the desert's rocks are solid only in outline.
                float limit=world==1 ? .20f : .03f, stone=world==1 ? 1.5f : .05f;
                int bad=0,steep=0,flat=0,strays=0;
                float worst=0,rock=0,least=2,most=0;
                (string text,GroundGap r) first=default;
                void Judge(string how,GroundGap r)
                {
                    worst=Mathf.Max(worst,Mathf.Max(r.seen,r.floor));
                    rock=Mathf.Max(rock,r.rocks>60?r.rock:0);
                    if(r.slope>25) steep++; else if(r.slope<8) flat++;
                    if(r.pixels>500 && r.seen<=limit && r.floor<=.03f && (r.rocks<=60 || r.rock<=stone)) return;
                    if(bad++==0) first=(how,r);
                }
                (double east,double north) Land(float lowest)
                {
                    while(true)
                    {
                        double latitude=Math.Asin(2*Unit()-1), longitude=(2*Unit()-1)*Math.PI;
                        if(Math.Abs(latitude)>1.5) continue;
                        double east=latitude*OceanWorld.Radius,north=longitude*OceanWorld.Radius;
                        if(OceanWorld.Height(east,north)>lowest) return (east,north);
                    }
                }
                Vector3 Beside()
                {
                    double bearing=2*Math.PI*Unit();
                    return Quaternion.Inverse(game.Rotation)*new Vector3(28*(float)Math.Cos(bearing),0,28*(float)Math.Sin(bearing));
                }
                IEnumerator Hover(double east,double north,string how)
                {
                    // One tile a call, so this fills the whole ring.
                    Glide(east,north,OceanWorld.Height(east,north)+4,Vector3.zero,52);
                    yield return Compare(eye,Beside(),r=>Judge(FormattableString.Invariant($"{how} at {east:F0} {north:F0}"),r));
                    // The camera sees one spot. The whole ring has to hold what it draws.
                    foreach(var solid in UnityEngine.Object.FindObjectsByType<MeshCollider>())
                        if(solid.name is "Ocean island" or "Fractured basalt" && solid.GetComponent<MeshFilter>().sharedMesh!=solid.sharedMesh) strays++;
                }
                for(int i=0;i<Places;i++)
                {
                    var (east,north)=Land(4);
                    least=Mathf.Min(least,(float)Math.Abs(east/OceanWorld.Radius));
                    most=Mathf.Max(most,(float)Math.Abs(east/OceanWorld.Radius));
                    game.StopTurn(Quaternion.Euler((float)(12*Unit()-6),(float)(360*Unit()),(float)(12*Unit()-6)));
                    // The approach drifts, so hidden tiles are filled for other
                    // ground first. A pilot does this on every way down.
                    int turns=1+random.Next(3);
                    for(int k=0;k<turns;k++)
                        Glide(east+4000*(Unit()-.5),north+4000*(Unit()-.5),2400-500*k,new Vector3(0,-80,0),14);
                    Glide(east,north,760,new Vector3(0,-60,0),10);
                    yield return Hover(east,north,$"after {turns} hidden turns");
                }
                // Low and fast for a long way, then a look round, again and again.
                var (x,z)=Land(20);
                double heading=2*Math.PI*Unit();
                for(int leg=0;leg<Legs;leg++)
                {
                    for(int k=0;k<120;k++)
                    {
                        x+=8*Math.Cos(heading); z+=8*Math.Sin(heading);
                        Glide(x,z,Mathf.Max(3,OceanWorld.Height(x,z))+(leg%4==3 && k<60 ? 900 : 140),new Vector3(240,leg%4==3 && k<60?-60:0,0),1);
                    }
                    heading+=Unit()-.5;
                    if(OceanWorld.Height(x,z)>4) yield return Hover(x,z,$"leg {leg} of a long flight");
                }
                Debug.Log(FormattableString.Invariant($"LOOK ground {name}: {Places} arrivals from {least*Mathf.Rad2Deg:F0} to {most*Mathf.Rad2Deg:F0} degrees and {Legs} legs, {flat} flat and {steep} steep, ground {worst:F3} m and rocks {rock:F3} m off at worst, {bad} wrong, {strays} strays"));
                Expect(bad==0,FormattableString.Invariant($"{name} feels as it looks: {bad} places are wrong, first {first.text}, seen {first.r.seen:F2} m off, {first.r.rocks} pixels of rock {first.r.rock:F2} m off, floor {first.r.floor:F2} m off"));
                Expect(strays==0,$"{name} has {strays} tiles or rocks that are solid as another mesh than they draw");
                Expect(flat>=6 && steep>=6,$"{name} has too few flat or steep places to judge, {flat} and {steep}");
            }
            flora.enabled=true;
            game.enabled=true;
        }

        // Vesper to Rime by warp, and down from orbit with C held all the way.
        static IEnumerator Descend(double latitude,double longitude,bool warp)
        {
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return Frames(100);
            if(warp)
            {
                var lane=new Transfer();
                lane.Select(3);
                int i=0;
                for(;i<48;i++)
                {
                    lane.Observe(new Orbit(i*Math.PI/24),Vector2.zero);
                    if(lane.Clear && !lane.WaitRequired) break;
                }
                Fly(new Orbit(i*Math.PI/24));
                game.Map.SetCourse(game,3);
                yield return Frames(3);
                game.StopTurn(Quaternion.LookRotation(game.Route.Target));
                yield return Frames(3);
                yield return Tap(Key.J);
                Expect(game.Route.Active,"ground warp to Rime");
                while(game.Route.Active) yield return Frames(1);
                yield return Frames(20);
            }
            Expect(OceanWorld.World==3,"ground arrival at Rime");
            Fly(new Orbit(longitude,latitude,3));
            yield return Frames(5);
            // The light of the owner's pictures.
            BinarySystem.Reset(419);
            game.StopTurn(Quaternion.Euler(0,347.7f,0));
            if(!warp) { Set("InOrbit",false); game.Local.ManualEntry(latitude,longitude,900,new Vector3(0,-40,0)); }
            Press(Key.C);
            bool placed=!warp;
            int still=0;
            for(int i=0;i<14000 && still<60;i++)
            {
                yield return Frames(1);
                // Coasting round the planet moves the long fall. Come back over the spot.
                if(!placed && !game.InOrbit && game.Altitude<900) { placed=true; game.Local.ManualEntry(latitude,longitude,900,game.Local.Velocity); }
                if(!game.InOrbit && game.Altitude<200 && !game.GearDown && i%10==0) { Press(Key.C,Key.L); yield return Frames(1); Press(Key.C); }
                still=!game.InOrbit && game.Altitude<200 && game.FreightLanded ? still+1 : 0;
            }
            Press();
            yield return Frames(60);
        }

        static IEnumerator Stand(SeenGround eye,string place)
        {
            float gap=0;
            foreach(var foot in LandingGear.Feet) gap=Mathf.Max(gap,Felt(foot+Plumb*3,-Plumb,9,out var hit) ? Mathf.Abs(hit.distance-3) : 9);
            Debug.Log(FormattableString.Invariant($"LOOK ground {place}: landed {game.FreightLanded}, deck {game.Local.Position.y:F2} m, gear {game.GearDown}, feet {gap:F3} m off the solid ground"));
            // The struts take up what the slope leaves.
            Expect(game.FreightLanded && game.GearDown && gap<.2f,$"{place} landing stands on its feet, {gap:F2} m off");
            var flora=game.weather.GetComponent<FloraField>();
            game.enabled=flora.enabled=false;
            float seen=0,floor=0;
            foreach(var spot in new[]{new Vector3(0,0,-28),new Vector3(0,0,29),new Vector3(-24,0,0),new Vector3(24,0,0)})
                yield return Compare(eye,spot,r=>{ seen=Mathf.Max(seen,Mathf.Max(r.seen,r.rocks>60?r.rock:0)); floor=Mathf.Max(floor,r.floor); });
            flora.enabled=game.enabled=true;
            Debug.Log(FormattableString.Invariant($"LOOK ground {place}: seen ground {seen:F3} m and floor {floor:F3} m off the solid ground round the ship"));
            Expect(seen<=.03f && floor<=.03f,FormattableString.Invariant($"{place} ground feels as it looks, {seen:F2} m and {floor:F2} m off"));
        }

        static IEnumerator GroundLanding()
        {
            deadline+=2400;
            using var eye=new SeenGround();
            var kind=game.Model.Type==ShipType.Sounder?"sounder":"kestrel";
            yield return Descend(0.6045972325336366,1.5646359624007833,true);
            yield return Stand(eye,"first spot on Rime");
            yield return Photograph($"ground-{kind}-first",new Vector3(-9.28f,-.41f,30.55f),new Vector3(0,.4f,0),52);
            if(game.CargoRamp!=null) yield return RampAndTrike("first",10);
            yield return Stroll("first",game.CargoRamp!=null?320:160,30);
            yield return Descend(0.6045032241774249,1.5648179903911388,false);
            yield return Stand(eye,"second spot on Rime");
            yield return Photograph($"ground-{kind}-second",new Vector3(-12,1,-28),new Vector3(0,-1,-18),52);
            // A boulder lies two metres behind the ramp here.
            if(game.CargoRamp!=null) yield return RampAndTrike("second",0);
            yield return Stroll("second",game.CargoRamp!=null?140:160,8);
        }

        static IEnumerator RampAndTrike(string place,float distance)
        {
            var ramp=game.CargoRamp;
            Expect(game.ToggleCargoRamp(),place+" ramp lowers");
            for(int i=0;i<300 && !ramp.Open;i++) yield return Frames(1);
            yield return Frames(20);
            float toe=Felt(ramp.Tip+Plumb*5,-Plumb,20,out var bed) ? 5-bed.distance : float.PositiveInfinity;
            Debug.Log(FormattableString.Invariant($"LOOK ground {place} ramp slope {ramp.SlopeDegrees:F1}, toe {-toe:F3} m above the solid ground"));
            Expect(ramp.Open && toe is >-.2f and <.02f,FormattableString.Invariant($"{place} ramp meets the ground, slope {ramp.SlopeDegrees:F1}, toe {-toe:F2} m above it"));
            yield return Photograph("ground-ramp-"+place,new Vector3(-9,-.6f,-24),new Vector3(0,-1.2f,-21),52);

            var trike=game.Trike;
            var root=trike.Root;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Walking});
            yield return Frames(5);
            void Mount()
            {
                game.GetComponent<CharacterController>().enabled=false;
                game.transform.position=root.position-root.right*1.2f;
                game.eyes.transform.SetPositionAndRotation(game.transform.position+root.up*1.6f,Quaternion.LookRotation(root.position+root.up*.6f-game.transform.position-root.up*1.6f));
                Physics.SyncTransforms();
                if(trike.Servicing) trike.ToggleService();
                game.Mount(trike);
                if(!trike.Riding) throw new InvalidOperationException("Could not mount");
            }
            Mount();
            yield return Frames(10);
            Call(trike,"TogglePower");
            // Root sits between the wheels, level with the tyres' feet.
            float sunk=0,lifted=0;
            void Wheels()
            {
                if(!Felt(root.position+Plumb*2,-Plumb,20,out var hit)) { sunk=20; return; }
                float above=2-hit.distance;
                sunk=Mathf.Max(sunk,above);
                if(root.position.z<ramp.Tip.z-.95f) lifted=Mathf.Max(lifted,-above);
            }
            IEnumerator Drive(int frames,Func<bool> there,params Key[] keys)
            {
                Press(keys);
                for(int i=0;i<frames && !there();i++) { yield return Frames(1); Wheels(); }
                Press(Key.Space);
                yield return Frames(20);
            }
            float parked=root.position.z;
            yield return Drive(260,()=>root.position.z<ramp.Tip.z+1.5f,Key.W);
            Save("ground-trike-toe-"+place);
            yield return Drive(500,()=>root.position.z<ramp.Tip.z-distance,Key.W);
            Save("ground-trike-off-"+place);
            Wheels();
            float away=ramp.Tip.z-root.position.z;
            Debug.Log(FormattableString.Invariant($"LOOK ground {place} trike {away:F1} m off the ramp, {sunk:F3} m under and {lifted:F3} m over the ground at most"));
            Expect(away>=distance && sunk<.12f && lifted<.12f,FormattableString.Invariant($"{place} trike rides {away:F1} m off the ramp onto the ground, {sunk:F2} m under it and {lifted:F2} m over it"));
            yield return Drive(900,()=>root.position.z>parked-.4f,Key.S);
            Expect(trike.Inside && sunk<.12f,FormattableString.Invariant($"{place} trike backs up into the hold, stands at {root.position:F2}, {sunk:F2} m under the ground at most"));
            // Over the side of the ramp. It has to stop there or stand on the ground, and let the rider off.
            yield return Drive(200,()=>root.position.z<-20,Key.W);
            yield return Drive(120,()=>false,Key.W,Key.D);
            Debug.Log(FormattableString.Invariant($"LOOK ground {place} trike at the edge {root.position:F2}, upright {Vector3.Dot(root.up,Plumb):F2}, {sunk:F3} m under the ground at most"));
            Expect(sunk<.12f && Vector3.Dot(root.up,Plumb)>.66f,FormattableString.Invariant($"{place} trike keeps its wheels over the edge, {sunk:F2} m under the ground"));
            yield return Tap(Key.F);
            yield return Frames(30);
            Expect(!trike.Riding && game.Seat==Expedition.Station.Walking,$"rider steps off beside the ramp, message {game.Message}");
            Mount();
            yield return Frames(10);
            if(!trike.Powered) Call(trike,"TogglePower");
            yield return Drive(400,()=>root.position.z>-20,Key.S,Key.D);
            yield return Drive(400,()=>root.position.z>parked-.4f,Key.S);
            yield return Tap(Key.F);
            yield return Frames(20);
            if(trike.Riding) Call(trike,"ReleaseRider");
            if(!trike.Inside) trike.RestorePark(new Vector3(-.85f,.02f,-13.45f),Quaternion.Euler(0,180,0));
            yield return Shut(place);
        }

        // Out on foot. Boots, their prints and a load set down agree with the ground.
        static IEnumerator Stroll(string place,int frames,int least)
        {
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Walking});
            yield return Frames(5);
            bool stern=game.CargoRamp!=null;
            if(stern)
            {
                game.ToggleCargoRamp();
                for(int i=0;i<300 && !game.CargoRamp.Open;i++) yield return Frames(1);
            }
            if(stern) Board(new Vector3(.9f,.05f,-15.6f),180,10);
            else Place(new Vector3(9,0,-4),90);
            yield return Frames(20);
            if(stern && game.Cells.Ledger.At(CellPlace.Dock,game.FreightPeer,1) is FuelCell spare) game.Cells.Ledger.Take(spare.Id,spare.Revision,game.FreightPeer);
            float under=0,over=0;
            int outside=0;
            Press(Key.W);
            for(int i=0;i<frames;i++)
            {
                yield return Frames(1);
                var feet=game.transform.position;
                if(!Felt(feet+Plumb*1.5f,-Plumb,12,out var hit)) { under=12; continue; }
                float above=hit.distance-1.5f;
                under=Mathf.Max(under,-above);
                if(stern && feet.z>game.CargoRamp.Tip.z-.6f) continue;
                outside++;
                // Stepping down from a stone is a short fall.
                if(game.Feet.Grounded) over=Mathf.Max(over,above);
            }
            Press();
            yield return Frames(20);
            Save($"ground-walk-{(stern?"sounder":"kestrel")}-{place}");
            Expect(outside>least && game.Feet.Grounded && under<.06f && over<.12f,
                FormattableString.Invariant($"{place} walker stands on the ground for {outside} steps at {game.transform.position:F2}, {under:F2} m under and {over:F2} m over it"));
            float print=0;
            int prints=0;
            foreach(var mark in (Array)Get(game.GetComponent<Footprints>(),"trail"))
            {
                float Of(string field) => Convert.ToSingle(mark.GetType().GetField(field,Instance).GetValue(mark));
                if(Of("life")<=0) continue;
                double At(string field) => (double)mark.GetType().GetField(field,Instance).GetValue(mark);
                prints++;
                print=Mathf.Max(print,OceanWorld.TryFloor(At("east"),At("north"),out float floor)?Mathf.Abs(floor-Of("level")):9);
            }
            Expect(prints>least/4 && print<.05f,FormattableString.Invariant($"{place} {prints} footprints lie on the seen ground, {print:F3} m off"));
            Debug.Log(FormattableString.Invariant($"LOOK ground {place} walk {outside} steps outside, {under:F3} m under and {over:F3} m over, {prints} prints {print:F3} m off"));
            if(game.Cells.Held is FuelCell held)
            {
                Look(game.eyes.transform.position-Plumb*1.6f+Vector3.ProjectOnPlane(game.transform.forward,Plumb)*.9f);
                yield return Frames(10);
                yield return Tap(Key.E);
                yield return Frames(40);
                var set=game.Cells.Ledger.Find(held.Id);
                float load=set.Place==CellPlace.Ground && OceanWorld.TryFloor(set.East,set.North,out float below) ? Mathf.Abs(set.Position.y-.0762f-below) : 9;
                Debug.Log(FormattableString.Invariant($"LOOK ground load set down on {set.Place}, {load:F3} m off, prompt {game.Prompt}"));
                Expect(load<.04f,FormattableString.Invariant($"a fuel cell stands on the ground, {load:F2} m off"));
            }
            if(stern) yield return Shut(place);
        }

        static IEnumerator Shut(string place)
        {
            var ramp=game.CargoRamp;
            Board(new Vector3(0,.05f,-6),0,0);
            game.ToggleCargoRamp();
            for(int i=0;i<300 && !ramp.Safe;i++) yield return Frames(1);
            Expect(game.Trike.Inside && ramp.Safe,place+" trike is stowed and the ramp shuts");
        }

        static IEnumerator GroundChecks()
        {
            deadline+=1500;
            if(Only is "ground" or "ground-land") yield return GroundLanding();
            if(Only is "ground" or "ground-survey") yield return GroundSurvey();
        }
    }
}
