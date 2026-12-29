#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Heliopause
{
    public static class CargoRampChecks
    {
        static void Check(bool ok,string why)
        {
            if(!ok) throw new InvalidOperationException("Stern ramp "+why);
        }

        static void CheckWalker(GameObject hull)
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
            // The scene is a deck at sea level. Keep the sea off it until the end.
            var charted=OceanWorld.FloorProbe;
            float bed=3;
            OceanWorld.FloorProbe=(double east,double north,out float floor)=>{floor=bed;return true;};
            void Walk(float yaw,bool forward=true,bool sprint=false,bool jump=false,float dt=1f/60)
            {
                actor.transform.rotation=feet.Facing(yaw);
                feet.Walk(forward?Vector3.forward:Vector3.zero,sprint,jump,false,dt,true);
            }
            Floor("Lowered ramp",new(-2.1f,0,-10),4.2f,0);
            game.StopTurn(Quaternion.Euler(0,0,2));
            // Across the whole ramp, since legs need the way to reach a sprint.
            actor.transform.position=new(-1.3f,.05f,-10);
            Physics.SyncTransforms();
            float pace=0;
            for(int i=0;i<90 && actor.transform.position.x<1.5f;i++)
            {
                float was=actor.transform.position.x;
                Walk(90,sprint:true);
                pace=(actor.transform.position.x-was)*60;
            }
            Walk(90,sprint:true,jump:true);
            Check(feet.Jumps==1 && !feet.Grounded,
                $"no takeoff from the lowered ramp, position {actor.transform.position}, grounded {feet.Grounded}, " +
                $"gravity motor {feet.GravityWalk}");
            float start=actor.transform.position.x;
            for(int i=0;i<15;i++) Walk(90,forward:false);
            float travel=actor.transform.position.x-start;
            Check(!feet.Grounded && pace>5 && Mathf.Abs(travel-.25f*pace)<.06f,$"unexpected jump travel over the edge, {travel:F3} m at {pace:F2} m/s");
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
                Debug.Log($"PASS walker descends and climbs the {angle} degree side stair, {airborne} unsupported ticks");
            }

            // The last ramp plate and the first patch of ground can both
            // support the capsule while a single ray passes between them.
            Floor("Landing",new(-2,0,20),2,0);
            var apron=new Mesh();
            apron.vertices=new[]{new Vector3(.10f,0,19),new Vector3(.10f,0,21),
                new Vector3(1.7f,0,21),new Vector3(1.7f,0,19)};
            apron.triangles=new[]{0,1,2,0,2,3};
            new GameObject("Apron").AddComponent<MeshCollider>().sharedMesh=apron;
            try
            {
                foreach(float tilt in new[]{0f,-2f})
                foreach(int rate in new[]{30,60,120})
                {
                    bed=3;
                    controller.enabled=false;
                    game.StopTurn(Quaternion.Euler(tilt,0,0));
                    actor.transform.position=new(-1,.025f,20);
                    feet.Reset();
                    Physics.SyncTransforms();
                    for(int i=0;i<rate*11/20;i++) Walk(90,sprint:true,dt:1f/rate);
                    Check(feet.Grounded && actor.transform.position.x>.5f,
                        $"sprint caught on a 10 cm seam with {tilt} degree pitch at {actor.transform.position}, {rate} Hz");
                    bed=-100;
                    for(int i=0;i<rate*3;i++) Walk(90,sprint:true,dt:1f/rate);
                    Check(!feet.Grounded && actor.transform.position.x>1.7f && actor.transform.position.y is >-4 and <1,
                        $"open water neither stopped nor held up a walker at {actor.transform.position}, pitch {tilt}, {rate} Hz");
                }
            }
            finally { OceanWorld.FloorProbe=charted; }
            Debug.Log("PASS level and tilted sprint from plate to terrain, walk into open water at 30, 60 and 120 Hz");

            // The lintel leaves room for the actual 21 cm step but not for
            // a full 25 cm lift. A stride at a sprint should cross the edge.
            Floor("Approach",new(-2,0,24),2,0);
            Floor("Sill",new(0,.21f,24),2,0);
            var lintel=Floor("Lintel",new(-2,2.105f,24),4,0);
            var wall=Floor("Bulkhead",new(1,.21f,24),.04f,0);
            wall.center=new(.02f,1,0);
            wall.size=new(.04f,2,1.6f);
            actor.transform.position=new(-1.95f,.025f,24);
            feet.Reset();
            Physics.SyncTransforms();
            float slowest=1;
            for(int i=0;i<60 && actor.transform.position.x<.1f;i++)
            {
                float was=actor.transform.position.x;
                Walk(90,sprint:true);
                if(was>-.36f) slowest=Mathf.Min(slowest,actor.transform.position.x-was);
            }
            Check(slowest>.06f && feet.Grounded,
                $"lost sprint speed at the low lintel, {slowest*60:F2} m/s at {actor.transform.position}");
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
            CheckWalker(new GameObject("Test hull"));
            DrayChecks.Start();
        }
    }
}
#endif
