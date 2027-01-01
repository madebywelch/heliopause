#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class RunChecks
    {
        [EcologyCheck]
        static void SurfaceStream(Expedition e)
        {
            int origin=OceanWorld.World;
            try
            {
                CheckGroundObserver(e);
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    CheckApproach(e);
                }
            }
            finally
            {
                OceanWorld.World=origin;
                e.Local.Park(LandingSite.Current);
                e.StopTurn(LandingSite.Current.Pose);
            }
        }

        static bool StreamedFloor(Vector3 point)
        {
            var hits=Physics.RaycastAll(point+5*Vector3.up,Vector3.down,10);
            foreach(var hit in hits)
            {
                if(hit.collider is not MeshCollider tile || tile.name!="Ocean island" ||
                    Mathf.Abs(hit.point.y-point.y)>.015f) continue;
                var surface=tile.GetComponent<MeshRenderer>();
                if(surface && surface.enabled && surface.sharedMaterial && surface.sharedMaterial.shader.isSupported &&
                    tile.sharedMesh==tile.GetComponent<MeshFilter>().sharedMesh) return true;
            }
            Debug.Log($"Expected terrain at {point:F4}, contacts {hits.Length}");
            foreach(var hit in hits)
            {
                var c=hit.collider;
                var filter=c.GetComponent<MeshFilter>();
                var renderer=c.GetComponent<MeshRenderer>();
                Debug.Log($"{c.name} hit {hit.point:F4}, rendered {renderer && renderer.enabled}, " +
                    $"same surface {filter && c is MeshCollider tile && filter.sharedMesh==tile.sharedMesh}");
            }
            return false;
        }

        static void CheckGroundObserver(Expedition e)
        {
            int origin=OceanWorld.World;
            var motor=e.GetComponent<CharacterController>();
            e.StopTurn(Quaternion.identity);
            e.EcologyStation(Expedition.Station.Walking);
            motor.enabled=false;
            void Walk(int world,int east,int north,params int[] samples)
            {
                OceanWorld.World=world;
                Check(OceanWorld.TryLand(east,north,out float deck,out _),$"{e.Route.Origin} land at ({east}, {north})");
                e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck,Vector3.zero);
                foreach(int x in samples)
                {
                    OceanWorld.TryLand(east+x,north,out float current,out _);
                    float y=current-deck+LandingGear.Feet[0].y;
                    e.transform.position=x>0 ? new Vector3(x,y,0) : Vector3.zero;
                    for(int frame=0;frame<(x==0?25:7);frame++) e.weather.Simulate(e,1f/60);
                    Physics.SyncTransforms();
                    Check(Mathf.Abs(e.weather.GroundObserver.x-x)<.2f &&
                        OceanWorld.TryFloor(east+x,north,out float floor) && Mathf.Abs(floor-y-deck)<.002f &&
                        OceanWorld.TryFloor(east,north,out float parked) && Mathf.Abs(parked-deck-LandingGear.Feet[0].y)<.002f &&
                        StreamedFloor(new(x,y,0)) && StreamedFloor(new(0,LandingGear.Feet[0].y,0)),
                        $"{e.Route.Origin} ground and collision under observer at {x} m and parked hull");
                }
            }
            try
            {
                foreach(int world in new[]{0,1})
                {
                    // Both ends of the walk must be on land in this world's terrain.
                    const int distance=560;
                    int north=5248;
                    for(;north<65000;north+=128)
                        if(OceanWorld.TryLand(world,0,north,out _,out _) &&
                            OceanWorld.TryLand(world,distance,north,out _,out _)) break;
                    Check(north<65000,$"world {world} has dry ground at both ends of a {distance} m walk");
                    Walk(world,0,north,0,distance,0);
                }
                // Cross a recycled collider slot at 486 m, then double back.
                Walk(1,-4032,-122816,0,6,130,252,302,330,428,486,525,392,130,18,330,525);
            }
            finally
            {
                OceanWorld.World=origin;
                e.EcologyStation(Expedition.Station.Helm);
            }
        }

        static void CheckApproach(Expedition e)
        {
            e.StopTurn(Quaternion.identity);
            // Reuse the same streaming slots for a wet approach and a dry one.
            // The predicted contact must survive the switch to visible tiles.
            bool dry=OceanWorld.World==1;
            const int east=0;
            int north=dry?8016:1000;
            float height=OceanWorld.Height(east,north);
            var plants=e.weather.GetComponent<FloraField>();
            int peak=0;
            for(int altitude=3000;altitude>=300;altitude-=15)
            {
                e.Local.ManualEntry(0,north/OceanWorld.Radius,altitude,Vector3.down*900);
                e.weather.Simulate(e,1f/60);
                plants.Refresh(altitude==420);
                peak=Math.Max(peak,plants.GrownPatches);
                if(dry && altitude==420)
                    Check(plants.Count(0)==0,$"descending over Ochre shows {plants.Count(0)} Vesper trees at 420 m");
                if(altitude>2100 || altitude%150!=0) continue;
                if(!OceanWorld.TryFloor(east,north,out float bed) || Mathf.Abs(bed-height)>.001f)
                    throw new InvalidOperationException($"{e.Route.Origin} lost approach floor at altitude {altitude}: expected {height}, got {bed}");
                if(!dry || altitude>=OceanWorld.LocalRange) continue;
                Physics.SyncTransforms();
                if(!OceanWorld.TryLand(5,north+1,out float deck,out _))
                    throw new InvalidOperationException($"Missing dry landing site on Ochre at (5, {north+1})");
                if(!StreamedFloor(new(5,deck+LandingGear.Feet[0].y-altitude,1)))
                    throw new InvalidOperationException($"Ochre approach mesh and collider diverged at altitude {altitude}, " +
                        $"pose {e.Rotation.eulerAngles} at {e.Local.Position:F3}, observer {e.weather.GroundObserver}");
            }
            Check(peak<=32,$"{e.Route.Origin} terrain stream grew at most {peak} vegetation patches per update");
            Check(dry?height>0:height<0,$"{e.Route.Origin} keeps the {(dry?"landing site":"seabed")} at {height:F2} m throughout a 900 m/s approach");
        }

        [EcologyCheck]
        static IEnumerator LandingFlora(Expedition e)
        {
            var plants=e.weather.GetComponent<FloraField>();
            e.Local.Park(LandingSite.Current);
            e.StopTurn(LandingSite.Current.Pose);
            for(int i=0;i<60;i++)
            {
                e.weather.Simulate(e,Step);
                plants.Refresh(false);
            }
            yield return new WaitForSeconds(1);
            for(int i=0;i<4;i++) Check(plants.Count(i)>0,$"flora group {i} has {plants.Count(i)} live instances");
            plants.Refresh(true);
            Check(plants.Crossing(3)>0 && plants.GrownPatches<=24,
                $"grass blends across detail levels at {plants.Crossing(3)} roots while settled growth stays within budget");
            int colonies=plants.Population(4);
            Check(colonies>0,$"{colonies} fungal colonies grow in the loaded terrain");
            // Sample actual fissures instead of depending on a particular
            // island. Varying available moisture must affect colony size.
            int caps=0;
            var home=LandingSite.Current;
            for(int i=-48;i<=48 && caps!=14;i++)
            for(int j=-48;j<=48;j++)
            {
                double east=home.East+4*i,north=home.North+4*j;
                if(!OceanWorld.TryLand(east,north,out float deck,out var normal)) continue;
                int size=Habitat.Sample(east,north,deck+LandingGear.Feet[0].y,normal).ColonySize;
                if(size>0) caps|=1<<size;
            }
            Check(caps==14,$"streamed terrain supports solitary, paired and clustered fungi, size mask {caps}");
            var trunks=Object.FindObjectsByType<FloraTrunk>();
            Array.Sort(trunks,(a,b)=>a.transform.position.sqrMagnitude.CompareTo(b.transform.position.sqrMagnitude));
            Check(trunks.Length>1 && Array.TrueForAll(trunks,t=>t.GetComponent<MeshCollider>() &&
                !LandingSite.Clear(home.East+t.transform.localPosition.x,home.North+t.transform.localPosition.z,4.7f)),
                $"{trunks.Length} solid trunks clear of the landing and takeoff corridor");
            Check(Array.TrueForAll(trunks,t=>{
                var site=plants.At(t);
                return site.Suitable(0) && site.Grass>.52f && site.Rock<.65f && site.Soil>.36f && site.Up>.92f;
            }),"every solid trunk grows on sheltered, grassy soil above the waterline");
            // A small patch of turf on top of a narrow rock cannot carry a
            // mature root system. Check ground support out to the drip line.
            foreach(var tree in trunks)
            {
                var root=tree.transform.localPosition;
                float ground=plants.At(tree).Elevation;
                float radius=Mathf.Clamp(3.4f*tree.transform.localScale.x,2.8f,4);
                for(int i=0;i<8;i++)
                {
                    double angle=i*Math.PI/4;
                    double east=e.Local.Latitude*OceanWorld.Radius+root.x+radius*Math.Cos(angle);
                    double north=e.Local.Longitude*OceanWorld.Radius+root.z+radius*Math.Sin(angle);
                    if(!OceanWorld.TryFloor(east,north,out float bed) || Mathf.Abs(ground-bed)>.28f*radius+.002f)
                        throw new InvalidOperationException($"Unsupported roots near ({east:F2},{north:F2}) at {ground:F2} m above bed {bed:F2} m");
                }
            }
            Debug.Log($"PASS {trunks.Length} root zones have ground support in all eight directions");
            Check(Habitat.Sample(home.East,home.North,OceanWorld.Height(home.East,home.North),home.Normal).Grass>.19f,
                "the starting site is on natural turf");
            Check(Array.TrueForAll(trunks,t=>{
                var family=plants.Lineage(t);
                var expected=FloraLineage.For(OceanWorld.World,0,family.Variant,family.Population);
                return family.Species==0 && family.ParentSeed==expected.ParentSeed &&
                    family.VarietySeed==expected.VarietySeed && family.Seed==expected.Seed;
            }),"every solid tree resolves to its local population and parent variety");
            var solids=new System.Collections.Generic.List<FloraField.StandingTrunk>();
            var nearest=trunks[0].transform.localPosition;
            double rootE=home.East+nearest.x,rootN=home.North+nearest.z;
            bool NoRock(int world,double x,double z,float radius) => false;
            FloraField.SolidTrunks(home.World,rootE,rootN,.1f,e.Flora,NoRock,solids);
            Check(solids.Count==1 && Math.Abs(solids[0].East-rootE)<.01 && Math.Abs(solids[0].North-rootN)<.01 &&
                solids[0].Radius>0 && solids[0].Bottom<solids[0].Root && solids[0].Top>solids[0].Root,
                $"listener sees the solid trunk at {rootE:F2}, {rootN:F2} without streamed terrain");
            FloraField.SolidTrunks(home.World,home.East,home.North,2,e.Flora,NoRock,solids);
            Check(solids.Count==0,"listener leaves the landing patch clear");
            int fallen=plants.Felled;
            var sites=Shader.GetGlobalTexture("_TreeSites") as Texture2D;
            Check(sites && sites.format==TextureFormat.R8 && sites.isReadable,"orbital canopy publishes individual tree sites");
            var prior=sites.GetPixelData<byte>(0).ToArray();
            trunks[0].Strike(Vector3.right,1);
            Check(plants.Felled==fallen,"gentle contact leaves a tree rooted");
            var trunk=trunks[0].transform;
            var stemShape=trunks[0].GetComponent<MeshCollider>();
            var upright=trunk.localRotation;
            var outward=Vector3.ProjectOnPlane(trunk.position,trunk.parent.up).normalized;
            trunks[0].Strike(-outward,9);
            Check(plants.Felled==fallen+1,"heavy contact fells the struck tree");
            FloraField.SolidTrunks(home.World,rootE,rootN,.1f,e.Flora,NoRock,solids);
            Check(solids.Count==1 && solids[0].Top>solids[0].Root &&
                solids[0].Top-solids[0].Root<1.5f*trunk.localScale.y,
                "listener keeps only the rooted stump in placement checks");
            plants.Refresh(true);
            int removed=0;
            var current=sites.GetPixelData<byte>(0);
            for(int i=0;i<prior.Length;i++) if(prior[i]>=2 && current[i]==1) removed++;
            Check(removed==1,$"felling one trunk removes {removed} matching tree from distant canopy");
            yield return new WaitForSeconds(.15f);
            plants.Refresh(true);
            float tilt=Quaternion.Angle(upright,trunk.localRotation);
            Check(tilt is >1 and <55 && !stemShape.enabled,$"tree is falling through {tilt:F1} degrees before making ground contact");
            yield return new WaitForSeconds(4.5f);
            plants.Refresh(true);
            var resting=trunk.localRotation;
            var basePoint=trunk.localPosition;
            float gap=float.PositiveInfinity;
            foreach(var v in stemShape.sharedMesh.vertices)
            {
                var q=trunk.parent.InverseTransformPoint(trunk.TransformPoint(v));
                if(OceanWorld.TryFloor(home.East+q.x,home.North+q.z,out float floor))
                    gap=Mathf.Min(gap,q.y+e.Local.Position.y-floor);
            }
            Check(stemShape.enabled && Quaternion.Angle(upright,resting)>35 && gap is >-.25f and <.2f,
                $"fallen trunk is solid and rests on the slope, minimum gap {gap:F3} m");
            plants.Refresh(true);
            Check(Vector3.Distance(trunk.localPosition,basePoint)<.001f && Quaternion.Angle(trunk.localRotation,resting)<.1f,
                "refreshing the landing area preserves the settled trunk");
            var stem=trunks[1];
            stem.Strike(stem.transform.parent.up,.10f);
            yield return new WaitForSeconds(.30f);
            double begin=Time.timeAsDouble;
            do
            {
                stem.Strike(stem.transform.parent.up,.10f);
                if(Time.timeAsDouble-begin<.38 && plants.Felled!=fallen+1)
                    throw new Exception("Separated contacts counted as continuous load");
                yield return null;
            } while(Time.timeAsDouble-begin<.75);
            Check(plants.Felled==fallen+2,"trunk buckles under sustained vertical landing load");
            e.Local.Park(home);
            e.StopTurn(home.Pose);
        }

        [EcologyCheck]
        static void TreePassage(Expedition e)
        {
            // LandingFlora fells both trees at the startup clearing.
            try
            {
                LandingSite.Find(1);
                CheckTreePassage(e);
            }
            finally
            {
                e.Local.Park(LandingSite.Find(SessionSeed));
                e.StopTurn(LandingSite.Current.Pose);
            }
        }

        static void CheckTreePassage(Expedition e)
        {
            e.StopTurn(Quaternion.identity);
            AtLandingSite(e,4);
            var flora=e.weather.GetComponent<FloraField>();
            for(int i=0;i<55;i++)
            {
                e.weather.Simulate(e,1f/60);
                flora.Refresh(false);
            }
            flora.Refresh(true);
            var trees=Array.FindAll(Object.FindObjectsByType<FloraTrunk>(),t=>t.GetComponent<MeshCollider>().enabled);
            Check(trees.Length>=2,"two generated standing trees available for collision sweeps");
            var sweep=new HullSweep();
            // Use real generated trunks and a fixed approach path. A second
            // obstacle checks that felling the tree cannot skip a rock behind it.
            var rock=GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.GetComponent<BoxCollider>().enabled=false;
            rock.GetComponent<Renderer>().enabled=false;
            rock.AddComponent<MeshCollider>().sharedMesh=rock.GetComponent<MeshFilter>().sharedMesh;
            // KestrelHull places the forward section just above the keel.
            var bow=HullSweep.Hull[0];
            rock.transform.position=new(0,bow.center.y,bow.max.z+2.85f);
            rock.transform.localScale=Vector3.one*.2f;
            rock.SetActive(false);
            try
            {
                foreach(var tree in trees) tree.GetComponent<MeshCollider>().enabled=false;
                for(int i=0;i<2;i++)
                {
                    var tree=trees[i];
                    var shape=tree.GetComponent<MeshCollider>();
                    int count=flora.Felled;
                    tree.transform.SetPositionAndRotation(new(0,-1,bow.max.z+1.3f),Quaternion.identity);
                    shape.enabled=true;
                    rock.SetActive(i==1);
                    Physics.SyncTransforms();
                    AtLandingSite(e,4);
                    var motion=Vector3.forward*4;
                    var speed=Vector3.forward;
                    sweep.Resolve(e,Quaternion.identity,ref speed,ref motion,4);
                    Check(shape.enabled && flora.Felled==count && motion.z<2.5f && e.damage.Integrity==100,
                        $"a gentle bow contact stops against a standing trunk at {motion}");
                    motion=Vector3.forward*4;
                    speed=Vector3.forward*20;
                    sweep.Resolve(e,Quaternion.identity,ref speed,ref motion,.2f);
                    Check(!shape.enabled && flora.Felled==count+1 && e.damage.Integrity is >0 and <100,
                        $"a 20 m/s strike fells one tree and leaves {e.damage.Integrity:F1}% hull integrity");
                    if(i==0)
                        Check(motion.z is >3.3f and <=4.001f && speed.z is >15 and <20,
                            $"breaking through the trunk retains {speed.z:F1} m/s across {motion.z:F2} m");
                    else
                        Check(motion.z is >1.7f and <2.86f,$"rock behind the tree arrests the bow after {motion.z:F2} m");
                    e.damage.Service();
                }
            }
            finally
            {
                rock.SetActive(false);
                Object.Destroy(rock);
                for(int i=2;i<trees.Length;i++) trees[i].GetComponent<MeshCollider>().enabled=true;
                flora.Refresh(true);
                Physics.SyncTransforms();
            }
        }

        static void LandAt(Expedition e,uint seed)
        {
            LandingSite.Find(seed);
            e.StopTurn(LandingSite.Current.Pose);
            AtLandingSite(e,0);
            for(int i=0;i<55;i++) e.weather.Simulate(e,1f/60);
            for(int i=0;i<30;i++) e.Fauna.Tick(1f/60,false);
        }

        // The detector reaches at least 200 m. The herd of the first landing can stand
        // farther off, so go to the next one that has some of a herd closer by.
        static void LandBesideHerd(Expedition e)
        {
            int Within(float range)
            {
                int n=0;
                for(int i=0;i<e.Fauna.Count;i++) if(e.Fauna[i].Position.magnitude<range) n++;
                return n;
            }
            uint seed=SessionSeed;
            while(Within(150)<2 && seed<SessionSeed+40) LandAt(e,++seed);
            Check(Within(150)>1,$"landing {seed} has a herd in reach of the detector");
        }

        [EcologyCheck]
        static void AnimalStrike(Expedition e)
        {
            var ledger=LifeLedger.Save();
            // Use a fresh population per pass. Earlier collision checks must
            // not remove the specimen being tracked across the swept path.
            var plants=e.weather.GetComponent<FloraField>();
            LandAt(e,SessionSeed);
            LandBesideHerd(e);
            var site=LandingSite.Current;
            try
            {
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,0);
                for(int i=0;i<36;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    plants.Refresh(false);
                }
                Physics.SyncTransforms();
                foreach(bool high in new[]{true,false})
                {
                    using var field=new FaunaField(e);
                    float deck=site.Deck+(high?12:0);
                    e.Local.ManualEntry(site.Latitude,site.Longitude,deck,Vector3.zero);
                    e.weather.Simulate(e,1f/60);
                    plants.Refresh(false);
                    Physics.SyncTransforms();
                    for(int i=0;i<30;i++) field.Tick(1f/60,false);
                    var sensor=field.Detector;
                    sensor.Enabled=true;
                    void Scan()
                    {
                        for(int i=0;i<80;i++) sensor.Tick(e,field,1f/30);
                    }
                    Scan();
                    // Terrain can hide the nearest animal from the low pass.
                    int target=-1;
                    for(int i=0;i<sensor.Count;i++)
                    {
                        if(sensor[i].Marine) continue;
                        int j=Find(field,sensor[i].Id);
                        if(j>=0 && (target<0 || field[j].Position.sqrMagnitude<field[target].Position.sqrMagnitude)) target=j;
                    }
                    Check(target>=0,$"a live herd target among {sensor.Count} fixes at {deck-site.Deck:F0} m");
                    var animal=field[target];
                    var course=new Vector3((float)(animal.East-site.East),0,(float)(animal.North-site.North)).normalized;
                    bool Tracked()
                    {
                        for(int i=0;i<sensor.Count;i++) if(!sensor[i].Marine && sensor[i].Id==animal.Id) return true;
                        return false;
                    }
                    bool Alive()
                    {
                        for(int i=0;i<field.Count;i++) if(field[i].Id==animal.Id) return !field[i].Dead;
                        return false;
                    }
                    Check(Tracked() && animal.Position.magnitude>9 && !animal.Dead,
                        $"radar sees {animal.Name} {animal.Id} at {animal.Position} among {sensor.Count} fixes before a pass at {deck-site.Deck:F0} m");
                    double beyondEast=animal.East+10*course.x,beyondNorth=animal.North+10*course.z;
                    var travel=new Vector3((float)(beyondEast-site.East),0,(float)(beyondNorth-site.North));
                    e.Local.ManualEntry(beyondEast/OceanWorld.Radius,beyondNorth/OceanWorld.Radius,deck,travel/.1f);
                    field.Tick(.1f,false);
                    if(high)
                    {
                        Check(field.DeathCount==0 && field.CarcassCount==0 && Alive(),"high overflight spares the herd");
                        continue;
                    }
                    int index=0;
                    while(index<field.CarcassCount && field.Carcass(index).Id!=animal.Id) index++;
                    Check(index<field.CarcassCount && field.DeathCount>0 && !Alive() && !Tracked(),
                        "swept hull impact removes only a struck animal from the live herd and detector");
                    var body=field.Carcass(index);
                    Check(body.Dead && body.Impact.sqrMagnitude>0 && body.DeathTime>=0,
                        $"physical strike leaves the same {animal.Name} with a {body.Impact.magnitude:F2} m/s impulse");
                    e.Local.ManualEntry(beyondEast/OceanWorld.Radius,beyondNorth/OceanWorld.Radius,deck,Vector3.zero);
                    for(int i=0;i<36;i++) field.Tick(.1f,false);
                    Scan();
                    Check(!Alive() && !Tracked() && field.Carcass(index).DeathTime>=3,
                        "subsequent sweeps exclude the settled body");
                    AtLandingSite(e,500);
                    field.Tick(.1f,false);
                    AtLandingSite(e,0);
                    for(int i=0;i<30;i++) field.Tick(1f/60,false);
                    Check(!Alive() && field.Count>0,"streaming the herd back in does not resurrect the animal");
                }
            }
            finally
            {
                LifeLedger.Load(ledger);
                LandingSite.Find(SessionSeed);
                e.Local.Park(LandingSite.Current);
                e.StopTurn(LandingSite.Current.Pose);
            }
        }
    }
}
#endif
