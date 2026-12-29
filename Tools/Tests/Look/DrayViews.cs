using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The hauler from outside, through its rooms, at work and in the air.
        // Views are named dray-*, and "dray" alone takes them all.
        static IEnumerator Hauler()
        {
            bool all=Only=="dray";
            bool Asked(string label) => all || Wanted(label);
            IEnumerator Look(string label,Vector3 eye,Vector3 target,float fov) => Asked(label) ? Photograph(label,eye,target,fov,true) : null;
            Place(new Vector3(-10.5f,0,3),200);
            yield return Frames(90);
            float ground=-1.25f;
            yield return Look("dray-quarter",new(-17,ground+3.2f,25),new(-.5f,1.9f,1.5f),44);
            yield return Look("dray-beam",new(-27,ground+2.4f,2),new(0,2.1f,0),52);
            yield return Look("dray-stern",new(13,ground+3.4f,-26),new(0,2.2f,-4),46);
            yield return Look("dray-leg",new(-9.4f,ground+1.5f,11.6f),new(-4.6f,.4f,8.2f),46);
            yield return Look("dray-stair",new(-7.4f,ground+1.75f,4.1f),new(-2.6f,.65f,6.8f),58);
            if(Asked("dray-door") || Asked("dray-lock") || Asked("dray-lock-out"))
            {
                void ToggleHatch() => typeof(Expedition).GetMethod("ToggleHatch",Instance).Invoke(game,new object[]{false});
                ToggleHatch();
                yield return Frames(75);
                yield return Look("dray-door",new(-6.4f,ground+1.75f,6.9f),new(-2.4f,.95f,6.5f),62);
                yield return Look("dray-lock-out",new(1.3f,1.62f,6.6f),new(-3,.95f,6.5f),70);
                ToggleHatch();
                yield return Frames(75);
            }
            yield return Look("dray-lock",new(1.45f,1.62f,5.0f),new(-1.2f,1.1f,7.6f),76);
            if(Asked("dray-steps"))
            {
                Bay("Door");
                yield return Frames(40);
                yield return Look("dray-steps",new(.1f,1.62f,5.6f),new(.06f,1.75f,9.6f),66);
                Bay("Door");
            }
            yield return Look("dray-cell",new(.1f,3.02f,9.95f),new(.05f,2.5f,14),76);
            yield return Look("dray-cab",new(.0f,3.0f,13.0f),new(0,2.35f,16),78);
            yield return Look("dray-seat",new(0,2.64f,14.22f),new(0,2.20f,16),84);
            yield return Look("dray-hold",new(-.9f,1.62f,4.1f),new(.2f,.95f,-6),74);
            yield return Look("dray-steps-back",new(.1f,3.0f,11.6f),new(.1f,1.9f,7),74);
            yield return Look("dray-lock-aft",new(.2f,1.62f,7.2f),new(0,1.2f,4),78);
            // The corners that the views above do not reach.
            yield return Look("dray-bench",new(-.5f,1.62f,5.2f),new(2.2f,1.0f,6.6f),74);
            yield return Look("dray-lock-port",new(1.2f,1.62f,7.0f),new(-2.2f,1.1f,4.9f),70);
            yield return Look("dray-helm",new(0,2.62f,13.9f),new(0,1.75f,14.6f),88);
            yield return Look("dray-overhead",new(0,2.64f,14.0f),new(0,3.4f,14.9f),84);
            yield return Look("dray-cab-aft",new(0,3.0f,14.5f),new(0,2.3f,11.5f),84);
            yield return Look("dray-galley",new(.35f,3.02f,11.2f),new(-1.2f,2.3f,12.2f),74);
            yield return Look("dray-table",new(-.1f,3.02f,11.3f),new(.95f,2.2f,9.9f),74);
            yield return Look("dray-store",new(-.70f,3.0f,10.75f),new(-1.05f,2.2f,9.9f),84);
            yield return Look("dray-hold-fore",new(-.6f,1.62f,-2.5f),new(.2f,1.3f,4.4f),70);
            yield return Look("dray-hold-port",new(1.2f,1.62f,1.5f),new(-2.2f,1.5f,3.2f),70);
            yield return Look("dray-hold-floor",new(-.4f,2.3f,4.0f),new(.3f,0,-1.5f),74);
            yield return Look("dray-flank",new(-15,ground+1.9f,-3),new(0,1.6f,0),62);
            yield return Look("dray-flank-starboard",new(15,ground+1.9f,-1),new(0,1.6f,1),62);
            yield return Look("dray-nose",new(11.5f,ground+1.6f,21),new(0,2.4f,9),62);
            yield return Look("dray-nose-port",new(-10.5f,ground+1.6f,17),new(0,1.6f,10),62);
            // Where the owner stood for his shots of seams, and her underside from close by.
            yield return Look("dray-shot88",new(0.027f,3.032f,12.452f),new(-1.081f,4.302f,13.528f),64);
            yield return Look("dray-shot90",new(3.728f,0.354f,13.148f),new(2.017f,0.619f,12.145f),64);
            yield return Look("dray-shot91",new(1.932f,0.354f,14.899f),new(0.352f,1.528f,15.249f),64);
            yield return Look("dray-shot92",new(1.868f,0.354f,10.498f),new(0.865f,1.004f,8.895f),64);
            yield return Look("dray-shot96",new(.004f,1.272f,7.817f),new(.059f,.825f,9.766f),64);
            yield return Look("dray-shot97",new(-.367f,3.032f,11.869f),new(.467f,2.967f,13.686f),64);
            // The same with ice on the hull, which has to stop at the inside.
            if(Asked("dray-shot97-ice") || Asked("dray-cab-ice") || Asked("dray-ice-out"))
            {
                var ice=game.damage.GetType().GetField("Ice",Instance);
                object Load(ushort packed) => Activator.CreateInstance(ice.FieldType,Instance,null,new object[]{packed},null);
                ice.SetValue(game.damage,Load(ushort.MaxValue));
                yield return Look("dray-shot97-ice",new(-.367f,3.032f,11.869f),new(.467f,2.967f,13.686f),64);
                ice.SetValue(game.damage,Load(ushort.MaxValue));
                yield return Look("dray-cab-ice",new(-.774f,3.032f,12.985f),new(-2.466f,2.152f,12.381f),64);
                ice.SetValue(game.damage,Load(ushort.MaxValue));
                yield return Look("dray-ice-out",new(3.7f,.35f,16.5f),new(.6f,1.8f,13),64);
                ice.SetValue(game.damage,Load(0));
            }
            yield return Look("dray-steps-low",new(.05f,.85f,6.9f),new(.05f,1.2f,9.5f),60);
            yield return Look("dray-pane",new(.3f,3.0f,11.9f),new(1.4f,2.7f,11.8f),70);
            yield return Look("dray-belly-fore",new(1.900f,0.350f,13.400f),new(-0.300f,1.000f,13.900f),64);
            yield return Look("dray-belly-cell",new(1.900f,0.350f,12.000f),new(-0.300f,1.100f,11.300f),64);
            yield return Look("dray-keel",new(2.000f,0.350f,10.200f),new(0.400f,0.700f,9.000f),64);
            yield return Look("dray-joint",new(3.000f,0.350f,9.600f),new(1.200f,1.600f,8.000f),64);
            yield return Look("dray-spring",new(2.200f,0.350f,11.600f),new(1.050f,0.600f,10.600f),64);
            yield return Look("dray-chin",new(1.400f,0.350f,17.600f),new(0.100f,1.500f,15.200f),64);
            yield return Look("dray-under-stern",new(3.400f,0.350f,-10.600f),new(1.600f,1.200f,-8.200f),64);
            yield return Look("dray-eave",new(4.600f,1.400f,2.000f),new(2.500f,2.900f,1.000f),64);
            if(Asked("dray-panel")) yield return Panels();
            // Where one level of detail hands over to the next.
            yield return Look("dray-far-31",new(-37.5f,ground+4,14),new(0,2,0),48);
            yield return Look("dray-far-112",new(-118.5f,ground+4,14),new(0,2,0),18);
            // Look over the trees from 410 m off the hull (328 m out, 246 m up).
            yield return Look("dray-far-410",new(-334.5f,252.25f,14),new(0,2,0),7);
            if(Asked("dray-ramp") || Asked("dray-ramp-in") || Asked("dray-ramp-half"))
            {
                game.ToggleCargoRamp();
                yield return Frames(105);
                yield return Look("dray-ramp-half",new(-7.5f,ground+2.0f,-15.5f),new(0,.9f,-9.5f),60);
                yield return Frames(130);
                yield return Look("dray-ramp",new(6.6f,ground+2.1f,-18.2f),new(0,.5f,-10),62);
                yield return Look("dray-ramp-in",new(.4f,1.62f,-3.5f),new(0,.2f,-12),72);
                game.ToggleCargoRamp();
                yield return Frames(240);
            }
            if(Asked("dray-dent"))
            {
                var hull=game.damage;
                // Hold side, nacelle and a wreck of a blow on the cab's shoulder.
                hull.Contact(new Vector3(-2.6f,1.7f,1.5f),Vector3.right,9,0);
                hull.Contact(new Vector3(-6.3f,3.6f,-8),Vector3.right,17,0);
                hull.Contact(new Vector3(-2.6f,1.4f,-3.5f),Vector3.right,30,0);
                yield return Frames(60);
                yield return Look("dray-dent",new(-9.6f,ground+2.0f,-1.5f),new(-2.6f,1.7f,-1.6f),62);
                hull.Service();
                yield return Frames(30);
            }
            if(Asked("dray-night"))
            {
                double noon=BinarySystem.Time;
                BinarySystem.Reset(noon+SolarSystem.Period*.5);
                yield return Frames(90);
                game.ToggleCargoRamp();
                yield return Frames(260);
                yield return Photograph("dray-night-bow",new(-13,ground+2.6f,27),new(0,1.9f,4),56,true);
                // The floods nearest to the pilot burn, so he has to stand there.
                Place(new Vector3(6,0,-17),320);
                yield return Frames(30);
                yield return Photograph("dray-night-stern",new(9,ground+2.2f,-21),new(0,1.2f,-8),60,true);
                yield return Photograph("dray-night-seat",new(0,2.64f,14.22f),new(0,2.35f,16),84,true);
                yield return Photograph("dray-night-hold",new(.3f,1.62f,3.6f),new(0,.8f,-9),74,true);
                game.systems.Toggle("Cabin");
                game.systems.Toggle("Hold");
                yield return Frames(60);
                yield return Photograph("dray-night-cell-dark",new(.1f,3.02f,9.95f),new(.05f,2.4f,14),76,true);
                yield return Photograph("dray-night-hold-dark",new(.3f,1.62f,3.6f),new(0,.8f,-9),74,true);
                game.systems.Toggle("Cabin");
                game.systems.Toggle("Hold");
                game.ToggleCargoRamp();
                BinarySystem.Reset(noon);
                yield return Frames(260);
            }
            if(Wanted("dray-wood")) yield return Wood();
            if(Asked("dray-lash")) yield return Straps();
            if(Asked("dray-aloft") || Asked("dray-aloft-below") || Asked("dray-shot94"))
            {
                Seat();
                yield return Frames(20);
                yield return Tap(Key.I);
                yield return Frames(260);
                yield return Hands(5,Key.Space);
                yield return Tap(Key.L);
                yield return Hands(3,Key.Space);
                yield return Hands(2.2f,Key.W);
                yield return Moving("dray-aloft",new(-21,4,27),new(0,1.8f,0),50);
                yield return Moving("dray-shot94",new(-0.774f,3.032f,12.985f),new(-2.465f,2.153f,12.380f),64);
                yield return Moving("dray-aloft-below",new(16,-5,-24),new(0,2,-2),52);
            }
        }

        // Cases under straps: square, turned both ways, on another case, at the wall, with one in the way,
        // and beside the parked Drover, which stands between the case and the wall.
        static IEnumerator Straps()
        {
            Shipment Case(int slot,float x,float y,float z,float turn,bool lashed)
            {
                var job=CourierManifest.CargoFixture.Sample(0,1+slot%2,FreightKind.Dispatch);
                (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Lashed)=((slot+1).ToString("x32"),slot,FreightStage.Secured,true,lashed);
                (job.Rest,job.Turn)=(new Vector3(x,y,z),Quaternion.Euler(0,turn,0));
                return job;
            }
            IEnumerator Look(string label,Vector3 eye,Vector3 target,float fov) => Still(label,eye,target,Vector3.up,fov);
            if(!game.Manifest.Restore(new[]
            {
                Case(0,.18f,.183f,-2,0,true),Case(1,.18f,.183f,-3,90,true),Case(2,1.4f,.183f,-1.6f,30,true),
                Case(3,1.35f,.183f,-3.5f,80,false),Case(4,1.35f,.543f,-3.5f,60,true),Case(5,1.92f,.183f,-2.5f,90,true),
                Case(6,1.2f,.183f,-.5f,0,true),Case(7,1.62f,.183f,-.5f,90,false),
                Case(8,-.3f,.183f,-4.1f,90,true)
            },5000)) throw new InvalidOperationException("Cases refused");
            yield return Frames(30);
            yield return Look("dray-lash",new(.45f,1.62f,-5.2f),new(.85f,.2f,-2.3f),64);
            yield return Look("dray-lash-near",new(-.15f,.75f,-2.75f),new(-.05f,.2f,-2),50);
            yield return Look("dray-lash-hook",new(-.05f,.36f,-2.3f),new(-.28f,.06f,-2),44);
            yield return Look("dray-lash-turned",new(.75f,.85f,-3.75f),new(.2f,.2f,-3),50);
            yield return Look("dray-lash-stack",new(.75f,1.15f,-4.4f),new(1.38f,.38f,-3.5f),56);
            yield return Look("dray-lash-slant",new(.9f,.95f,-2.4f),new(1.4f,.2f,-1.6f),56);
            yield return Look("dray-lash-wall",new(1.1f,1.0f,-3.0f),new(2.0f,.2f,-2.5f),56);
            yield return Look("dray-lash-beside",new(1.3f,.95f,-1.45f),new(1.42f,.2f,-.5f),60);
            yield return Look("dray-lash-drover",new(.75f,1.35f,-5.3f),new(-.5f,.25f,-4.0f),62);
        }

        // Every solid trunk that goes through her sections or her legs, as she lies now.
        static string Skewered(out int count,out Vector3 worst)
        {
            count=0;
            worst=default;
            float most=0;
            var said=new System.Text.StringBuilder();
            var probe=new GameObject("Wood probe").AddComponent<BoxCollider>();
            probe.enabled=false;
            Physics.SyncTransforms();
            var parts=new System.Collections.Generic.List<(string name,Bounds box)>();
            foreach(var box in HullSweep.Hull) parts.Add(("hull",box));
            foreach(var box in HullSweep.Fairings) parts.Add(("fairing",box));
            var legs=game.damage.skin.GetComponent<LandingGear>();
            for(int i=0;i<4;i++) foreach(var part in legs.Parts(i)) parts.Add((part.name,part.GetComponent<Renderer>().bounds));
            foreach(var trunk in UnityEngine.Object.FindObjectsByType<FloraTrunk>())
            {
                if(!trunk.isActiveAndEnabled) continue;
                bool any=false;
                foreach(var (name,box) in parts)
                {
                    probe.size=box.size;
                    if(!HullSweep.Inside(probe,box.center,Quaternion.identity,trunk.shape,out _,out float depth) || depth<.03f) continue;
                    any=true;
                    if(depth>most) (most,worst)=(depth,trunk.transform.position);
                    said.Append(FormattableString.Invariant($" [{trunk.x},{trunk.z} at {trunk.transform.position:F1} up {trunk.transform.up.y:F2} solid {trunk.shape.enabled} size {trunk.transform.localScale.y:F2}: {name} y {box.min.y:F1} to {box.max.y:F1} z {box.min.z:F1}, {depth:F2}]"));
                }
                if(any) count++;
            }
            UnityEngine.Object.Destroy(probe.gameObject);
            return said.ToString();
        }

        // Down among the trees with C held, as a pilot does it, at one wood after another.
        // One of them twice, first without her look for trunks, and then loaded from the saves
        // of both landings.
        static IEnumerator Wood()
        {
            deadline+=3000;
            Seat();
            yield return Tap(Key.I);
            yield return Frames(100);
            var plants=game.weather.GetComponent<FloraField>();
            var timber=((HullSweep)typeof(ProximityFlight).GetField("hull",Instance).GetValue(game.Local)).Timber;
            var delay=typeof(HullTimber).GetField("delay",Instance);
            void Look(bool on) => delay.SetValue(timber,on ? 0 : float.PositiveInfinity);
            var home=LandingSite.Current;
            bool Grows(double e,double n)
            {
                float y=OceanWorld.Height(e,n);
                var up=new Vector3(OceanWorld.Height(e-1,n)-OceanWorld.Height(e+1,n),2,OceanWorld.Height(e,n-1)-OceanWorld.Height(e,n+1)).normalized;
                return y>3 && up.y>.985f && Habitat.Sample(e,n,y,up).Suitable(0);
            }
            var woods=new System.Collections.Generic.List<(double e,double n,int turn)>();
            for(int ring=2;ring<60 && woods.Count<11;ring++)
            for(int k=0;k<12 && woods.Count<11;k++)
            {
                double e=home.East+ring*70*Math.Cos(k*Math.PI/6),n=home.North+ring*70*Math.Sin(k*Math.PI/6);
                int grown=0;
                for(int i=0;i<8;i++) if(Grows(e+13*Math.Cos(i*Math.PI/4),n+13*Math.Sin(i*Math.PI/4))) grown++;
                if(grown>=7 && Grows(e,n)) woods.Add((e,n,30*k));
            }
            var total=new int[2];
            string name=game.Hull.Name.ToLowerInvariant();
            int wood=0;
            foreach(var (e,n,turn) in woods)
            {
                wood++;
                var eye=Vector3.zero;
                JourneyRecord spoiled=null;
                bool twice=wood==5;
                for(int on=0;on<2;on++)
                {
                    plants.RestoreDamage(null);
                    float deck=OceanWorld.Height(e,n);
                    game.damage.Service();
                    if(!game.EngineOn) game.HelmAction("Engine");
                    if(!game.GearDown) game.HelmAction("Gear");
                    Press();
                    Look(false);
                    for(int i=0;i<60;i++)
                    {
                        game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,deck+19,Vector3.zero);
                        game.StopTurn(Quaternion.Euler(0,turn,0));
                        yield return Frames(1);
                    }
                    plants.Refresh(true);
                    var trees=Array.FindAll(UnityEngine.Object.FindObjectsByType<FloraTrunk>(),t=>t.isActiveAndEnabled);
                    int near=Array.FindAll(trees,t=>Mathf.Abs(t.transform.position.x)<9 && Mathf.Abs(t.transform.position.z)<17).Length;
                    if(near<3) break;
                    if(on==0)
                    {
                        // The side with the fewest trees between the camera and her.
                        float best=float.PositiveInfinity;
                        for(int a=0;a<24;a++)
                        {
                            var at=Quaternion.Euler(0,15*a,0)*Vector3.forward*23;
                            float shut=.1f*Mathf.Abs(at.z)/23;
                            foreach(var t in trees)
                            {
                                var p=Vector3.ProjectOnPlane(t.transform.position,Vector3.up);
                                float along=Vector3.Dot(p,at)/at.sqrMagnitude;
                                if(along>.38f && along<1.25f) shut+=Mathf.Max(0,1-(p-at*along).magnitude/7);
                            }
                            if(shut<best) (best,eye)=(shut,at+Vector3.up*1.6f);
                        }
                    }
                    if(on==0 && !twice) continue;
                    int felled=plants.Felled,frames=0;
                    Look(on==1);
                    Press(Key.C);
                    for(;frames<1200 && game.Local.Active;frames++) yield return Frames(1);
                    Press();
                    yield return Frames(170);
                    string said=Skewered(out int count,out _);
                    total[on]+=count;
                    Debug.Log(FormattableString.Invariant($"LOOK wood {name} {wood} {(on==0?"before":"after")} at {e:F0},{n:F0} heading {turn}: {near} trees near, {plants.Felled-felled} felled in {frames} frames, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}, active {game.Local.Active}, in her {count}:{said}"));
                    yield return Still($"{name}-wood-{wood}-{(on==0?"before":"after")}",eye,new(0,1,0),Vector3.up,62);
                    if(!twice) continue;
                    var portrait=Journey.Portrait(game);
                    portrait.Port=new Mooring { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius, North=game.SurfaceAngle*OceanWorld.Radius, Deck=game.Local.Position.y, Pose=game.Rotation };
                    var kept=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(portrait));
                    if(on==0) { spoiled=kept; continue; }
                    foreach(var (what,record) in new[]{("the clean landing",kept),("an old save with trees in her",spoiled)})
                    {
                        bool good=record.Valid();
                        game.RestoreJourney(record,record.Now);
                        yield return Frames(220);
                        said=Skewered(out count,out _);
                        Debug.Log($"LOOK wood {name} after Continue from {what}, valid {good}: {plants.Felled} felled, active {game.Local.Active}, in her {count}:{said}");
                        yield return Still($"{name}-wood-{wood}-continue-{(record==kept?"clean":"old")}",eye,new(0,1,0),Vector3.up,62);
                    }
                }
            }
            Debug.Log($"LOOK wood {name} total {woods.Count} woods, trunks in her {total[0]} before, {total[1]} after");
        }

        // Every control beside a ramp or a door, near and from a few steps away.
        // "panel" takes them on the ship that is loaded.
        static IEnumerator Panels()
        {
            int n=0;
            foreach(var part in UnityEngine.Object.FindObjectsByType<LODGroup>())
            {
                if(part.name!="Touch plate" || !part.transform.IsChildOf(game.weather.transform) && !part.transform.IsChildOf(game.transform.root)) continue;
                var at=part.transform;
                Debug.Log($"PANEL {n} at {at.position} facing {-at.forward}");
                var way=-at.forward;
                var side=Vector3.Cross(Vector3.up,way);
                yield return Photograph($"panel-{n}-near",at.position+way*.62f+side*.16f+Vector3.up*.12f,at.position,46,true);
                yield return Photograph($"panel-{n}-far",at.position+way*(Mathf.Abs(way.z)>.5f ? 2.6f : 1.7f)+side*.9f+Vector3.up*.45f,at.position,62,true);
                // What a hand finds there, from where somebody would stand.
                var feet=at.position+way*.95f;
                if(Physics.Raycast(feet+Vector3.up*.1f,Vector3.down,out var floor,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) feet=floor.point+Vector3.up*.05f;
                var body=game.GetComponent<CharacterController>();
                body.enabled=false;
                game.transform.position=feet;
                body.enabled=true;
                yield return Frames(20);
                var eye=game.eyes.transform;
                eye.rotation=Quaternion.LookRotation(at.position-eye.position);
                typeof(Expedition).GetMethod("Aim",Instance).Invoke(game,null);
                Debug.Log($"PANEL {n} from {game.transform.position} finds '{game.Prompt}'");
                n++;
            }
        }

        static void Bay(string door)
        {
            var bay=typeof(Expedition).GetProperty("Bay").GetValue(game);
            var leaf=bay.GetType().GetProperty(door).GetValue(bay);
            leaf.GetType().GetMethod("Toggle").Invoke(leaf,null);
        }

        static void Seat() => typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{ Expedition.Station.Helm });

        static IEnumerator Hands(float seconds,params Key[] down)
        {
            for(float t=0;t<seconds;t+=Time.captureDeltaTime) { Press(down); yield return Frames(1); }
            Press();
        }

        // The ship keeps flying. Only the camera leaves the seat.
        static IEnumerator Moving(string label,Vector3 eye,Vector3 target,float fov)
        {
            if(Only!="dray" && !Wanted(label)) yield break;
            var home=game.eyes.transform;
            for(int i=0;i<16;i++)
            {
                Press(Key.W);
                yield return null;
                home.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                view.Repaint();
            }
            yield return new WaitForEndOfFrame();
            Save(label);
            Debug.Log("LOOK "+label);
        }
    }
}
