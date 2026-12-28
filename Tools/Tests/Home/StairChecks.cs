using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class HomeChecks
    {
        // The same exterior flight approached from an unbroken deck or from
        // worked soil just below it. The ship's pitch selects the walking motor.
        public static void StairProbe()
        {
            var actor=new GameObject("Walker");
            actor.layer=LayerMask.NameToLayer("Ignore Raycast");
            var cc=actor.AddComponent<CharacterController>();
            cc.center=Vector3.up*.89f;
            cc.radius=.285f;
            cc.height=1.76f;
            cc.skinWidth=.022f;
            cc.stepOffset=.25f;
            cc.minMoveDistance=0;
            var game=actor.AddComponent<Expedition>();
            game.steps=actor.AddComponent<BoardingSteps>();
            game.steps.TestOwner(game);
            game.weather=new GameObject("Hull").AddComponent<Weather>();
            game.damage=game.weather.gameObject.AddComponent<HullDamage>();
            game.eyes=new GameObject("Eyes").AddComponent<Camera>();
            game.Settings.cues=0;
            var feet=new Footing(game,cc);
            var previous=OceanWorld.FloorProbe;
            using var home=new HomeField(game);
            int failures=0;
            try
            {
                OceanWorld.FloorProbe=(double east,double north,out float floor)=>{ floor=1.7f; return true; };
                foreach(bool dug in new[]{true,false})
                foreach(bool wall in new[]{true,false})
                {
                    var front=game.weather.Airflow;
                    front.StartAt(wall);
                    Quiet(wall ? front.Rain>.3f : front.Rain<.01f,"rain beside the wall and dry in the open");
                    var shell=home.TestFlight(wall,dug);
                    var root=shell.transform;
                    var terrain=new GameObject("Ocean island").AddComponent<MeshCollider>();
                    terrain.transform.SetParent(root,false);
                    terrain.transform.localPosition=Vector3.down*.3f;
                    terrain.sharedMesh=new Mesh { vertices=new Vector3[]{new(-5,0,-10),new(-5,0,5),new(5,0,5),new(5,0,-10)}, triangles=new[]{0,1,2,0,2,3} };
                    GroundLedger.Clear();
                    if(dug) GroundLedger.Apply(OceanWorld.World,new GroundChange(GroundKind.Dig,game.Latitude*OceanWorld.Radius+12,
                        game.Local.Position.y+1,game.SurfaceAngle*OceanWorld.Radius+25,default,.5f));
                    foreach(float pitch in new[]{6f,0f})
                    {
                        game.StopTurn(Quaternion.Euler(-pitch,0,0));
                        var rot=Quaternion.Inverse(game.Rotation);
                        root.SetPositionAndRotation(rot*new Vector3(12,2,30),rot);
                        var body=actor.transform;
                        void Start(Vector3 local)
                        {
                            cc.enabled=false;
                            body.SetPositionAndRotation(root.TransformPoint(local),rot);
                            feet.Reset();
                            Physics.SyncTransforms();
                        }
                        int count=0,lost=0,stuck=0,air=0;
                        bool soil=false;
                        foreach(int fps in new[]{30,60,120})
                        foreach(float lane in new[]{0f,-.56f,.56f})
                        foreach(bool run in new[]{false,true})
                        foreach(float lead in new[]{0f,.03f,.07f,.12f,.17f})
                        {
                            Start(new(lane,dug?-.28f:.02f,-5.5f-lead));
                            count++;
                            bool back=false;
                            int k=0;
                            for(;k<fps*12;k++)
                            {
                                body.rotation=feet.Facing(back?180:0);
                                game.Exposure.Tick(game,1f/fps);
                                feet.Walk(Vector3.forward,run,false,false,1f/fps,true);
                                var p=root.InverseTransformPoint(body.position);
                                soil|=feet.OnSoil;
                                // One storey in three metres. A boot a whole tread
                                // below the run has already entered the grating.
                                if(p.z> -4.48f && !feet.Grounded) air++;
                                if(p.z> -4.48f && p.y<Mathf.Min(3,p.z+4.5f)-.25f)
                                {
                                    if(lost++==0) Debug.Log($"HOME below stairs {fps} Hz lane {lane} sprint {run} lead {lead} returning {back} feet {p:F3}");
                                    break;
                                }
                                if(!back && p.z>-.9f)
                                {
                                    for(int i=0;i<fps;i++) feet.Walk(Vector3.zero,false,false,false,1f/fps,true);
                                    back=true;
                                }
                                if(back && p.z< -5.4f) break;
                            }
                            if(k==fps*12) stuck++;
                        }
                        Quiet(soil==dug && feet.GravityWalk==(pitch!=0),"expected stair approach and walking motor");
                        // Cross underneath the high end on the lower deck.
                        Start(new(1,.02f,-1.9f));
                        for(int i=0;i<60 && root.InverseTransformPoint(body.position).x>-.15f;i++)
                        {
                            body.rotation=feet.Facing(-90);
                            feet.Walk(Vector3.forward,false,false,false,1f/60,true);
                        }
                        var under=root.InverseTransformPoint(body.position);
                        Quiet(under.x<=-.15f && Mathf.Abs(under.y)<.05f && feet.Grounded,$"lower deck under the stairs {under:F3}");
                        Debug.Log($"HOME stairs dug {dug} wall {wall} rain {front.Rain:F3} pitch {pitch} trips {count} lost {lost} stuck {stuck} unsupported frames {air} under {under:F2}");
                        failures+=lost+stuck+air;
                    }
                    Object.DestroyImmediate(terrain.sharedMesh);
                    Object.DestroyImmediate(shell.sharedMesh);
                    Object.DestroyImmediate(root.gameObject);
                }
                Check(failures==0,$"up and back on exterior stairs, {failures} falls, stalls or unsupported frames");
            }
            finally
            {
                OceanWorld.FloorProbe=previous;
                GroundLedger.Clear();
                Object.DestroyImmediate(game.weather.gameObject);
                Object.DestroyImmediate(actor);
                home.ClearTestRoot();
            }
        }
    }

    public sealed partial class BoardingSteps
    {
        internal void TestOwner(Expedition owner) => game=owner;
    }

    internal sealed partial class HomeField
    {
        internal void ClearTestRoot() => Object.DestroyImmediate(Root.gameObject);

        internal MeshCollider TestFlight(bool wall,bool dug)
        {
            var site=new HomeSite();
            var shell=new GameObject("Home shell").AddComponent<MeshCollider>();
            shell.transform.SetParent(Root,false);
            var v=new View{Site=site,Shell=shell,Hardening=true};
            void Put(int z,int storey,int slot,HomeKind kind)
            {
                ushort key=HomeShape.Key(HomeShape.First,HomeShape.First+z,storey,slot);
                site.Parts[key]=new HomePart(key,kind);
                v.Blocks.Add(Bounds(key,kind));
            }
            Put(0,3,HomeShape.Floor,HomeKind.Deck);
            if(!dug) Put(-2,2,HomeShape.Floor,HomeKind.Deck);
            Put(-1,2,HomeShape.Floor,HomeKind.Deck);
            Put(0,2,HomeShape.Floor,HomeKind.Deck);
            if(wall)
            {
                Put(-1,2,HomeShape.West,HomeKind.Wall);
                Put(0,2,HomeShape.West,HomeKind.Wall);
                var locker=new HomeFitting { Kind=HomeKind.Locker, Id=1 };
                locker.Set(new(-1.1f,0,-1.3f),90);
                if(Solids(locker,out var block)) v.Blocks.Add(block);
            }
            ushort edge=HomeShape.Key(HomeShape.First,HomeShape.First,3,HomeShape.South);
            Flight(v,edge,HomeShape.Centre(edge),Quaternion.Euler(0,180,0),(a,b,c,d,e,f,g,h,i,j)=>{},true);
            shell.cookingOptions=MeshColliderCookingOptions.EnableMeshCleaning|MeshColliderCookingOptions.UseFastMidphase|MeshColliderCookingOptions.CookForFasterSimulation;
            Harden(v);
            return shell;
        }
    }
}
