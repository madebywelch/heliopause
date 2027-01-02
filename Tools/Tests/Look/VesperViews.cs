using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The first landing on Vesper, its woods and the wind in them.
    public static partial class LookViews
    {
        [LookView("vesper-water")]
        static IEnumerator VesperWater(Vector3 spot,Vector3 light) => BayViews(true);

        [LookView("vesper-bay")]
        static IEnumerator VesperBay(Vector3 spot,Vector3 light) => BayViews(false);

        static IEnumerator BayViews(bool water)
        {
            if(Only is not ("vesper-bay" or "vesper-water")) Call(game,"MoveSite",LandingSite.First);
            var site=LandingSite.Current;
            Debug.Log($"LOOK Vesper bay revision {ReliefMap.Revision}, {game.Hull} at {site.East},{site.North}");
            if(ReliefMap.Revision!=3 || game.Hull!=ShipType.Swift || !site.Valid || site.World!=0 ||
                site.East!=-49972 || site.North!=37708)
                throw new InvalidOperationException("Expected Swift in the western bay on terrain 3");
            if(water)
            {
                var low=FlightSettings.Parse(game.Settings.Write());
                low.Choose("Low");
                low.Revision++;
                game.Settings=low;
                PictureOptions.Forced=true;
                yield return Frames(4);
                PictureOptions.Forced=false;
            }
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Call(game,"RequestHatch",true);
            yield return Frames(120);
            Helmet(false);
            game.enabled=false;
            game.weather.GetComponent<FloraField>().Refresh(true);

            // hp-cz9fu bearings are clockwise from north. The threshold is in
            // hull space, the walk follows the contact mesh, the pass uses sea level.
            var inverse=Quaternion.Inverse(game.Rotation);
            Vector3 Walk(float x,float z)
            {
                double east=site.East+x,north=site.North+z;
                if(!OceanWorld.TryLand(east,north,out float deck,out _))
                    throw new InvalidOperationException($"Missing ground at {east},{north}");
                return Place(east,north,deck+LandingGear.Feet[0].y+1.65f);
            }
            if(water)
            {
                Vector3 Point(float x,float y,float z) => Place(site.East+x,site.North+z,y);
                var up=inverse*Vector3.up;
                yield return Still("bay-water",Point(63,14.25f,44),Point(94,15,102),up,56);
                yield return Still("bay-lip",Point(87,21.8f,109),Point(96,16,101),up,64);
                yield return Still("bay-river",Point(326,116,-65),Point(120,13,57),up,48);
                game.enabled=true;
                yield break;
            }
            IEnumerator View(string name,Vector3 eye,float bearing,float down,float fov)
            {
                var forward=inverse*(Quaternion.Euler(down,bearing,0)*Vector3.forward);
                return Still("bay-"+name,eye,eye+forward,inverse*Vector3.up,fov);
            }
            yield return View("door",new Vector3(1.83f,1.65f,-3.32f),55,8,62);
            yield return View("iron",Walk(12,14),25,7,57);
            yield return View("building",Walk(24,-10),330,9,65);
            yield return View("pond",Walk(62,40),25,6,58);

            // Stream the bay along Swift's approach. Keep the lens just ahead
            // of the bow so the pass uses the same unobstructed sightline.
            Call(game,"SetStation",Expedition.Station.Helm);
            var course=Quaternion.Euler(0,300,0);
            game.StopTurn(course);
            var forward=course*Vector3.forward;
            var camera=game.eyes;
            var home=(camera.transform.localPosition,camera.transform.localRotation,camera.fieldOfView);
            const float bow=12;
            camera.transform.SetPositionAndRotation(Vector3.forward*bow,Quaternion.Euler(13,0,0));
            camera.fieldOfView=48;
            for(int frame=-180;frame<=0;frame++)
            {
                var offset=forward*(frame*.5f-bow);
                game.Local.ManualEntry((site.East+495+offset.x)/OceanWorld.Radius,
                    (site.North-215+offset.z)/OceanWorld.Radius,60,forward*30);
                game.weather.Simulate(game,1f/60);
                yield return Frames(1);
            }
            Save("bay-pass");
            (camera.transform.localPosition,camera.transform.localRotation,camera.fieldOfView)=home;
            game.enabled=true;
        }

        // Draw a landing once on the shipped map. Keep the camera over
        // that same patch even if a later survey chooses another landing.
        [LookView("vesper-beds")]
        static IEnumerator VesperBeds(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            game.SelectTerrain(2);
            Call(game,"MoveSite",198210u);
            double east=LandingSite.Current.East,north=LandingSite.Current.North;
            var plants=game.weather.GetComponent<FloraField>();
            foreach(int revision in new[]{2,4})
            {
                game.SelectTerrain(revision);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                for(int i=0;i<120;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);
                float high=float.MinValue,low=float.MaxValue;
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<4096;i++)
                {
                    float h=ReliefMap.Sample(east+4*(i%64-32),north+4*(i/64-32),4).height;
                    high=Mathf.Max(high,h);
                    low=Mathf.Min(low,h);
                }
                watch.Stop();
                Debug.Log($"LOOK beds {revision} at {east},{north} range {low:F2} to {high:F2} m, 4096 single samples {watch.Elapsed.TotalMilliseconds:F2} ms");
                var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                float y=OceanWorld.Height(east,north);
                yield return Still($"beds-{revision}",Place(east-30,north-72,y+39),
                    Place(east+24,north+105,y+4),up,54);
            }
            game.enabled=true;
        }

        // Groundcover at eye height around three varied landings of the new Vesper.
        [LookView("vesper-mats")]
        static IEnumerator VesperMats(Vector3 spot,Vector3 light)
        {
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            Helmet(false);
            game.enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            try
            {
                Environment.SetEnvironmentVariable(flag,"1");
                game.SelectTerrain(4);
                for(uint seed=1;seed<=3;seed++)
                {
                    Call(game,"MoveSite",seed);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    for(int i=0;i<60;i++)
                    {
                        game.weather.Simulate(game,1f/60);
                        plants.Refresh(false);
                        yield return Frames(1);
                    }
                    plants.Refresh(true);
                    var site=LandingSite.Current;
                    Debug.Log($"LOOK mats seed {seed} at {site.East},{site.North} groundcover {plants.Population(2)} standing, {plants.Count(2)} drawn");
                    var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                    for(int k=0;k<2;k++)
                    {
                        float a=(60+180*k)*Mathf.Deg2Rad;
                        double e=site.East+22*Math.Sin(a),n=site.North+22*Math.Cos(a);
                        double te=e+14*Math.Sin(a),tn=n+14*Math.Cos(a);
                        yield return Still($"mats-{seed}-{k}",Place(e,n,OceanWorld.Height(e,n)+1.7f),
                            Place(te,tn,OceanWorld.Height(te,tn)+.5f),up,62);
                    }
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(flag,previous);
                game.enabled=true;
            }
        }

        [LookView("vesper-landings")]
        static IEnumerator VesperLandings(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            var move=typeof(Expedition).GetMethod("MoveSite",Instance);
            var plants=game.weather.GetComponent<FloraField>();
            for(uint seed=1;seed<=20;seed++)
            {
                move.Invoke(game,new object[]{seed});
                var site=LandingSite.Current;
                float y=OceanWorld.Height(site.East,site.North);
                if(!site.Valid || y<=0 || site.Normal.y<.94f)
                    throw new InvalidOperationException($"Unsafe landing for seed {seed}");
                var inverse=Quaternion.Inverse(game.Rotation);
                var home=Place(site.East,site.North,site.Deck);
                for(int frame=0;frame<100;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);
                Debug.Log($"LOOK Vesper {ReliefMap.Revision} seed {seed} at {site.East},{site.North} height {y:F2} m slope {Vector3.Angle(site.Normal,Vector3.up):F2} degrees");
                yield return Still($"vesper-start-{seed:D2}",home+inverse*new Vector3(-18,9,-24),
                    home+inverse*new Vector3(6,3,12),inverse*Vector3.up,54);
            }
            game.enabled=true;
        }

        // The same launch seed, weather and ship-relative cameras, once with
        // each version of the ground. Request legacy:vesper-relief for the original.
        [LookView("vesper-survey")]
        static IEnumerator VesperSurvey(Vector3 spot,Vector3 light) => VesperRelief(spot,light);

        [LookView("vesper-relief")]
        static IEnumerator VesperRelief(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            if(Wanted("vesper-survey"))
                typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{LandingSite.First});
            var site=LandingSite.Current;
            Debug.Log($"LOOK Vesper start {site.East},{site.North} deck={site.Deck} height={OceanWorld.Height(site.East,site.North)}");
            if(site.World!=0 || !site.Valid || site.Normal.y<.94f)
                throw new InvalidOperationException("No safe Vesper landing for the preview.");
            var inverse=Quaternion.Inverse(game.Rotation);
            var up=inverse*Vector3.up;
            var home=Place(site.East,site.North,site.Deck);
            for(int i=0;i<100;i++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            Debug.Log($"LOOK Vesper plants {plants.Count(0)}, {plants.Count(1)}, {plants.Count(2)}, {plants.Count(3)}, {plants.Count(4)}");
            if(Wanted("vesper-survey"))
            {
                yield return Still("vesper-iron",KestrelHelm.Seat+KestrelHelm.Eye,home+inverse*new Vector3(0,1,34),up,58);
                yield return Still("vesper-reef",home+inverse*new Vector3(9,2,18),home+inverse*new Vector3(0,.4f,30),up,55);
            }
            yield return Still("vesper-coast",home+inverse*new Vector3(-18,9,-24),home+inverse*new Vector3(6,3,12),up,54);
            yield return Still("vesper-ridge",home+inverse*new Vector3(-2,3,12),home+inverse*new Vector3(-2,5,56),up,52);
            yield return Still("vesper-wood",home+inverse*new Vector3(20,5,-27),home+inverse*new Vector3(-2,2,6),up,55);
            yield return Still("vesper-bow",home+inverse*new Vector3(21,4,19),home+inverse*new Vector3(-5,1,-2),up,55);
            yield return Photograph("vesper-basin",home+inverse*new Vector3(24,93,-98),home+inverse*new Vector3(-33,23,100),59);
            game.enabled=false;
            yield return Still("vesper-valley",home+inverse*new Vector3(4,370,-440),home+inverse*new Vector3(0,0,125),up,60);
            game.enabled=true;
            // Ground views leave the pilot outside. Board before moving the hull.
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            if(!game.SealDoors()) throw new InvalidOperationException("Preview hull could not seal.");
            yield return Frames(120);
            var radial=OceanWorld.Point(site.Latitude,site.Longitude)/(float)OceanWorld.Radius+Vector3.up;
            Station(0,radial,1450);
            for(int i=0; i<360 && !game.steps.Stowed; i++) yield return Frames(1);
            yield return Chase();
            yield return Hull("vesper-flight");
            Set("Exterior",false);
        }

        delegate bool RootGround(double x,double z,int species,out float height,out Vector3 normal);

        [LookView("vesper-glade")]
        static IEnumerator VesperGlade(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            // Find a sunlit opening before checking the streamed ground around it.
            bool Opening(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return bed.Glade>.9f && bed.Suitable(0) && bed.Wooded>.3f;
            }
            double centerX=0,centerZ=0;
            yield return Settle(9,Opening,32,12,(x,z)=>(centerX,centerZ)=(x,z));
            var plants=game.weather.GetComponent<FloraField>();
            var ground=Internal<RootGround>(typeof(FloraField),"Ground");
            Habitat Sample(double x,double z) => ground(x,z,0,out float y,out var normal)
                ? Habitat.Sample(x,z,y,normal) : default;

            // A gap in a stand, not a patch of high noise on the open heath.
            double east=0,north=0;
            float best=0;
            for(int i=-120;i<=120;i+=4)
            for(int j=-120;j<=120;j+=4)
            {
                double x=centerX+i,z=centerZ+j;
                var bed=Sample(x,z);
                if(bed.Glade<=.9f || !bed.Suitable(0)) continue;
                float score=0;
                int wooded=0;
                for(int k=0;k<8;k++)
                {
                    float angle=k*Mathf.PI/4;
                    var rim=Sample(x+24*Mathf.Cos(angle),z+24*Mathf.Sin(angle));
                    if(!rim.Suitable(0) || rim.Glade>.5f) continue;
                    wooded++;
                    score+=rim.Abundance(0);
                }
                if(wooded<4 || score<=best) continue;
                (east,north,best)=(x,z,score);
            }
            if(best==0) throw new InvalidOperationException($"No wooded glade near {centerX:F0},{centerZ:F0} on Vesper.");
            var eye=Place(east,north,Sample(east,north).Ground+1.7f);
            game.eyes.transform.position=eye;
            for(int frame=0;frame<90;frame++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            var floor=Sample(east,north);
            if(floor.Glade<=.9f) throw new InvalidOperationException("Glade lost after terrain settled.");
            eye=Place(east,north,floor.Ground+1.7f);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var roots=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                .Where(t=>t.field==plants && t.shape.enabled)
                .Select(t=>t.transform.position).Where(p=>Vector3.Distance(p,eye)<35).ToArray();
            if(roots.Length==0) throw new InvalidOperationException("No standing trees around the glade.");
            var root=roots.OrderBy(p=>Mathf.Abs(Vector3.Distance(p,eye)-14)).First();
            var forward=Vector3.ProjectOnPlane(root-eye,up).normalized;
            Log($"Vesper glade {east:F3},{north:F3} gap={floor.Glade:F3} eye=1.7m trees within 35m={roots.Length} root={root:F3}");
            yield return Still("vesper-glade",eye,eye+forward+.24f*Vector3.Cross(up,forward)+.07f*up,up,64);
            HideShip(false);
            game.enabled=true;
        }

        // What lies under the largest Tidewillows of a wood, from a few paces at eye height.
        [LookView("vesper-litter")]
        static IEnumerator VesperLitter(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            bool Wood(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return normal.y>.97f && bed.Suitable(0) && bed.Wooded>.5f && bed.Glade<.5f;
            }
            yield return Settle(9,Wood,0,6,(x,z)=>{});
            var plants=game.weather.GetComponent<FloraField>();
            for(int frame=0;frame<90;frame++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var trees=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                .Where(t=>t.field==plants && t.shape.enabled && t.transform.position.magnitude<45)
                .OrderByDescending(t=>t.transform.lossyScale.y).ToArray();
            if(trees.Length==0) throw new InvalidOperationException("No standing trees in the wood.");
            for(int i=0;i<Mathf.Min(3,trees.Length);i++)
            {
                var root=trees[i].transform.position;
                // Stand where no other trunk is in the way.
                var way=Enumerable.Range(0,12)
                    .Select(k=>Vector3.ProjectOnPlane(Quaternion.AngleAxis(120*i+30*k,up)*game.transform.right,up).normalized)
                    .OrderByDescending(w=>trees.Where(t=>t!=trees[i]).Select(t=>Vector3.Distance(t.transform.position,root+w*5.5f)).DefaultIfEmpty(99).Min())
                    .First();
                Log($"Vesper litter {i} root {root:F2} scale {trees[i].transform.lossyScale.y:F2}");
                var eye=root+way*5.5f+up*1.7f;
                game.eyes.transform.position=eye;
                // The litter of a new eye point lies down over a few frames.
                for(int frame=0;frame<60;frame++) { plants.Refresh(true); yield return Frames(1); }
                yield return Still($"vesper-litter-{i}",eye,root+up*.35f,up,62);
            }
            HideShip(false);
            game.enabled=true;
        }

        // Dead low forks of Tidewillows from a few paces at eye height.
        [LookView("vesper-snag")]
        static IEnumerator VesperSnag(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            bool Wood(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return normal.y>.97f && bed.Suitable(0) && bed.Wooded>.5f && bed.Glade<.5f;
            }
            yield return Settle(9,Wood,0,6,(x,z)=>{});
            var plants=game.weather.GetComponent<FloraField>();
            for(int frame=0;frame<90;frame++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            plants.Refresh(true);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            // Height, side and reach of the stubs in each row of FloraGeometry.LowerForks.
            var stubs=new[]
            {
                new[]{(.33f,4.3f,.74f)}, new[]{(.24f,1.1f,.56f),(.42f,5.5f,.88f)}, new[]{(.32f,2.8f,.62f),(.41f,3.7f,.80f)},
                new[]{(.36f,2.4f,.72f)}, new[]{(.29f,2.2f,.58f)}, new[]{(.20f,3.9f,.48f),(.31f,5.4f,.83f)}
            };
            var trees=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                .Where(t=>t.field==plants && t.shape.enabled && t.transform.position.magnitude<45)
                .OrderBy(t=>t.transform.position.sqrMagnitude).ToArray();
            // Look past the leaves. They and the trunks do not depend on the shape
            // of a stub, so two versions of it are seen from the same place.
            var leaves=new Dictionary<FloraLineage,Mesh>();
            var screens=new List<MeshCollider>();
            foreach(var tree in trees)
            {
                var line=plants.Lineage(tree);
                if(!leaves.TryGetValue(line,out var mesh))
                {
                    mesh=FloraGeometry.Grow(line,0).Finish();
                    var tint=mesh.colors;
                    var all=mesh.triangles;
                    var kept=new List<int>();
                    for(int i=0;i<all.Length;i+=3) if(tint[all[i]].a>0) { kept.Add(all[i]); kept.Add(all[i+1]); kept.Add(all[i+2]); }
                    mesh.triangles=kept.ToArray();
                    leaves[line]=mesh;
                }
                var screen=new GameObject("Leaf screen").AddComponent<MeshCollider>();
                screen.transform.SetPositionAndRotation(tree.transform.position,tree.transform.rotation);
                screen.transform.localScale=tree.transform.lossyScale;
                screen.sharedMesh=mesh;
                screens.Add(screen);
            }
            bool backs=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            Physics.SyncTransforms();
            var sights=new List<(int hidden,FloraTrunk tree,Vector3 eye,Vector3 fork)>();
            foreach(var tree in trees)
            {
                var line=plants.Lineage(tree);
                int v=line.Variant;
                foreach(var (t,side,reach) in stubs[2*v+line.Population])
                {
                    Vector3 Along(float u) => tree.transform.TransformPoint(Vector3.up*(8*t-.5f)+Vector3.right*((v*.81f-.87f)*t)
                        +new Vector3(Mathf.Cos(v+.4f),0,Mathf.Sin(v+.4f))*(2.24f*t*(1-t))+new Vector3(Mathf.Cos(side),0,Mathf.Sin(side))*(u*reach));
                    var fork=Along(.6f);
                    float height=Vector3.Dot(fork-tree.transform.position,up);
                    if(height is <1.1f or >3.4f) continue;
                    var outward=Vector3.ProjectOnPlane(Along(1)-Along(0),up).normalized;
                    for(int k=-3;k<=3;k++)
                    foreach(int hand in new[]{1,-1})
                    {
                        // Across the stub, never along it.
                        var way=Quaternion.AngleAxis(hand*(90+12*k),up)*outward;
                        var eye=fork+way*2.6f+up*(1.7f-height);
                        int hidden=0;
                        foreach(float u in new[]{.15f,.45f,.75f,1.05f})
                        {
                            var ray=new Ray(eye,Along(u)-eye);
                            float far=Vector3.Distance(eye,Along(u));
                            if(screens.Any(c=>c.Raycast(ray,out _,far)) || trees.Any(c=>c.shape.Raycast(ray,out _,far-.4f))) hidden++;
                        }
                        sights.Add((hidden,tree,eye,fork));
                    }
                }
            }
            Physics.queriesHitBackfaces=backs;
            foreach(var screen in screens) UnityEngine.Object.Destroy(screen.gameObject);
            foreach(var mesh in leaves.Values) UnityEngine.Object.Destroy(mesh);
            var clear=sights.Where(s=>s.hidden==0).GroupBy(s=>s.fork).Select(g=>g.First()).Take(4).ToArray();
            Log($"Vesper snag {trees.Length} trees, {sights.Count} sights, {clear.Length} forks in the clear");
            if(clear.Length==0) throw new InvalidOperationException("Leaves hide every low dead fork near the wood.");
            for(int i=0;i<clear.Length;i++)
            {
                var (_,tree,eye,fork)=clear[i];
                var line=plants.Lineage(tree);
                Log($"Vesper snag {i} {line.Name} {line.Population} eye {eye:F3} fork {fork:F3}");
                yield return Still($"vesper-snag-{i}",eye,fork,up,55);
            }
            HideShip(false);
            game.enabled=true;
        }

        // One steady wind across a Vesper wood, then the same wind from the other side. The
        // same tufts at the same edge have to calm down behind the crowns and stir in front.
        [LookView("vesper-lee")]
        static IEnumerator VesperLee(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            var plants=game.weather.GetComponent<FloraField>();
            object Read(string name) => typeof(FloraField).GetField(name,Instance).GetValue(plants);
            var wind=new Vector3(9,0,5);
            // The border of the closest dense stand: crowded upwind, open downwind.
            static float Trees(double x,double z)
            {
                float h=OceanWorld.Height(x,z);
                var normal=new Vector3(OceanWorld.Height(x-4,z)-OceanWorld.Height(x+4,z),8,OceanWorld.Height(x,z-4)-OceanWorld.Height(x,z+4)).normalized;
                var life=Habitat.Sample(x,z,h,normal);
                return h>3 && normal.y>.92f && life.Suitable(0) ? life.Abundance(0) : 0;
            }
            typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{LandingSite.First});
            double east=0, north=0;
            float dense=float.NegativeInfinity;
            for(int j=-50;j<=50;j++) for(int i=-50;i<=50;i++)
            {
                double x=LandingSite.Current.East+i*40, z=LandingSite.Current.North+j*40;
                float full=0;
                for(int k=1;k<=4;k++) full+=Trees(x-.874*18*k,z-.486*18*k)-.5f*Trees(x+.874*18*k,z+.486*18*k);
                if(full>dense) (dense,east,north)=(full,x,z);
            }
            Debug.Log(FormattableString.Invariant($"LOOK LEE wood at {east:F0},{north:F0} score {dense:F2} of 4"));
            game.enabled=false;
            void Stand()
            {
                game.StopTurn(Quaternion.identity);
                game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,OceanWorld.Height(east,north)+12,Vector3.zero);
            }
            void Blow(Vector3 flow)
            {
                var air=game.weather.LocalAir;
                var elapsed=typeof(Squall).GetField("elapsed",Instance);
                elapsed.SetValue(air,Convert.ChangeType(Convert.ToDouble(elapsed.GetValue(air))+1/60d,elapsed.FieldType));
                object now=air.Conditions;
                typeof(Squall.FrontReading).GetField("SurfaceWind").SetValue(now,flow);
                typeof(Squall).GetProperty("Conditions").SetValue(air,now);
                typeof(Squall).GetProperty("Drift").SetValue(air,air.Drift+flow/60);
            }
            float[] Map() => ((Unity.Collections.NativeArray<float>)Read("lee")).ToArray();
            IEnumerator Steady(Vector3 flow,int frames)
            {
                for(int i=0;i<frames;i++) { Blow(flow); yield return Frames(1); }
                ((Unity.Jobs.JobHandle)Read("leeJob")).Complete();
            }
            Stand();
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<200;i++) { Stand(); game.weather.Simulate(game,1f/60); yield return Frames(1); }
            yield return Steady(wind,360);
            var a=Map();
            yield return Steady(-wind,20);
            var early=Map();
            yield return Steady(-wind,340);
            var b=Map();
            int span=(int)Read("span"), best=-1;
            plants.CompareLee(east,north);
            int rows=FloraField.RowsForTrees(0);
            float cell=FloraField.TreeSide/(float)rows;
            int At(double x) => (int)(((long)Math.Floor(x/cell)%span+span)%span);
            int i0=At(east), j0=At(north), bestX=0, bestZ=0;
            float seam=0, inner=0;
            int seams=0, inners=0;
            for(int dz=-20;dz<=20;dz++) for(int dx=-20;dx<=20;dx++)
            {
                int x=((i0+dx)%span+span)%span, z=((j0+dz)%span+span)%span, n=x+z*span;
                float step=Mathf.Abs(a[(x+1)%span+z*span]-a[n]);
                if((x+1)%rows==0) { seam+=step; seams++; } else { inner+=step; inners++; }
                float height=OceanWorld.Height(east+dx*cell,north+dz*cell);
                if(height<3 || ((byte[])Read("bulk"))[n]>0 || best>=0 && a[n]-b[n]<=a[best]-b[best]) continue;
                (best,bestX,bestZ)=(n,dx,dz);
            }
            Debug.Log(FormattableString.Invariant($"LOOK LEE mean {a.Average():F3} and {b.Average():F3} reversed, most {a.Max():F2}, step between sites {inner/inners:F3}, across patch seams {seam/seams:F3}, a third of a second after the turn at the edge {a[best]:F2} -> {early[best]:F2} -> {b[best]:F2}"));
            string line="LOOK LEE along the wind";
            for(int k=-6;k<=8;k++)
            {
                int x=((i0+bestX+Mathf.RoundToInt(.874f*k))%span+span)%span, z=((j0+bestZ+Mathf.RoundToInt(.486f*k))%span+span)%span;
                line+=FormattableString.Invariant($" {k*cell:F0}m:{a[x+z*span]:F2}/{b[x+z*span]:F2}/{((byte[])Read("bulk"))[x+z*span]/255f:F1}");
            }
            Debug.Log(line+" (wind/reversed/crown)");
            // Middle of the texel, a few metres above the ground.
            east=(Math.Floor(east/cell)+bestX+.5)*cell;
            north=(Math.Floor(north/cell)+bestZ+.5)*cell;
            Stand();
            yield return Steady(-wind,300);
            HideShip(true);
            float ground=OceanWorld.Height(east,north)-game.Local.Position.y;
            var eyes=game.eyes.transform;
            bool off=false;
            void Begin(UnityEngine.Rendering.ScriptableRenderContext context,Camera camera)
            {
                Shader.SetGlobalVector("_CloudSpan",Vector4.zero);
                if(off) Shader.SetGlobalVector("_FloraLeeMap",Vector4.zero);
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering+=Begin;
            game.eyes.fieldOfView=50;
            foreach(bool bare in new[]{true,false})
                foreach(int sign in new[]{1,-1})
                {
                    off=bare;
                    eyes.SetPositionAndRotation(new Vector3(-1.6f,ground+1.7f,-1.6f),Quaternion.LookRotation(new Vector3(1.6f,-1.6f,1.6f)));
                    yield return Steady(sign*wind,300);
                    double sum=0;
                    byte[] last=null;
                    for(int k=0;k<20;k++)
                    {
                        yield return Steady(sign*wind,6);
                        var now=Grab(out _,out _);
                        if(last!=null) for(int n=0;n<now.Length;n+=7) sum+=Math.Abs(now[n]-last[n]);
                        last=now;
                    }
                    if(!bare && sign>0) Save("vesper-lee-sheltered");
                    Debug.Log(FormattableString.Invariant($"LOOK LEE {(bare?"without":"with")} shelter, tufts {(sign>0?"behind":"in front of")} the wood move {sum/(19*(last.Length/7)):F3} steps of 255 in a tenth of a second"));
                }
            Save("vesper-lee-tufts");
            eyes.SetPositionAndRotation(new Vector3(0,ground+1.8f,0),Quaternion.LookRotation(new Vector3(-.87f,.02f,-.49f)));
            game.eyes.fieldOfView=60;
            yield return Steady(wind,300);
            Save("vesper-lee-wood");
            var timing=new FrameTiming[1];
            var chip=new[]{new List<double>(),new List<double>()};
            for(int i=0;i<480;i++)
            {
                off=i/60%2==1;
                Blow(wind);
                FrameTimingManager.CaptureFrameTimings();
                yield return Frames(1);
                if(i%60>12 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[off?1:0].Add(timing[0].gpuFrameTime);
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering-=Begin;
            var march=typeof(FloraField).GetMethod("Lee",Instance);
            var finish=typeof(FloraField).GetMethod("FinishLee",Instance);
            var main=new List<double>();
            var whole=new List<double>();
            for(int i=0;i<200;i++)
            {
                Blow(wind);
                double from=Worked;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                march.Invoke(plants,new object[]{east,north});
                double sent=Worked-from;
                ((Unity.Jobs.JobHandle)Read("leeJob")).Complete();
                whole.Add(clock.Elapsed.TotalMilliseconds);
                from=Worked;
                finish.Invoke(plants,null);
                main.Add(sent+Worked-from);
            }
            double Middle(List<double> list) { list.Sort(); return list.Count==0?0:list[list.Count/2]; }
            Debug.Log(FormattableString.Invariant($"LOOK LEE cost: main thread {Middle(main):F3} ms, map ready after {Middle(whole):F3} ms, graphics {Middle(chip[0]):F2} ms with and {Middle(chip[1]):F2} without"));
            HideShip(false);
            game.enabled=true;
        }
    }
}
