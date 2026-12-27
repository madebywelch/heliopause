#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static class CargoRampChecks
    {
        static void Check(bool ok,string why)
        {
            if(!ok) throw new InvalidOperationException("Stern ramp "+why);
        }

        static void CheckWalker(CargoRamp ramp,GameObject hull)
        {
            var actor=new GameObject("Test walker");
            var game=actor.AddComponent<Expedition>();
            var controller=actor.GetComponent<CharacterController>();
            controller.enabled=false;
            controller.height=1.76f;
            controller.center=new(0,.89f,0);
            controller.skinWidth=.022f;
            controller.radius=.285f;
            controller.stepOffset=.25f;
            controller.minMoveDistance=0;
            game.weather=hull.AddComponent<Weather>();
            game.damage=hull.AddComponent<HullDamage>();
            game.eyes=new GameObject("Test eyes").AddComponent<Camera>();
            game.steps=hull.AddComponent<BoardingSteps>();
            game.Settings.cues=0;
            BoxCollider Floor(string label,Vector3 start,float length,float angle)
            {
                var box=new GameObject(label).AddComponent<BoxCollider>();
                box.transform.SetParent(hull.transform,false);
                box.transform.SetPositionAndRotation(start,Quaternion.Euler(0,0,angle));
                box.center=new(length*.5f,-.05f,0);
                box.size=new(length,.1f,1.6f);
                return box;
            }
            var lip=new Vector3(3.795f,0,KestrelWalk.Entrance);
            Floor("Threshold",lip-Vector3.right*1.8f,1.8f,0);
            var flight=Floor("Steps",lip,3.797f,0);
            var toe=Floor("Toe board",lip,1.2f,0);
            using(var rig=new SerializedObject(game.steps))
            {
                rig.FindProperty("game").objectReferenceValue=game;
                rig.FindProperty("deck").objectReferenceValue=flight;
                rig.FindProperty("toe").objectReferenceValue=toe;
                rig.ApplyModifiedPropertiesWithoutUndo();
            }
            var feet=new Footing(game,controller);
            void Walk(float yaw,bool forward=true,bool sprint=false,bool jump=false,float dt=1f/60)
            {
                actor.transform.rotation=feet.Facing(yaw);
                feet.Walk(forward?Vector3.forward:Vector3.zero,sprint,jump,false,dt,true);
            }
            ramp.Pose(1,0);
            actor.transform.position=ramp.Tip;
            Check(!feet.Overboard(ramp),"orbital recovery at ramp tip");
            actor.transform.position+=Vector3.down*(feet.StandingHeight-.10f);
            Check(!feet.Overboard(ramp),"recovered before helmet clears the ramp");
            actor.transform.position+=Vector3.down*.2f;
            Check(feet.Overboard(ramp),"missed a fall below the lowest tread");
            actor.transform.position=ramp.Tip+Vector3.back*12;
            Check(feet.Overboard(ramp),"unbounded horizontal drift in low gravity");
            ramp.Pose(1,35);
            actor.transform.position=ramp.Tip;
            Check(!feet.Overboard(ramp),"recovered at a lowered ramp tip after launch");
            ramp.Pose(1,0);
            game.StopTurn(Quaternion.Euler(0,0,2));
            actor.transform.position=new(1.22f,.05f,-18.65f);
            Physics.SyncTransforms();
            for(int i=0;i<4;i++) Walk(90,sprint:true);
            Walk(90,sprint:true,jump:true);
            Check(feet.Jumps==1 && !feet.Grounded,
                $"no takeoff from the lowered ramp, position {actor.transform.position}, grounded {feet.Grounded}, " +
                $"gravity motor {feet.GravityWalk}");
            float start=actor.transform.position.x;
            for(int i=0;i<15;i++) Walk(90,forward:false);
            float travel=actor.transform.position.x-start;
            Check(!feet.Grounded && Mathf.Abs(travel-1.38f)<.06f,$"unexpected jump travel over the edge, {travel:F3} m");
            Check(!feet.Overboard(ramp),"short sprint jump classified as overboard");
            Debug.Log($"PASS released sprint jump clears stern ramp by inertia, {travel:F3} m in 250 ms");

            // Measured after losing two legs at an Ochre delivery. Test the
            // nominal and limit positions, 55 and 63 degrees to gravity.
            game.StopTurn(new(-.07247943f,-.02235716f,-.18627670f,.97956514f));
            foreach(float angle in new[]{33f,41f})
            {
                flight.transform.rotation=Quaternion.Euler(0,0,-angle);
                toe.transform.position=lip+flight.transform.right*flight.size.x;
                float end=toe.transform.position.x+.38f;
                controller.enabled=false;
                actor.transform.position=lip+new Vector3(-.55f,.045f,0);
                feet.Reset();
                Physics.SyncTransforms();
                int airborne=0;
                Vector3 lostAt=default;
                for(int i=0;i<190 && actor.transform.position.x<end;i++)
                {
                    Walk(90);
                    if(!feet.Grounded && airborne++==0) lostAt=actor.transform.position;
                }
                Check(feet.Grounded && actor.transform.position.x>=end && airborne<3,
                    $"stalled descending {angle} degree banked stair at {actor.transform.position}, {airborne} unsupported ticks from {lostAt}");
                for(int i=0;i<190 && actor.transform.position.x>3.22f;i++)
                {
                    Walk(-90);
                    if(!feet.Grounded) airborne++;
                }
                Check(feet.Grounded && actor.transform.position.x<=3.22f && airborne<5 &&
                    Mathf.Abs(actor.transform.position.y)<.065f,
                    $"stalled ascending {angle} degree banked stair at {actor.transform.position}, {airborne} unsupported ticks");
                Debug.Log($"PASS tilted Sounder descends and climbs the {angle} degree side stair, {airborne} unsupported ticks");
            }

            // The last ramp plate and the first patch of ground can both
            // support the capsule while a single ray passes between them.
            Floor("Landing",new(-2,0,20),2,0);
            var apron=new Mesh();
            apron.vertices=new[]{new Vector3(.10f,0,19),new Vector3(.10f,0,21),
                new Vector3(1.7f,0,21),new Vector3(1.7f,0,19)};
            apron.triangles=new[]{0,1,2,0,2,3};
            new GameObject("Apron").AddComponent<MeshCollider>().sharedMesh=apron;
            var probe=OceanWorld.FloorProbe;
            try
            {
                OceanWorld.FloorProbe=(double east,double north,out float floor)=>{floor=-100;return true;};
                foreach(float tilt in new[]{0f,-2f})
                foreach(int rate in new[]{30,60,120})
                {
                    controller.enabled=false;
                    game.StopTurn(Quaternion.Euler(tilt,0,0));
                    actor.transform.position=new(-1,.025f,20);
                    feet.Reset();
                    Physics.SyncTransforms();
                    for(int i=0;i<rate*3/10;i++) Walk(90,sprint:true,dt:1f/rate);
                    Check(feet.Grounded && actor.transform.position.x>.5f,
                        $"sprint caught on a 10 cm seam with {tilt} degree pitch at {actor.transform.position}, {rate} Hz");
                    for(int i=0;i<rate*4/10;i++) Walk(90,sprint:true,dt:1f/rate);
                    Check(feet.Grounded && actor.transform.position.x is >1.4f and <1.7f,
                        $"walked off dry ground at {actor.transform.position}, pitch {tilt}, {rate} Hz");
                }
            }
            finally { OceanWorld.FloorProbe=probe; }
            Debug.Log("PASS level and tilted sprint from plate to terrain, stop at open water at 30, 60 and 120 Hz");

            // The lintel leaves room for the actual 21 cm step but not for
            // a full 25 cm lift. A 9.2 cm stride should cross the edge.
            Floor("Approach",new(-2,0,24),2,0);
            Floor("Sill",new(0,.21f,24),2,0);
            var lintel=Floor("Lintel",new(-2,2.105f,24),4,0);
            var wall=Floor("Bulkhead",new(1,.21f,24),.04f,0);
            wall.center=new(.02f,1,0);
            wall.size=new(.04f,2,1.6f);
            actor.transform.position=new(-.30f,.025f,24);
            feet.Reset();
            Physics.SyncTransforms();
            Walk(90,sprint:true);
            Check(actor.transform.position.x>-.23f && feet.Grounded,
                $"lost sprint speed at the low lintel, {actor.transform.position}");
            for(int i=0;i<28;i++) Walk(90,sprint:true);
            var stopped=actor.transform.position;
            Check(feet.Grounded && stopped.x is >.62f and <.73f && stopped.y is >.20f and <.24f,
                $"missed the sill or penetrated the bulkhead at {stopped}");
            lintel.transform.position-=Vector3.up*.12f;
            actor.transform.position=new(-.30f,.025f,24);
            feet.Reset();
            Physics.SyncTransforms();
            for(int i=0;i<14;i++) Walk(90,sprint:true);
            Check(actor.transform.position.x<-.18f && actor.transform.position.y<.13f,
                $"squeezed through insufficient headroom at {actor.transform.position}");
            Debug.Log("PASS sprint over a 21 cm sill, stop at thin bulkhead or blocked headroom");
        }

        public static void Start()
        {
            Check(Application.isBatchMode && !Application.isPlaying,"requires the isolated freight test runner");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var hull=new GameObject("Test hull");
            var bed=new GameObject("Test slope");
            var mesh=new Mesh();
            mesh.vertices=new[]{new Vector3(-8,0,-12),new Vector3(-8,0,12),new Vector3(8,0,12),new Vector3(8,0,-12)};
            mesh.triangles=new[]{0,1,2,0,2,3};
            bed.AddComponent<MeshCollider>().sharedMesh=mesh;
            var ramp=new CargoRamp(hull.transform);
            bool Aim(Vector3 eye,Vector3 target) => ramp.Aim(new Ray(eye,(target-eye).normalized));
            bool PathBlocked(float x) => Physics.Raycast(new Vector3(x,1.2f,-16),Vector3.back,3);
            var inside=new Vector3(1,1.55f,-16.65f);
            var outside=new Vector3(2.9f,-.65f,-19);
            var barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.transform.position=(inside+CargoRamp.InsideButton)*.5f;
            barrier.transform.localScale=Vector3.one*.1f;
            Physics.SyncTransforms();
            Check(!Aim(inside,CargoRamp.InsideButton),"occluded call");
            Object.DestroyImmediate(barrier);
            Check(Aim(inside,CargoRamp.InsideButton),"interior call");
            Check(Aim(outside,CargoRamp.OutsideButton),"exterior call");
            Check(!Aim(inside,CargoRamp.OutsideButton),"through door");
            Check(!Aim(new Vector3(2.9f,-.65f,-21),CargoRamp.OutsideButton),"distant call");
            Check(ramp.Safe && ramp.Aperture==0 && !ramp.Interlock.enabled && PathBlocked(0),"closed gate");
            Check(!ramp.Blocked(outside-Vector3.up*1.6f) && !ramp.Blocked(inside-Vector3.up*1.55f),"operator blocked");
            var waiting=CargoRamp.Hinge+Vector3.forward*.43f;
            var under=CargoRamp.Hinge+new Vector3(0,-2.25f,-1.4f);
            Check(ramp.Blocked(waiting) && !ramp.BlocksLowering(waiting),"waiting passenger prevents opening");
            Check(ramp.BlocksLowering(under),"operator beneath sweep");
            ramp.Pose(.53f,16);
            Physics.SyncTransforms();
            Check(!ramp.Walkable && ramp.Interlock.enabled && PathBlocked(0),"premature boarding");
            ramp.Pose(.54f,16);
            Physics.SyncTransforms();
            Check(ramp.Moving && ramp.Walkable && !ramp.Interlock.enabled && !PathBlocked(0),
                "threshold stays locked after leaf levels");
            void CheckPivot()
            {
                var sole=CargoRamp.Hinge+ramp.Tilt*new Vector3(0,.032f,0);
                Check(Physics.Raycast(sole+Vector3.up*.1f,Vector3.down,out var floor,.16f) &&
                    floor.collider.transform.IsChildOf(ramp.Root) && Vector3.Distance(sole,floor.point)<.001f,
                    "gap between sill and hinged tread");
            }
            CheckPivot();
            ramp.Pose(.7f,16);
            ramp.Pose(float.NaN,20);
            ramp.Pose(.2f,float.PositiveInfinity);
            Check(ramp.Progress==.7f && ramp.SlopeDegrees==16,"invalid remote pose");
            var rider=CargoRamp.Hinge+ramp.Tilt*new Vector3(0,2.02f,-.041f);
            Check(ramp.IsRider(rider) && !ramp.IsRider(under) && !ramp.IsRider(waiting) &&
                !ramp.IsRider(rider+Vector3.right*2.1f),"passenger assignment off the moving tread");
            Check(!ramp.BlocksLowering(rider) && ramp.Blocked(rider) && ramp.BlocksLowering(under),
                "only occupants above a tread may ride");
            float length=ramp.RunLength;
            ramp.Pose(.75f,16);
            ramp.Pose(.75f,16);
            Check(ramp.RiderMotion(rider,out var travel) &&
                Vector3.Distance(travel,Vector3.back*((ramp.RunLength-length)/4))<.001f,
                "rider did not follow the exposed telescoping slide");
            Check(!ramp.RiderMotion(rider,out _),"duplicate guest pose moved rider twice");
            ramp.Pose(.8f,16);
            Check(!ramp.RiderMotion(under,out _),"ground passenger dragged");
            rider=CargoRamp.Hinge+ramp.Tilt*Vector3.up;
            ramp.Pose(.95f,16);
            Check(ramp.RiderMotion(rider,out travel) && travel.y<-.2f &&
                Vector3.Distance(rider+travel,CargoRamp.Hinge+ramp.Tilt*Vector3.up)<.001f,
                "feet lost the lowering pressure leaf");
            ramp.Pose(1,16);
            Check(!ramp.RiderMotion(rider+Vector3.right*2.5f,out _),"outside passenger dragged");
            Debug.Log("PASS moving stern gate, sliding and descending rider support, blocked underside");
            ramp.Pose(0,0);
            Check(ramp.Fit(out float hanging) && hanging==CargoRamp.Lowest && !ramp.Footed,"a hanging stern still opens");
            foreach(float incline in new[]{0f,6,-6})
            foreach(float bank in new[]{0f,-3,3})
            {
                ramp.Pose(0,0);
                bed.transform.SetPositionAndRotation(new(0,-2.25f,-24.4f),Quaternion.Euler(incline,0,bank));
                Check(ramp.Fit(out float slope),"slope "+incline+" bank "+bank);
                ramp.Pose(1,slope);
                Physics.SyncTransforms();
                CheckPivot();
                Check(ramp.IsRider(ramp.Tip-ramp.Tilt*Vector3.up*.1f) &&
                    !ramp.IsRider(ramp.Tip+Vector3.back*.1f),"riders at the tip");
                Check(!ramp.Interlock.enabled && ramp.Aperture==1 && !PathBlocked(-1.77f)
                    && !PathBlocked(0) && !PathBlocked(1.77f),"boarding width");
                float low=float.PositiveInfinity;
                foreach(float x in new[]{-1.788f,0f,1.788f})
                {
                    var toe=ramp.Tip+ramp.Tilt*new Vector3(x,0,-.038f);
                    low=Mathf.Min(low,bed.transform.InverseTransformPoint(toe).y);
                }
                Debug.Log($"RAMP incline {incline} bank {bank} heel gap {low}");
                Check(low>-.002f&&low<.003f,"off ground");
                Check(ramp.Open && ramp.Blocked((ramp.Tip+CargoRamp.Hinge)*.5f),"missing footprint");
            }
            ramp.Pose(0,0);
            bed.transform.position=new Vector3(0,-6,-24.4f);
            Check(ramp.Fit(out hanging) && hanging==CargoRamp.Lowest && !ramp.Footed,"a deep drop still opens, with a warning");
            // A wreck with its stern in the ground. Soil gives way, uphill if it must.
            bed.name="Ocean island";
            bed.transform.position=new Vector3(0,CargoRamp.Hinge.y+.6f,-24.4f);
            Check(ramp.Fit(out float buried) && buried is <0 and >=CargoRamp.Highest,"a stern below the soil opens uphill");
            foreach(float lean in new[]{-24f,-12f,12f,24f})
            {
                bed.transform.SetPositionAndRotation(new(0,-1.2f,-20),Quaternion.Euler(lean*.6f,0,lean));
                Check(ramp.Fit(out float tilted) && tilted is >=CargoRamp.Highest and <=CargoRamp.Lowest,$"opens leaning {lean} degrees");
            }
            bed.name="Test slope";
            bed.transform.rotation=Quaternion.identity;
            bed.transform.position=new Vector3(0,-2.25f,-24.4f);
            var rock=GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rock.transform.position=new Vector3(0,-.1f,-18.7f);
            Check(!ramp.Fit(out _),"rock");
            Object.DestroyImmediate(rock);
            var overhang=GameObject.CreatePrimitive(PrimitiveType.Cube);
            overhang.transform.position=new Vector3(0,2.75f,-18.4f);
            overhang.transform.localScale=Vector3.one*.12f;
            Check(!ramp.Fit(out _),"obstruction above gate");
            Object.DestroyImmediate(overhang);
            Check(ramp.Fit(out _),"gate still blocked");
            var work=ramp.Root.GetComponentInChildren<Light>();
            ramp.LightWork(true);
            Check(!work.enabled,"work light while sealed");
            ramp.Pose(1,16);
            ramp.LightWork(true);
            Check(work.enabled,"work light off when deployed");
            ramp.LightWork(false);
            Check(!work.enabled,"work light without deck power");
            var proxy=new CargoRamp(hull.transform,false);
            Check(proxy.Root.GetComponentsInChildren<Collider>().Length==0,"preview colliders");
            CheckWalker(ramp,hull);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
#endif
