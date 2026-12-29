#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Kind=Heliopause.GroundBed.Kind;

namespace Heliopause
{
    // Awkward landings. HELIOPAUSE_LOOK_VIEWS=dent-trials runs all of them,
    // dent-vehicles, dent-slope, dent-wreck, dent-wet, dent-world, dent-edge, dent-cross and
    // dent-splash one each.
    public static partial class RutChecks
    {
        static bool Trial(string name) => Wanted("dent-trials") || Wanted("dent-"+name);
        static Footprints.Dents Heavy => Land().Heavy;

        // Depth of the lowest drawn vertex of a part under the untouched ground.
        static float Buried(Transform part,Vector3[] points)
        {
            var up=Level*Vector3.up;
            float deepest=-1;
            foreach(var v in points)
            {
                var p=part.TransformPoint(v);
                var flat=Flat(p);
                if(Find(flat.x,flat.y,out var ground)) deepest=Mathf.Max(deepest,Vector3.Dot(ground.point-p,up));
            }
            return deepest;
        }

        // What is drawn may stand in its mark and never below it.
        static void Agree(string name)
        {
            for(int i=0;i<4;i++)
            {
                if(!game.damage.LegIntact(i)) continue;
                float low=Buried(Undercarriage.Parts(i)[0],ShipDetail.PhysicalMesh(Undercarriage.Parts(i)[0].GetComponent<MeshFilter>()).vertices);
                Log($"{name}: shoe {i} sunk {1000*Sunk(i):F1} mm, its lowest edge {1000*low:F1} mm under the old ground");
                // A ship on three legs holds one of its shoes in the air.
                Require(Sunk(i)==0 ? low<.03f : low>.5f*Sunk(i)-.004f && low<Footprints.Bearing.Limit+.02f,$"{name}: shoe {i} neither floats nor drowns");
            }
            for(int i=0;i<4;i++)
            {
                if(Sunk(i)<.01f) continue;
                // The flat of the drawn sole against the outline of its mark.
                var shoe=Undercarriage.Parts(i)[0];
                var points=ShipDetail.PhysicalMesh(shoe.GetComponent<MeshFilter>()).vertices;
                for(int k=0;k<Footprints.Dents.Capacity;k++)
                {
                    if(!Heavy.Holds(Heavy.Newest-k) || Heavy.At(Heavy.Newest-k) is not { lip:false, held:true } d) continue;
                    Vector2 least=Vector2.positiveInfinity,most=Vector2.negativeInfinity;
                    foreach(var v in points)
                    {
                        var p=game.Rotation*shoe.TransformPoint(v);
                        float x=(float)(East+p.x-d.east), z=(float)(North+p.z-d.north);
                        var local=new Vector2(x*Mathf.Cos(d.yaw)-z*Mathf.Sin(d.yaw),x*Mathf.Sin(d.yaw)+z*Mathf.Cos(d.yaw));
                        least=Vector2.Min(least,local);
                        most=Vector2.Max(most,local);
                    }
                    var off=(least+most)*.5f;
                    if(off.sqrMagnitude>1) continue;
                    Require(off.magnitude<.02f,$"{name}: shoe {i} stands {1000*off.magnitude:F0} mm from the middle of its mark, {1000*(most.y-least.y)/2:F0} by {1000*(most.x-least.x)/2:F0} mm on {1000*d.half.y:F0} by {1000*d.half.x:F0}, slid {1000*d.slip.magnitude:F0}");
                    if(!name.StartsWith("slope",StringComparison.Ordinal) && !name.StartsWith("wreck",StringComparison.Ordinal)) Require(d.slip.magnitude<.03f,$"{name}: shoe {i} went straight down");
                }
            }
            if(!game.CargoRamp.Open) return;
            // Sample the lower edge of the hinged toe in its own frame.
            var lip=new Vector3[8];
            for(int i=0;i<8;i++) lip[i]=DrayRamp.Heel+Vector3.right*((i/3.5f-1)*1.9f);
            float toe=Buried(game.Model.Rig.Body("Ramp toe").GetComponentInChildren<MeshRenderer>().transform,lip);
            var up=Level*Vector3.up;
            var across=game.CargoRamp.Tip+Vector3.right*1.7f;
            var other=game.CargoRamp.Tip-Vector3.right*1.7f;
            Log($"{name}: ramp at {game.CargoRamp.SlopeDegrees:F1} degrees, toe sunk {1000*game.CargoRamp.Sunk:F1} mm, its lowest edge {1000*toe:F1} mm under the old ground, ends {1000*Vector3.Dot(across-On(Flat(across)),up):F0} and {1000*Vector3.Dot(other-On(Flat(other)),up):F0} mm above it");
        }

        // Somewhere steep of one kind of ground, within reach of a landing.
        static bool SeekSlope(int world,float bear,float least,float most,out LandingSite near,out double east,out double north,out Vector3 normal)
        {
            OceanWorld.World=world;
            var random=new System.Random(5);
            near=default;
            (east,north,normal)=(0,0,Vector3.up);
            for(int k=0;k<1500000;k++)
            {
                int x=4*random.Next(-50000,50000), z=4*random.Next(-50000,50000);
                var bed=Bed(x,z,out float y,out normal);
                float grade=Mathf.Sqrt(1-normal.y*normal.y)/normal.y;
                if(bed.Bear<bear || y<6 || grade<least || grade>most) continue;
                bool plane=true;
                for(int i=-6;i<=6 && plane;i+=2)
                for(int j=-6;j<=6 && plane;j+=2)
                    plane=i*i+j*j>36 || Mathf.Abs(OceanWorld.Height(x+4*i,z+4*j)-y+(4*i*normal.x+4*j*normal.z)/normal.y)<.55f && Bed(x+4*i,z+4*j,out _,out _).Bear>.6f*bear;
                if(!plane) continue;
                for(int t=0;t<400;t++)
                {
                    int a=x+4*random.Next(-60,61), b=z+4*random.Next(-60,61);
                    if(!LandingSite.Survey(world,a,b,OceanWorld.Height(a,b),out near,out _)) continue;
                    (east,north)=(x,z);
                    return true;
                }
            }
            return false;
        }

        // Through the real struts, from just above the ground.
        static IEnumerator Touchdown(double east,double north,float above,Vector3 velocity,Quaternion pose)
        {
            OceanWorld.TryLand(east,north,out float deck,out _);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck+above,velocity);
            game.StopTurn(pose);
            Hidden("SetStation",Expedition.Station.Walking);
            Stand(new Vector2(9,-31));
            yield return frames(500);
            Stand(new Vector2(9,-31));
            yield return frames(30);
            Log($"tilt {Vector3.Angle(game.Rotation*Vector3.up,Vector3.up):F1} degrees, tumbling {game.Local.Tumbling}, landed {game.FreightLanded}, legs {game.damage.LegsIntact}, {Heavy.Count} dents");
        }

        // Drive a full load up over the toe with the keys and back down again.
        static IEnumerator Over(Vehicle vehicle,float empty)
        {
            void Press(params Key[] keys)
            {
                InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
                InputSystem.Update();
            }
            var ramp=game.CargoRamp;
            string name=vehicle.Spec.Callsign.ToLowerInvariant();
            for(int i=0;i<vehicle.Spec.Cargo.Length;i++) vehicle.Stow(i,vehicle.Spec.Cargo[i].Most);
            bool parked=false;
            for(float back=3.5f;back<8 && !parked;back+=.5f) parked=vehicle.Park(new Vector3(0,ramp.Tip.y,ramp.Tip.z-back),0);
            if(!parked) throw new InvalidOperationException("No room behind the ramp for the "+name);
            // Beside it and looking at the seat, as a rider who presses E.
            game.transform.position=vehicle.Root.TransformPoint(1.75f,0,0);
            game.eyes.transform.position=vehicle.Root.TransformPoint(1.75f,1.5f,0);
            game.eyes.transform.LookAt(vehicle.Root.TransformPoint(0,.7f,0));
            Physics.SyncTransforms();
            game.Mount(vehicle);
            if(!vehicle.Riding) throw new InvalidOperationException("Could not take the seat of the "+name);
            if(!vehicle.Powered) vehicle.TogglePower();
            float before=ramp.Sunk, deepest=0, off=0;
            IEnumerator Roll(Key key,float until)
            {
                for(int i=0;i<400 && (key==Key.W ? vehicle.Root.position.z<until : vehicle.Root.position.z>until);i++)
                {
                    float x=vehicle.Root.position.x, slant=Vector3.SignedAngle(Vector3.forward,Vector3.ProjectOnPlane(vehicle.Root.forward,Vector3.up),Vector3.up);
                    float want=Mathf.Clamp(-x*28,-18,18)*(key==Key.W?1:-1)-slant;
                    Press(Mathf.Abs(want)<1.2f?new[]{key}:new[]{key,want*(key==Key.W?1:-1)>0?Key.D:Key.A});
                    yield return frames(1);
                    deepest=Mathf.Max(deepest,ramp.Sunk);
                }
                Press(Key.Space);
                yield return frames(45);
                deepest=Mathf.Max(deepest,ramp.Sunk);
            }
            yield return Roll(Key.W,ramp.Tip.z+vehicle.Spec.HalfBase+.35f);
            Log($"{name}: stands at {vehicle.Root.position-ramp.Tip:F2} from the toe with {Land().Vehicle(0).Kilograms:F0} kg, toe {1000*ramp.Sunk:F1} mm, empty {1000*empty:F1}");
            for(int i=0;i<vehicle.Spec.Wheels.Length;i++)
            {
                var hub=vehicle.Root.TransformPoint(vehicle.Spec.Wheels[i].X,0,vehicle.Spec.Wheels[i].Z);
                float drop=ramp.Drop(hub), tyre=-vehicle.Frame.Springs[i].rut;
                Log($"{name}: wheel {i} stands {1000*tyre:F1} mm low, the tread under it {1000*drop:F1}");
                off=Mathf.Max(off,Mathf.Abs(tyre-drop));
            }
            Require(off<.004f,$"{name}: the wheels stand on the drawn ramp, {1000*off:F1} mm off at most");
            yield return shot("ramp-"+name,On(Flat(ramp.Tip+new Vector3(-3.4f,0,-2.4f)),1.5f),On(Flat(ramp.Tip+new Vector3(0,0,.7f)),.5f),50);
            yield return shot("ramp-"+name+"-wheel",On(Flat(ramp.Tip+new Vector3(-2.3f,0,-.9f)),.55f),On(Flat(ramp.Tip+new Vector3(-.4f,0,.2f)),.15f),46);
            yield return Roll(Key.W,ramp.Tip.z+3);
            yield return Roll(Key.S,ramp.Tip.z-3.5f);
            Press();
            Require(deepest>before && deepest>1.03f*empty && deepest<=Footprints.Bearing.Limit,$"{name}: a full load over the lip presses it from {1000*before:F1} to {1000*deepest:F1} mm");
            yield return shot("ramp-"+name+"-down",On(Flat(ramp.Tip+new Vector3(-3.4f,0,-4.4f)),1.7f),On(Flat(ramp.Tip+new Vector3(0,0,-1)),.2f),56);
            vehicle.ReleaseRider();
            vehicle.Return();
            for(int i=0;i<vehicle.Spec.Cargo.Length;i++) vehicle.Stow(i,0);
            Stand(new Vector2(9,-31));
            yield return frames(20);
        }

        static IEnumerator Pictures(string name,int aft,float side=1)
        {
            var tip=game.CargoRamp.Tip;
            var foot=LandingGear.Feet[aft];
            Vector3 Up(Vector3 p,float height) => On(Flat(p),height);
            if(game.CargoRamp.Open)
            {
                yield return shot(name+"-toe",Up(tip+new Vector3(side*2.75f,0,-.95f),.62f),Up(tip+new Vector3(side*1.45f,0,0),0),50);
                yield return shot(name+"-toe-other",Up(tip+new Vector3(-side*2.75f,0,-.95f),.62f),Up(tip+new Vector3(-side*1.45f,0,0),0),50);
                yield return shot(name+"-ramp",Up(tip+new Vector3(side*3.4f,0,-3.4f),1.7f),Up(tip,.05f),60);
            }
            if(game.damage.LegIntact(aft)) yield return shot(name+"-shoe",Up(foot+new Vector3(side*1.75f,0,-1.25f),.7f),Up(foot,.05f),48);
        }

        static IEnumerator Trials()
        {
            if(Trial("vehicles"))
            {
                if(!SeekPad(1,Kind.Sand,out var site)) throw new InvalidOperationException("No landing on sand");
                yield return Land(site);
                yield return Sun(24);
                yield return Gate(true);
                yield return frames(40);
                var ramp=game.CargoRamp;
                float depth=ramp.Sunk;
                var dent=Heavy.At(Heavy.Newest);
                var toe=game.Model.Rig.Body("Ramp toe");
                var skin=toe.GetComponentInChildren<MeshRenderer>().transform;
                var edge=skin.TransformPoint(DrayRamp.Heel);
                float drop=toe.TransformPoint(DrayRamp.Heel).y-edge.y;
                Require(Mathf.Abs(drop-depth)<.001f,$"toe mesh settles {1000*drop:F1} mm below the solid pose");
                Require(dent.lip && dent.held && depth>0 && depth<=Footprints.Bearing.Limit &&
                    dent.Deepest>0 && dent.Deepest<=Footprints.Bearing.Limit,
                    $"sand: toe settles {1000*depth:F1} mm into a {1000*dent.Deepest:F1} mm mark");

                // Hand the same spot to a remote Dray between frames. Keep its
                // gear up so that only the toe can take over a mark.
                int marks=Heavy.Count;
                ramp.Depart(game);
                using(var other=new CrewShip(game))
                {
                    var remote=new CrewFrame{Landed=true,RampProgress=1,RampSlope=ramp.SlopeDegrees};
                    other.Show(Vector3.zero,Quaternion.identity,false,0,0,1f/30);
                    for(int i=0;i<30;i++) other.Aft(1,remote,null,1f/30,null);
                    Require(Mathf.Abs(other.Stern.Sunk-depth)<.003f && Heavy.Count==marks && Heavy.At(Heavy.Newest) is { held:true,lip:true },
                        $"another ship sees the same mark, toe {1000*other.Stern.Sunk:F1} mm against our {1000*depth:F1} mm");
                }
                yield return frames(40);
                // The sand stays packed. Compare both vehicles with the empty
                // ramp, and each with the deepest mark so far.
                foreach(var vehicle in new Vehicle[]{game.Trike,game.Drover}) yield return Over(vehicle,depth);
            }

            if(Trial("slope"))
                foreach(var (label,bear,world,least,most) in new[]{("slope-sand",.014f,1,.09f,.13f),("slope-soil",.004f,0,.12f,.19f)})
                {
                    if(!SeekSlope(world,bear,least,most,out var near,out double e,out double n,out var up)) { Log($"no {label}"); continue; }
                    Log($"{label}: {Vector3.Angle(up,Vector3.up):F1} degrees at {e:F0} {n:F0}");
                    yield return Land(near);
                    // The hill falls across the ship, then along it.
                    foreach(float turn in new[]{0f,90f})
                    {
                        float yaw=turn-Mathf.Atan2(up.x,up.z)*Mathf.Rad2Deg;
                        string name=label+(turn==0?"-along":"-across");
                        Heavy.Clear();
                        yield return Touchdown(e,n,.35f,new(0,-.8f,0),Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,-yaw,0));
                        yield return Sun(28);
                        var ramp=game.CargoRamp;
                        if(!game.ToggleCargoRamp()) Log($"{name}: the ramp stays shut");
                        else yield return frames(260);
                        Report(name);
                        Agree(name);
                        yield return Pictures(name,2);
                        if(ramp.Open)
                        {
                            var tip=ramp.Tip;
                            yield return Gate(false);
                            yield return shot(name+"-lifted",On(Flat(tip+new Vector3(3.4f,0,-3.4f)),1.7f),On(Flat(tip),.05f),60);
                        }
                    }
                }

            if(Trial("turned"))
                foreach(var (label,least,most) in new[]{("turned-level",0f,.02f),("turned-slope",.10f,.20f)})
                {
                    if(!SeekSlope(1,.014f,least,most,out var near,out double e,out double n,out _)) throw new InvalidOperationException("No "+label);
                    yield return Land(near);
                    Heavy.Clear();
                    Vector2 away=new((float)(e-East),(float)(n-North)), aside=away+new Vector2(9,0);
                    Stand(away+new Vector2(4,-4));
                    yield return frames(120);
                    foreach(var spot in new[]{away,aside})
                    {
                        Find(spot.x,spot.y,out var ground);
                        var foot=new Footprints.Bearing();
                        for(int i=0;i<40;i++) foot.Press(game,new(ground.point,Quaternion.FromToRotation(Vector3.up,ground.normal),new(.446f,.7245f),.163f,false),4000,1f/30);
                        foot.Release(game);
                    }
                    Require(Heavy.Count==2,label+": two marks");
                    // Soil moves far off. It must not cost these two.
                    void Dig(float dx) => ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,East+away.x+dx,North+away.y,1,2,Vector2.up,0,1,.1f,.6f));
                    IEnumerator Wait()
                    {
                        for(float until=Time.time+4;Time.time<until;)
                        {
                            game.weather.Simulate(game,.0001f);
                            yield return frames(1);
                        }
                    }
                    Dig(-30);
                    yield return Wait();
                    Require(Heavy.Count==2,label+": a hole 30 m away leaves both");
                    Dig(0);
                    yield return Wait();
                    Require(Heavy.Count==1,$"{label}: a hole takes the mark it goes through and leaves the one beside it, {Heavy.Count} left");
                    yield return shot(label,On(away+new Vector2(4.5f,-5.5f),2.2f),On(away+new Vector2(4.5f,0)),70);
                    ImpactField.Reset();
                }

            if(Trial("wreck"))
            {
                if(!SeekPad(1,Kind.Sand,out var site)) throw new InvalidOperationException("No sand");
                foreach(int lost in new[]{1,4})
                {
                    yield return Land(site);
                    Heavy.Clear();
                    yield return frames(60);
                    for(int i=3;i>3-lost;i--) game.damage.Contact(LandingGear.Feet[i],Vector3.up,8,2+i);
                    yield return Touchdown(site.East,site.North,1.2f,new(0,-1,0),game.Rotation);
                    yield return Sun(28);
                    string name=lost==4?"wreck-belly":"wreck-one-leg";
                    Require(game.damage.LegsIntact==4-lost,$"{name}: {game.damage.LegsIntact} legs left");
                    if(!game.ToggleCargoRamp()) Log($"{name}: the ramp stays shut");
                    else yield return frames(260);
                    Report(name);
                    Agree(name);
                    for(int i=4-lost;i<4;i++) Require(Sunk(i)==0,$"{name}: a lost leg presses nothing");
                    int version=Heavy.Version;
                    yield return frames(90);
                    Log($"{name}: redrawn {Heavy.Version-version} times in three seconds");
                    yield return shot(name+"-stern",On(new Vector2(9,-33),2.2f),On(new Vector2(0,-20),.5f),60);
                    yield return shot(name+"-side",On(new Vector2(17,-6),1.7f),On(new Vector2(0,-6),.8f),70);
                    yield return Pictures(name,lost==4?3:2);
                    if(game.CargoRamp.Open) yield return Gate(false);
                    game.damage.Service();
                }
            }

            if(Trial("wet"))
            {
                if(!SeekPad(1,Kind.Soil,out var site)) throw new InvalidOperationException("No soil");
                yield return Land(site);
                game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
                yield return frames(900);
                yield return Gate(true);
                yield return frames(40);
                Log($"rain {game.weather.LocalAir.Rain:F2}");
                Report("wet soil");
                Agree("wet soil");
                yield return Pictures("wet-soil",2);
                var tip=game.CargoRamp.Tip;
                yield return Gate(false);
                float life=1;
                for(int i=0;i<Footprints.Dents.Capacity;i++) if(Heavy.Holds(Heavy.Newest-i) && !Heavy.At(Heavy.Newest-i).held) life=Heavy.At(Heavy.Newest-i).life;
                yield return shot("wet-soil-lifted",On(Flat(tip+new Vector3(3,0,-3.2f)),1.7f),On(Flat(tip),.05f),56);
                Log($"rain has left {life:P0} of the trough");
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            }

            if(Trial("world"))
                foreach(var (world,kind) in new[]{(2,Kind.Sand),(2,Kind.Soil),(2,Kind.Snow),(3,Kind.Soil),(3,Kind.Gravel)})
                {
                    if(!SeekPad(world,kind,out var site)) { Log($"no {kind} on world {world}"); continue; }
                    string name=$"world{world}-{kind.ToString().ToLowerInvariant()}";
                    yield return Land(site);
                    yield return Sun(24);
                    yield return Gate(true);
                    yield return frames(40);
                    Report(name);
                    Agree(name);
                    yield return Pictures(name,2);
                    yield return Gate(false);
                }

            if(Trial("edge"))
            {
                if(!SeekPad(1,Kind.Sand,out var site)) throw new InvalidOperationException("No sand");
                yield return Land(site);
                yield return Sun(24);
                yield return Gate(true);
                var tip=game.CargoRamp.Tip;
                yield return Gate(false);
                // The ship leaves, a trike passes, and the marks are seen, from ever
                // farther away, through a longer lens, across the borders of both
                // detailed maps.
                var foot=LandingGear.Feet[2];
                double east=site.East,north=site.North;
                for(int i=0;i<200;i++)
                {
                    int x=(int)Math.Round(east/4)*4+4*(i%5-2), z=(int)Math.Round(north/4)*4+64+4*(i/5);
                    if(!LandingSite.Survey(1,x,z,OceanWorld.Height(x,z),out var next,out _)) continue;
                    yield return Park(next);
                    break;
                }
                var away=Quaternion.Inverse(game.Rotation)*new Vector3((float)(east-East),0,(float)(north-North));
                (tip,foot)=(tip+away,foot+away);
                Stand(Flat(tip+new Vector3(6,0,-8)));
                game.enabled=false;
                new Rig(Flat(foot+new Vector3(-1.6f,0,-3)),0){speed=3}.Go(3,0,2);
                game.enabled=true;
                foreach(float far in new[]{3.2f,4.2f,15f,19f,21f,23f,26f,38f,42f})
                {
                    yield return shot(FormattableString.Invariant($"edge-{far:00}m"),On(Flat(tip+new Vector3(-.2f*far,0,-far)),1.7f+.06f*far),On(Flat(tip),0),2*Mathf.Atan(1.9f/far)*Mathf.Rad2Deg);
                    yield return shot(FormattableString.Invariant($"edge-shoe-{far:00}m"),On(Flat(foot+new Vector3(-.2f*far,0,-far)),1.7f+.12f*far),On(Flat(foot+new Vector3(-.7f,0,0)),0),2*Mathf.Atan(1.5f/far)*Mathf.Rad2Deg);
                }
            }

            if(Trial("cross"))
            {
                if(!SeekPad(1,Kind.Sand,out var site)) throw new InvalidOperationException("No sand");
                yield return Land(site);
                yield return Sun(24);
                yield return Gate(true);
                var tip=game.CargoRamp.Tip-new Vector3(0,0,-.08f);
                yield return Gate(false);
                var foot=LandingGear.Feet[2];
                double east=site.East,north=site.North;
                var gone=default(LandingSite);
                for(int i=0;i<200;i++)
                {
                    int x=(int)Math.Round(east/4)*4+4*(i%5-2), z=(int)Math.Round(north/4)*4+48+4*(i/5);
                    if(LandingSite.Survey(1,x,z,OceanWorld.Height(x,z),out gone,out _)) break;
                }
                yield return Park(gone);
                var away=Quaternion.Inverse(game.Rotation)*new Vector3((float)(east-East),0,(float)(north-North));
                Stand(Flat(away+new Vector3(9,0,-31)));
                // A trike over the shoe mark and the trough, a pilot after it.
                foreach(var (at,name) in new[]{(foot,"shoe"),(tip,"trough")})
                {
                    var middle=Flat(away+at);
                    game.enabled=false;
                    var rig=new Rig(middle-new Vector2(0,4),0){speed=3};
                    game.eyes.transform.position=On(middle+new Vector2(2,-1),1.6f);
                    yield return frames(4);
                    float before=Read(middle+new Vector2(.30f,0),.05f).mean;
                    yield return shot("cross-"+name+"-before",On(middle+new Vector2(-1.9f,-1.6f),1.1f),On(middle,0),56);
                    game.enabled=false;
                    game.eyes.transform.position=On(middle+new Vector2(2,-1),1.6f);
                    yield return frames(4);
                    rig.Go(3,0,2.6f);
                    Walk(middle+new Vector2(-1.6f,.25f),new(1,0),5);
                    yield return frames(6);
                    var under=Read(middle,.05f);
                    var beside=Read(middle+new Vector2(.30f,0),.05f);
                    Require(before>-.01f || beside.mean<.7f*before,$"{name}: a trike does not fill the mark it crosses");
                    Log($"{name}: under the front wheel {1000*under.mean:F1} mm, beside it {1000*beside.mean:F1} mm and {1000*before:F1} mm before, a wheel in it {1000*Land().Vehicle(0).Depth(0):F1} mm");
                    yield return shot("cross-"+name,On(middle+new Vector2(-1.9f,-1.6f),1.1f),On(middle,0),56);
                }
            }

            if(Trial("splash"))
                foreach(var (world,kind) in new[]{(1,Kind.Sand),(0,Kind.Mud),(3,Kind.Snow)})
                {
                    if(!SeekPad(world,kind,out var site)) continue;
                    yield return Land(site);
                    yield return Sun(24);
                    float pace=Time.captureDeltaTime;
                    foreach(int wait in new[]{3,8})
                    {
                        if(!game.ToggleCargoRamp()) throw new InvalidOperationException("The ramp does not answer");
                        for(int i=0;i<300 && !game.CargoRamp.Open;i++) yield return frames(1);
                        yield return frames(wait);
                        Time.captureDeltaTime=1e-5f;
                        var tip=game.CargoRamp.Tip;
                        var spray=game.weather.exhaust.transform.Find("Entrained spray").GetComponent<ParticleSystem>();
                        string Drops()
                        {
                            var all=new ParticleSystem.Particle[450];
                            int n=spray.GetParticles(all);
                            return n==0 ? "none" : $"{n}, the first at {all[0].position} of {all[0].GetCurrentSize(spray):F3} m and {all[0].GetCurrentColor(spray)}, {all[0].remainingLifetime:F2} s left";
                        }
                        Log($"{kind} after {wait} frames of {pace:F4} s: toe at {tip}, sunk {1000*game.CargoRamp.Sunk:F0} mm, dust {game.weather.exhaust.DustCount}, drops {Drops()}, playing {spray.isPlaying}, drawn {spray.GetComponent<ParticleSystemRenderer>().enabled}, active {spray.gameObject.activeInHierarchy}");
                        yield return shot($"splash-{kind.ToString().ToLowerInvariant()}-{wait}",On(Flat(tip+new Vector3(2.2f,0,-2.6f)),.8f),On(Flat(tip+new Vector3(.4f,0,0)),.12f),54);
                        Log($"after the picture: drops {Drops()}");
                        Time.captureDeltaTime=pace;
                        yield return Gate(true);
                        yield return Gate(false);
                    }
                }
        }
    }
}
#endif
