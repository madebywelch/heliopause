using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("pasture-nitrogen")]
        static IEnumerator Nitrogen(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,722,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            var field=t.plants;
            if(!MeadowPair.Arrived) field.SowMeadow(true);
            BinarySystem.Advance(FloraField.RootSeconds+1);
            // Pick the highest unobscured sun over the whole recovery interval.
            double noon=0;
            float best=0;
            float Sun(double delay)
            {
                var star=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+delay);
                return star.Direction.y*star.Visibility;
            }
            const int recovery=540;
            for(double d=0;d<SolarSystem.DayOf(0);d+=900)
            {
                float height=Mathf.Min(Sun(d),Sun(d+recovery));
                if(height>best) (best,noon)=(height,d);
            }
            BinarySystem.Advance(noon);
            game.weather.Simulate(game,1f/60);
            field.RegrowAtOnce();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            Vector3 eye=default,middle=default;
            bool Clear(Vector3[] roots)
            {
                middle=(roots[0]+roots[2])*.5f;
                var across=Vector3.ProjectOnPlane(roots[2]-roots[0],up).normalized;
                eye=middle+up*1.65f+Vector3.Cross(up,across)*.95f;
                foreach(var root in roots)
                {
                    if(Occluded(root+up*.24f,-game.weather.daylight.transform.forward,16)) return false;
                    for(int i=-1;i<=1;i++)
                    {
                        var to=root+up*.12f+across*(i*.14f)-eye;
                        if(Occluded(eye,to.normalized,to.magnitude-.18f)) return false;
                    }
                }
                return true;
            }
            bool Occluded(Vector3 from,Vector3 direction,float length) =>
                field.Identify(new Ray(from,direction),length,out _,out _,out _);
            field.Refresh(true); // Identify tests only submitted plants.
            var beds=field.NitrogenBeds(t,Clear);
            yield return Frames(24);
            field.RegrowAtOnce();
            for(int crop=1;crop<=10;crop++)
            {
                foreach(var bed in beds)
                {
                    if(!field.Cut(bed,out _)) throw new InvalidOperationException("No ripe crop "+crop);
                    if(bed.Bed!=beds[0].Bed && !field.Spread(bed,false,out _))
                        throw new InvalidOperationException("No compost "+crop);
                    var plug=field.sedges[bed.Donor];
                    int expected=crop*(bed.Bed==beds[0].Bed?5:bed.Bed==beds[1].Bed?4:0);
                    if(plug.deficit!=expected) throw new InvalidOperationException($"Crop {crop} missing {plug.deficit}, expected {expected}");
                    if(crop==10) continue;
                    // Repeat the same ripe harvest in the same weather.
                    plug.clipped=plug.Blades(game.EcologyTime+SolarSystem.DayOf(0));
                    plug.bitten=0;
                    field.PutSedge(plug);
                }
            }
            RunChecks.CheckNitrogen(field,beds);
            foreach(int seconds in new[]{0,recovery})
            {
                BinarySystem.Advance(seconds);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle+up*.14f-eye,up));
                game.eyes.fieldOfView=43;
                for(int frame=0;frame<24;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.RegrowAtOnce();
                var lamp=game.weather.daylight;
                float elevation=Vector3.Dot(up,-lamp.transform.forward);
                Debug.Log($"LOOK nitrogen {seconds}s sun {elevation:F3}, intensity {lamp.intensity:F3}");
                if(elevation<.38f || lamp.intensity<=0)
                    throw new InvalidOperationException("No direct daylight over the beds");
                string Report(int i)
                {
                    var plug=field.sedges[beds[i].Donor];
                    return $"{plug.Blades(game.EcologyTime,true):F3} blades, {plug.deficit} missing";
                }
                Debug.Log($"LOOK nitrogen {seconds}s plain {Report(0)}, compost {Report(1)}, knots and compost {Report(2)}");
                yield return Still("pasture-nitrogen-"+seconds,eye,middle+up*.14f,up,43);
            }
            game.enabled=true;
        }

        [LookView("pasture-glove")]
        static IEnumerator PastureGlove(Vector3 spot,Vector3 light) => PastureGloveView(false);

        [LookView("plant-wheel")]
        static IEnumerator PlantWheel(Vector3 spot,Vector3 light) => PastureGloveView(true);

        static IEnumerator PastureGloveView(bool wheel)
        {
            // Shot 166. The seed's preferred landing can move between builds.
            const int x=-49972,z=37708;
            game.enabled=true;
            game.Settings.music=0;
            game.Settings.numbers=0;
            game.Pack.Stow();
            game.SelectTerrain(2);
            Call(game,"MoveSite",LandingSite.First);
            var site=LandingSite.Recover(new Mooring {East=x,North=z,Deck=17.30534f,
                Pose=new Quaternion(.01496827f,.00001124f,-.00498338f,.99987555f)});
            Debug.Log($"LOOK glove terrain {ReliefMap.Revision} at {site.East},{site.North} deck {site.Deck}");
            if(site.East!=x || site.North!=z || Mathf.Abs(site.Deck-17.30534f)>.1f)
                throw new InvalidOperationException("Shot 166 needs the original meadow");
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(150);
            Helmet(false);
            Layer(false).enabled=true;
            Place(new Vector3(18.69f,0,-3.19f),-95);
            Face(-95,10);
            yield return Frames(60);
            var field=game.weather.GetComponent<FloraField>();
            var foot=game.Rotation*game.transform.position;
            double e=game.Latitude*OceanWorld.Radius+foot.x,n=game.SurfaceAngle*OceanWorld.Radius+foot.z;
            CrewPlants.Change lift=default;
            for(int i=0;i<600;i++)
            {
                double r=.1+i*.005;
                if(field.AimSedge(e-1+r*Math.Cos(2.4*i),n+r*Math.Sin(2.4*i),out var tuft,out _) &&
                    !tuft.Shrub && !tuft.bloom && tuft.size*tuft.clipped>lift.size*lift.clipped) lift=tuft;
            }
            if(lift.kind==0) throw new InvalidOperationException("No sedge beside the pilot");
            if(wheel)
            {
                field.MoveSedge(lift);
                yield return Frames(50);
                for(int i=0;i<36 && !game.PlantChoices;i++)
                {
                    Face(-95+i*10,64);
                    yield return Frames(3);
                }
                if(!game.PlantChoices) throw new InvalidOperationException("No planting spot. "+game.Prompt);
                yield return Frames(10);
                Save("plant-tap");
                Press(Key.E);
                yield return Frames(24);
                Press(Key.E,Key.DownArrow);
                yield return Frames(6);
                if(!game.Hands.ActionWheel || game.Hands.ActionChoice!=1) throw new InvalidOperationException("No plant wheel");
                Save("plant-wheel");
                Press();
                yield return Frames(10);
                if(!field.InHand(out var plant) || !plant.Sealed) throw new InvalidOperationException("Did not seal plant");
                yield break;
            }
            Debug.Log($"LOOK glove {game.Latitude}, {game.SurfaceAngle}, audio {AudioSettings.outputSampleRate} Hz");
            using var film=File.Create(Path.Combine(Folder,"glove.mjpeg.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"glove.pcm.txt")));
            float volume=AudioListener.volume;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int f=-30;f<180;f++)
                {
                    Face(-95,Mathf.Lerp(35,10,Mathf.SmoothStep(0,1,(f-15)/32f)));
                    if(f==15) field.MoveSedge(lift);
                    if(f==90 || f==135) Press(Key.N);
                    else Press();
                    yield return Frames(1);
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var samples=new NativeArray<float>(count*2,Allocator.Temp);
                    if(count>0 && AudioRenderer.Render(samples) && f>=0)
                        foreach(float sample in samples) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    if(f<0) continue;
                    film.Write(Jpeg());
                    if(f is 75 or 118 or 165)
                    {
                        if(!field.InHand(out var held) || held.Donor!=lift.Donor || held.Sealed!=(f==118) ||
                            held.loose && held.reserveWh!=0) throw new InvalidOperationException("Wrong hand at "+f+" "+game.Prompt);
                        Debug.Log($"LOOK glove {f} {held.caseId} {held.revision} {game.Prompt}");
                        if(f==75) Save("pasture-glove");
                    }
                }
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=volume;
            }
        }

        [LookView("pasture-crew")]
        static IEnumerator PastureCrew(Vector3 spot,Vector3 light) => ShowPasture(light,true);

        [LookView("vesper-pasture")]
        static IEnumerator Pasture(Vector3 spot,Vector3 light) => ShowPasture(light,false);

        [LookView("knotbloom-hay")]
        static IEnumerator FlowerHay(Vector3 spot,Vector3 light) => FlowerCase(spot,light);

        [LookView("knotbloom-carry")]
        static IEnumerator FlowerCase(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,722,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            yield return ShowPasture(game.Sun.Direction,false,flower:true);
        }

        [LookView("pasture-compost")]
        static IEnumerator Compost(Vector3 spot,Vector3 light) => ShowPasture(light,false,true);

        static IEnumerator ShowPasture(Vector3 light,bool crew,bool compare=false,bool flower=false)
        {
            Helmet(false);
            var field=game.weather.GetComponent<FloraField>();
            game.Pack.Stow();
            game.enabled=false;
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var ahead=Vector3.ProjectOnPlane(-light,up).normalized;
            var side=Vector3.Cross(up,ahead);
            var walk=game.Rotation*game.transform.position;
            double east=game.Latitude*OceanWorld.Radius+walk.x,north=game.SurfaceAngle*OceanWorld.Radius+walk.z;
            CrewPlants.Change lift=default;
            for(int i=-40;i<=40;i++)
            for(int j=-40;j<=40;j++)
            {
                if(!field.AimSedge(east+.38*i,north+.38*j,out var candidate,out _) || candidate.bloom!=flower || candidate.size<=lift.size) continue;
                if(Only=="knotbloom-hay" && Knotbloom.Form(candidate.Lineage)>=Knotbloom.PinkForms) continue;
                lift=candidate;
            }
            if(lift.kind==0) throw new InvalidOperationException("No donor in walking range");
            Vector3 At((int,int,int) site)
            {
                FloraField.SedgePoint(site,out double e,out double n);
                return Place(e,n,OceanWorld.Height(e,n));
            }
            IEnumerator CompareBeds(CrewPlants.Change donor)
            {
                // Two empty sites in the same light. Match the plant size, line and bite.
                FloraField.SedgePoint(donor.Bed,out double x,out double z);
                CrewPlants.Change left=default,right=default;
                var across=game.Rotation*side;
                for(int i=0;i<2000;i++)
                {
                    double a=i*2.4,r=2+.25*Math.Sqrt(i);
                    if(!field.AimSedge(x+r*Math.Cos(a),z+r*Math.Sin(a),out left,out _) || !left.suitable) continue;
                    FloraField.SedgePoint(left.Bed,out double e,out double n);
                    if(!field.AimSedge(e+.78*across.x,n+.78*across.z,out right,out _) || !right.suitable) continue;
                    var delta=At(right.Bed)-At(left.Bed);
                    if(Vector3.Dot(delta,side)>.59f && Mathf.Abs(Vector3.Dot(delta,ahead))<.14f &&
                        Mathf.Abs(Vector3.Dot(delta,up))<.09f) break;
                    right=default;
                }
                if(!right.suitable) throw new InvalidOperationException("No paired pasture beds");
                field.MoveSedge(left);
                left.carrier=-2;
                field.MoveSedge(left);
                left=field.sedges[left.Donor];
                right.carrier=-2;
                (right.x,right.z,right.site)=right.Bed;
                right.time=left.time;
                field.PutSedge(right);
                BinarySystem.Advance(FloraField.RootSeconds+1);
                yield return Frames(20);
                var middle=(At(left.Bed)+At(right.Bed))*.5f;
                var eye=middle+up*.89f-ahead*1.16f;
                void Require(bool ok,string message)
                {
                    if(!ok) throw new InvalidOperationException("Compost: "+message);
                }
                left.carrier=right.carrier=0;
                Require(field.Cut(left,out _) && field.Cut(right,out _),"matching cuts");
                RunChecks.CheckCompost(game,field,left,right);
                foreach(int seconds in new[]{0,540})
                {
                    BinarySystem.Advance(seconds);
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(20);
                    field.RegrowAtOnce();
                    float plain=field.sedges[left.Donor].Blades(game.EcologyTime,visible:true);
                    float fed=field.sedges[right.Donor].Blades(game.EcologyTime,visible:true);
                    Require(Mathf.Abs(field.sedges[left.Donor].Blades(game.EcologyTime)-
                        field.sedges[right.Donor].Blades(game.EcologyTime))<.001f,"same dry stock");
                    Debug.Log($"LOOK compost {seconds}s plain {plain:F3} fed {fed:F3}");
                    Require(seconds==0?Mathf.Abs(plain-fed)<.001f:fed>plain+.10f && fed<=1,"daylight recovery");
                    yield return Still("pasture-compost-"+seconds,eye,middle+up*.14f,up,44);
                }
                var recovering=field.sedges[left.Donor];
                double now=game.EcologyTime;
                float crown=recovering.Blades(now,visible:true),stock=recovering.Blades(now);
                Require(crown>stock && crown<1 && field.Spread(left,true,out var treated) &&
                    treated.clipped==stock && treated.Blades(now,visible:true)>=crown,"mid-growth dose keeps shoots and banks dry stock");
                RunChecks.CheckCompostGuest(field.sedges[left.Donor],now);
                field.RestoreDamage(field.CaptureDamage());
                Require(field.sedges[left.Donor].Blades(now,visible:true)>=crown,"saved crown");
                BinarySystem.Advance(SolarSystem.DayOf(0));
                Require(field.Cut(right,out _) && !field.sedges[right.Donor].composted,"next cut spends the dose");
                game.enabled=true;
            }
            var source=At(lift.Bed);
            if(crew)
            {
                const int peer=3;
                lift.carrier=peer;
                if(!field.AcceptSedge(ref lift,peer)) throw new InvalidOperationException("Crew lift rejected");
                using var mate=new CrewSuit(game,peer);
                var facing=Quaternion.LookRotation(-ahead,up);
                var target=source+up*1.38f+facing*new Vector3(.12f,0,.27f);
                var home=game.eyes.transform.position;
                game.eyes.transform.position=target-ahead*1.4f;
                void Pose()
                {
                    mate.Show(source,facing,12,Vector3.zero,false,false,1f/30,outside:true);
                    mate.CarryLoad(null,null,false,plant:CrewSuit.SedgeFor(game,peer));
                }
                Pose();
                var grip=Part<Transform>(mate,"plantGrip");
                if(!grip || !grip.gameObject.activeInHierarchy) throw new InvalidOperationException("Missing crew sedge");
                yield return Still("pasture-crew",target+facing*new Vector3(.65f,.12f,1.21f),target,up,42);
                lift.carrier=-1;
                if(!field.AcceptSedge(ref lift,peer)) throw new InvalidOperationException("Crew set rejected");
                Pose();
                if(grip.gameObject.activeSelf) throw new InvalidOperationException("Crew kept the planted sedge");
                game.eyes.transform.position=home;
                game.enabled=true;
                yield break;
            }
            field.MoveSedge(lift);
            if(!field.InHand(out var packed)) throw new InvalidOperationException("No lifted root");
            field.RestoreDamage(field.CaptureDamage());
            if(!field.InHand(out var loaded) || loaded.Donor!=packed.Donor || loaded.Bed!=packed.Bed ||
                loaded.bloom!=flower || loaded.line!=packed.line || loaded.size!=packed.size || loaded.Blades(loaded.time+86400)!=packed.clipped)
                throw new InvalidOperationException("Cold sleep changed the lifted plug");
            yield return Frames(12);
            if(compare)
            {
                yield return CompareBeds(lift);
                yield break;
            }
            if(!flower) yield return Still("pasture-gap",source+up*.77f-ahead*.69f,source+up*.035f,up,48);
            var eye=game.eyes.transform;
            // Planting can leave the eyes at kneeling height with the suit facing elsewhere.
            // Let the walking controller settle both in the same daylight as the case.
            double jump=0;
            float best=-1;
            for(double d=0;d<SolarSystem.DayOf(0);d+=300)
            {
                var sun=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d);
                float height=sun.Direction.y*sun.Visibility;
                if(height>best) (best,jump)=(height,d);
                if(best>.6f) break;
            }
            BinarySystem.Advance(jump);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var daylight=SolarSystem.Observe(game).Direction;
            var forward=Quaternion.Inverse(game.Feet.Facing(0))*inv*Quaternion.AngleAxis(145,Vector3.up)*daylight;
            float yaw=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,pitch=12;
            game.Feet.Reset();
            game.eyes.fieldOfView=game.Settings.viewFoot;
            const float dt=1f/60;
            for(int i=0;i<60 || ShaderUtil.anythingCompiling;i++)
            {
                game.weather.Simulate(game,dt);
                game.Feet.Face(ref yaw,ref pitch);
                game.Feet.Walk(Vector3.zero,false,false,false,dt,true);
                eye.localRotation=game.Feet.Gaze(pitch);
                field.Refresh(false);
                game.Tools.Tick(dt);
                yield return Frames(1);
            }
            if(game.Feet.Crouched || daylight.y<=0)
                throw new InvalidOperationException("Expected a standing carry in daylight");
            if(!Part<Transform>(Part<HeldTools.SedgeModel>(game.Tools,"sedge"),"sod").gameObject.activeInHierarchy)
                throw new InvalidOperationException("The plug is missing from the glove");
            if(Only=="knotbloom-hay")
            {
                yield return PlantBed();
                yield break;
            }
            Save(flower?"knotbloom-carry":"pasture-carry");
            float cargo=game.Mass.CargoKg;
            if(!loaded.loose || loaded.reserveWh!=0) throw new InvalidOperationException("Sealed on lift");
            loaded.loose=false;
            if(!field.AcceptSedge(ref loaded,0) || loaded.reserveWh!=160) throw new InvalidOperationException("Initial cooling budget");
            field.TickCases(7*3600);
            field.RestoreDamage(field.CaptureDamage());
            if(!field.InHand(out loaded) || loaded.reserveWh!=20) throw new InvalidOperationException("Reserve after seven hours");
            field.TickCases(2700);
            if(!field.InHand(out loaded) || loaded.reserveWh!=5) throw new InvalidOperationException("Last quarter hour");
            field.TickCases(900);
            if(!field.InHand(out loaded) || loaded.reserveWh!=0) throw new InvalidOperationException("Empty reserve");
            var forced=loaded;
            forced.carrier=-1;
            forced.reserveWh=160;
            if(field.AcceptSedge(ref forced,0)) throw new InvalidOperationException("Opened a flat case");

            var park=loaded;
            park.carrier=CrewPlants.Change.Parked;
            park.spot=new KeeperCase.Spot {deck=0,point=new Perch {East=.5,Level=.13f,Pose=Quaternion.identity}};
            if(!field.AcceptSedge(ref park,0) || field.InHand(out _)) throw new InvalidOperationException("Case still in hand");
            field.RestoreDamage(field.CaptureDamage());
            var take=field.sedges[park.Donor];
            if(take.caseId!=packed.caseId || take.spot.Local.position!=park.spot.Local.position ||
                Mathf.Abs(game.Mass.CargoKg-cargo-KeeperCase.Kilograms)>.01f)
                throw new InvalidOperationException("Deck load changed on restore");
            field.TickCases(3600);
            if(field.sedges[take.Donor].reserveWh!=0) throw new InvalidOperationException("Unattended deck charged");
            var lead=new KeeperCase.Circuit();
            lead.Begin(3600);
            lead.Add(take);
            lead.Deliver(field,.02);
            take=field.sedges[take.Donor];
            if(take.reserveWh!=0 || take.suppliedW!=20 || !KeeperCase.Status(take).Contains("Need over 20 W"))
                throw new InvalidOperationException("Holding power alone cannot recover a flat case");
            lead.Begin(3600);
            lead.Add(take);
            double before=game.Power.Room;
            lead.Deliver(field,game.Power.Give(lead.DemandKWh));
            take=field.sedges[take.Donor];
            if(Math.Abs(game.Power.Room-before-.1)>1e-8 || take.reserveWh!=80)
                throw new InvalidOperationException("Deck debit or recovery");
            take.carrier=3;
            var rival=take;
            rival.carrier=0;
            if(!field.AcceptSedge(ref take,3) || field.AcceptSedge(ref rival,0))
                throw new InvalidOperationException("Case must have one keeper");
            var snapshot=field.CaptureDamage();
            if(!field.CarriedSedge(3,out _)) throw new InvalidOperationException("Saving stole the guest's case");
            field.RestoreDamage(snapshot);
            var recovered=field.sedges[packed.Donor];
            if(recovered.carrier!=CrewPlants.Change.Parked || recovered.spot.deck!=KeeperCase.Spot.Bed ||
                recovered.reserveWh!=80 || recovered.caseId!=packed.caseId || recovered.clipped!=packed.clipped || field.CarriedSedge(3,out _))
                throw new InvalidOperationException("Missing sealed guest case");
            game.Tools.Tick(1f/30);
            yield return Frames(5);
            var center=source+up*.13f;
            yield return Still("pasture-recovery",center+up*.51f-inv*Vector3.forward*.85f+inv*Vector3.right*.24f,center,up,43);
            recovered.carrier=0;
            if(!field.AcceptSedge(ref recovered,0) || !field.InHand(out _) || game.Mass.CargoKg!=cargo)
                throw new InvalidOperationException("Case recovery failed");
            var floor=Perch.Capture(game,game.transform.position+up*.13f,Quaternion.identity);
            var site=new HomeSite { Anchor=new HomeAnchor { World=floor.World, East=floor.East, North=floor.North, Level=floor.Level-.13f } };
            site.Parts.Add(HomeShape.Origin,new HomePart(HomeShape.Origin,HomeKind.Deck));
            recovered.spot=new KeeperCase.Spot {deck=KeeperCase.Spot.Home,point=floor};
            recovered.carrier=CrewPlants.Change.Parked;
            if(!field.AcceptSedge(ref recovered,0)) throw new InvalidOperationException("Floor rejected");
            var floorLead=field.FloorCases(site,3600);
            var load=new HomePower.Load {Air=.44,Lights=.015,Cases=floorLead.DemandKWh};
            site.Power.Step(3600,.455,0,load);
            floorLead.Deliver(field,site.Power.CaseKWh);
            if(Math.Abs(field.sedges[recovered.Donor].reserveWh-60)>1e-8) throw new InvalidOperationException("Case stole lamp power");
            floorLead=field.FloorCases(site,3600);
            site.Power.Book(.1);
            site.Power.Step(3600,.455,0,load);
            floorLead.Deliver(field,site.Power.CaseKWh);
            recovered=field.sedges[recovered.Donor];
            if(Math.Abs(recovered.reserveWh-140)>1e-8 || Math.Abs(site.Power.Used-1.01)>1e-8 || site.Power.Line>1e-8)
                throw new InvalidOperationException("Home line or reserve debit");
            recovered.carrier=0;
            if(!field.AcceptSedge(ref recovered,0)) throw new InvalidOperationException("Home pickup");
            yield return PlantBed();

            IEnumerator PlantBed()
            {
                FloraField.SedgePoint(lift.Bed,out double x,out double z);
                CrewPlants.Change set=default;
                for(int i=0;i<400;i++)
                {
                    double angle=i*2.4,r=1.8+i*.015;
                    if(field.AimSedge(x+r*Math.Cos(angle),z+r*Math.Sin(angle),out var target,out string hint) && target.suitable)
                    {
                        set=target;
                        Debug.Log("LOOK Pasture "+hint);
                        break;
                    }
                }
                if(set.kind==0) throw new InvalidOperationException("No suitable gap for sedge");
                field.MoveSedge(set);
                game.Tools.Tick(1f/30);
                yield return Frames(4);
                FloraField.SedgePoint(set.Bed,out double u,out double v);
                if(!field.AimSedge(u,v,out var press,out _) || press.carrier!=-2)
                    throw new InvalidOperationException("No soil to press");
                field.MoveSedge(press);
                field.RestoreDamage(field.CaptureDamage());
                if(field.InHand(out _) || !field.sedges.TryGetValue(packed.Donor,out var rooted) ||
                    rooted.clipped!=packed.clipped || rooted.Bed!=set.Bed || rooted.Bed==packed.Bed || !rooted.Rooted(rooted.time+FloraField.RootSeconds))
                    throw new InvalidOperationException("Plug failed to root at the second bank");
                if(flower)
                {
                    BinarySystem.Advance(FloraField.RootSeconds+1);
                    field.Refresh(false);
                    field.RegrowAtOnce();
                    rooted.carrier=0;
                    if(Only=="knotbloom-hay")
                    {
                        var heads=Knotbloom.Heads(Knotbloom.Form(rooted.Lineage));
                        var edge=inv*Vector3.ProjectOnPlane(heads[1].top,Vector3.up).normalized;
                        var aim=At(rooted.Bed)+up*(.095f*rooted.size);
                        var camera=aim+(up*.24f-Vector3.Cross(edge,up)*.39f)*rooted.size;
                        yield return Still("knotbloom-hay-before",camera,aim,up,38);
                        if(!field.Cut(rooted,out _)) throw new InvalidOperationException("No hay cut");
                        field.Refresh(false);
                        field.RegrowAtOnce();
                        yield return Still("knotbloom-hay-after",camera,aim,up,38);
                        game.enabled=true;
                        yield break;
                    }
                    if(!field.Cut(rooted,out var hay) || hay.Harvest!=Inventory.Tool.Hay || hay.clipped!=1f/3 ||
                        field.Cut(rooted,out _)) throw new InvalidOperationException("Knotbloom cut");
                    field.RestoreDamage(field.CaptureDamage());
                    var saved=field.sedges[packed.Donor];
                    if(!saved.bloom || saved.CutsThisSeason(hay.bitten)!=1 || saved.CutsThisSeason(hay.bitten+LifeClock.SeasonSeconds)!=0)
                        throw new InvalidOperationException("Knotbloom harvest history");
                    game.enabled=true;
                    yield break;
                }
                var bed=At(set.Bed);
                yield return Still("pasture-set",bed+up*.49f-ahead*.87f+side*.16f,bed+up*.19f,up,43);
                game.enabled=true;
            }
        }

        // The same by the keys of a player: quick taps, a hold, the choice of a bed,
        // and the oil by the ship, where nothing may happen.
        [LookView("pasture-hands")]
        static IEnumerator PastureHands(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            Helmet(false);
            var field=game.weather.GetComponent<FloraField>();
            game.Pack.Stow();
            game.enabled=true;
            var hud=Layer(false);
            hud.enabled=true;
            game.Settings.numbers=0;
            void Expect(bool good,string what)
            {
                if(!good) throw new InvalidOperationException("pasture hands: "+what+", prompt '"+game.Prompt+"', message '"+game.Message+"'");
                Debug.Log("LOOK pasture hands: "+what);
            }
            double East(Vector3 p) => game.Latitude*OceanWorld.Radius+(game.Rotation*p).x;
            double North(Vector3 p) => game.SurfaceAngle*OceanWorld.Radius+(game.Rotation*p).z;
            Vector3 At(double e,double n) => Place(e,n,OceanWorld.Height(e,n));
            Vector3 Bed((int,int,int) site) { FloraField.SedgePoint(site,out double e,out double n); return At(e,n); }
            var target=Vector3.zero;
            IEnumerator Look(int frames)
            {
                for(int i=0;i<frames;i++)
                {
                    var d=(target-game.eyes.transform.position).normalized;
                    Face(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,-Mathf.Asin(d.y)*Mathf.Rad2Deg);
                    yield return Frames(1);
                }
            }
            IEnumerator Taps(int count)
            {
                for(int i=0;i<count;i++) { Press(Key.E); yield return Look(1); Press(); yield return Look(3); }
            }
            CrewPlants.Change Find(Vector3 round,float near,float far,Func<CrewPlants.Change,bool> good)
            {
                for(int i=0;i<4000;i++)
                {
                    float angle=i*2.4f,r=Mathf.Lerp(near,far,i/4000f);
                    var p=round+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*r;
                    if(field.AimSedge(East(p),North(p),out var move,out _) && good(move)) return move;
                }
                throw new InvalidOperationException("pasture hands: nothing between "+near+" and "+far);
            }
            var away=Vector3.ProjectOnPlane(light,Vector3.up).normalized;
            var tuft=Find(new Vector3(14,0,4),0,14,m=>m.size>.8f && m.clipped>=1);
            target=Bed(tuft.Bed)+Vector3.up*.03f;
            Place(target-away*1.25f,0);
            yield return Look(60);
            Expect(game.Prompt.StartsWith("Hold E"),"the tuft says what E does");
            yield return Taps(20);
            Expect(field.sedges.Count==0 && !field.InHand(out _),"twenty quick taps in the meadow lift nothing");
            Press(Key.E);
            yield return Look(1);
            // Input is stepped by hand. One more step and the key is held, not new.
            InputSystem.Update();
            for(int i=0;i<600 && game.Uprooting<.5f;i++) yield return Look(1);
            Save("pasture-hands-1-lift");
            for(int i=0;i<600 && !field.InHand(out _);i++) yield return Look(1);
            yield return Look(40);
            Expect(field.InHand(out _) && field.sedges.Count==1,"a hold lifts one tuft and no more");
            Press();
            target+=away*3;
            yield return Look(40);
            Save("pasture-hands-2-carry");
            Expect(game.Prompt.Contains("Ribbon Sedge"),"the prompt names what is in hand");

            // Over the oil by the ship.
            var seep=game.Drill.Seep(0,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
            var vent=At(game.Latitude*OceanWorld.Radius+seep.x,game.SurfaceAngle*OceanWorld.Radius+seep.y);
            target=vent-new Vector3(1.2f,0,1.2f);
            Place(target-new Vector3(1,0,1),45);
            yield return Look(60);
            Expect(game.Prompt.Contains("oil"),"oil says that nothing grows there");
            Save("pasture-hands-3-oil");
            yield return Taps(20);
            Expect(field.InHand(out _) && field.sedges.Count==1,"twenty taps on the oil set nothing");

            // A bad bed warns once, a good one is ringed in green.
            var bad=Find(new Vector3(14,0,4),0,40,m=>!m.suitable);
            target=Bed(bad.Bed);
            Place(target-away*1.25f,0);
            yield return Look(60);
            Save("pasture-hands-4-wilts");
            Expect(game.Prompt.Contains("will wilt"),"the bad bed says so");
            yield return Taps(1);
            yield return Look(20);
            Expect(field.InHand(out _) && game.Message.Contains("will wilt"),"one tap on a bad bed only warns");
            var good=Find(new Vector3(14,0,4),0,20,m=>m.suitable && m.Bed!=tuft.Bed);
            target=Bed(good.Bed);
            Place(target-away*1.25f,0);
            yield return Look(60);
            Save("pasture-hands-5-place");
            Expect(game.Prompt.Contains("will root"),"the good bed says so");
            yield return Taps(20);
            yield return Look(30);
            Expect(!field.InHand(out _) && field.sedges.Count==1 && field.sedges[tuft.Donor].carrier==-2,"twenty taps set it, press it and stop");
            Save("pasture-hands-6-set");

            // The host answers a guest the same way, and an old save keeps what stands in oil.
            (int,int,int) oily=default;
            bool found=false;
            const double step=FloraField.GrassSide/(double)FloraField.GrassRows;
            int row=(int)Math.Floor(North(vent)/step),col=(int)Math.Floor(East(vent)/step);
            int cx=(int)Math.Floor(col/(double)FloraField.GrassRows),cz=(int)Math.Floor(row/(double)FloraField.GrassRows);
            for(int a=0;a<FloraField.GrassRows*FloraField.GrassRows && !found;a++)
            {
                FloraField.SedgePoint((cx,cz,a),out double e,out double n);
                if(found=game.Drill.Barren(0,e,n)) oily=(cx,cz,a);
            }
            Expect(found,"a root of the lattice lies in the oil");
            var guest=tuft;
            guest.carrier=3;
            guest.time=game.EcologyTime;
            (guest.x,guest.z,guest.site)=oily;
            (guest.bedX,guest.bedZ,guest.bedSite)=oily;
            var asked=guest;
            Expect(!field.AcceptSedge(ref asked,3),"the host refuses a guest who lifts from oil");
            guest.carrier=-2;
            field.PutSedge(guest);
            var saved=field.CaptureDamage();
            field.RestoreDamage(saved);
            Expect(field.sedges.Count==2 && field.sedges[oily].carrier==-2 && field.sedgeBeds.ContainsKey(oily),"a save keeps sedge that stands in oil");
            field.RestoreDamage(null);
            hud.enabled=false;
        }

        // The first evening of a farm on Vesper from the eyes of the one who planted:
        // the tuft and the herd, a visitor on its way, the bite, the short blades.
        // PastureChecks.cs knows the places. Take the first with the sun behind him.
        [LookView("pasture-bite")]
        static IEnumerator PastureBite(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            game.Pack.Stow();
            RunChecks.Planting t=null;
            bool lit=false;
            // An open seat fourteen metres off, with no rock and few plants before it.
            bool Seat(Vector2 sun)
            {
                float best=-1;
                var from=t.away;
                for(int k=0;k<40;k++)
                {
                    float a=k*Mathf.PI/20;
                    var way=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                    if(Vector2.Dot(way,t.away)<.2f || !OceanWorld.TryFloor(t.east+way.x*14,t.north+way.y*14,out float y) || y<1) continue;
                    bool open=true;
                    for(float d=0;d<=15 && open;d+=1) open=!OceanWorld.OverlapsRock(t.east+way.x*d,t.north+way.y*d,1.2f);
                    if(!open) continue;
                    var eye=t.At(t.east+way.x*14,t.north+way.y*14,1.05f);
                    var to=t.At(t.east,t.north,.7f)-eye;
                    float score=Vector2.Dot(way,sun)+1.2f-(t.plants.Identify(new Ray(eye,to.normalized),to.magnitude-1,out _,out _,out _)?.9f:0);
                    if(score>best) (best,from)=(score,way);
                }
                (t.feetEast,t.feetNorth)=(t.east+from.x*14,t.north+from.y*14);
                return best>.9f;
            }
            foreach(int seed in new[]{741,722,701,703,742,740,720,700})
            {
                foreach(var step in RunChecks.Plant(game,seed,15,true,x=>t=x)) yield return step;
                if(t.fault!=null) continue;
                var sun=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
                float behind=Vector2.Dot(new Vector2(sun.x,sun.z).normalized,t.away);
                Debug.Log(FormattableString.Invariant($"LOOK pasture-bite seed {seed}: sun {Mathf.Asin(sun.y)*Mathf.Rad2Deg:F0} high, {behind:F2} behind him"));
                if(lit=behind>-.3f && Seat(new Vector2(sun.x,sun.z).normalized)) break;
            }
            if(!lit) throw new InvalidOperationException("No herd in good light");
            var suit=game.GetComponentsInChildren<Renderer>();
            var shown=Array.FindAll(suit,r=>r.enabled);
            foreach(var part in shown) part.enabled=false;
            IEnumerator Take(string label,double e,double n,float tall,Vector3 target,float fov)
            {
                for(int i=0;i<45 || ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1/4000d);
                    game.weather.Simulate(game,1f/4000);
                    var eye=t.At(e,n,tall);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    game.eyes.fieldOfView=fov;
                    t.plants.Refresh(false);
                    game.Fauna.Tick(1f/4000);
                    yield return Frames(1);
                }
                Save(label);
                Debug.Log(FormattableString.Invariant($"LOOK {label} after {t.Since:F0} s, blades {t.Blades:F2}, {t.Herd()}"));
            }
            Vector3 Tuft(float up) => t.At(t.east,t.north,up);
            yield return Take("pasture-bite-1",t.east+t.away.x*2.6,t.north+t.away.y*2.6,1.65f,t.At(t.east-t.away.x*5,t.north-t.away.y*5,.5f),58);
            int tick=0;
            IEnumerator Until(Func<bool> so,float limit)
            {
                for(double end=t.Since+limit;!so() && t.Since<end;tick++) { t.Live(true,tick); if(tick%60==0) yield return Frames(1); }
                if(!so()) throw new InvalidOperationException("Nobody came: "+t.Herd());
            }
            yield return Until(()=>t.Nearest(out _)<7,300);
            t.Nearest(out int who);
            yield return Take("pasture-bite-2",t.feetEast,t.feetNorth,1.05f,Vector3.Lerp(Tuft(.6f),game.Fauna[who].Position,.5f),38);
            yield return Until(()=>t.Plug.clipped<.8f && t.Nearest(out int eats)<3 && game.Fauna[eats].Gaze.Bow>.95f,120);
            t.Nearest(out who);
            yield return Take("pasture-bite-3",t.feetEast,t.feetNorth,1.05f,Vector3.Lerp(Tuft(.5f),game.Fauna[who].Position+Vector3.up*.7f,.5f),18);
            yield return Until(()=>t.Plug.clipped<.35f,60);
            double full=t.Since;
            yield return Until(()=>t.Since>full+20,40);
            yield return Take("pasture-bite-4",t.east+t.away.x*1.3,t.north+t.away.y*1.3,1.05f,Tuft(.12f),50);
            foreach(var part in shown) if(part) part.enabled=true;
            t.plants.ClearHistory();
            game.enabled=true;
        }
    }
}
