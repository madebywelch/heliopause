#if UNITY_EDITOR
using System;
using System.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Tools/Tests/Relief/run.py --cave-traffic. Only the disposable project
    // compiles these probes alongside the private movement code.
    public static class CaveTraffic
    {
        const string Key="Heliopause.CaveTraffic";

        public static void Run()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use the relief runner");
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Register();
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            if(!SessionState.GetBool(Key,false)) return;
            ReliefMap.NewFlight=2;
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(type is not (LogType.Exception or LogType.Error or LogType.Assert)) return;
                SessionState.EraseBool(Key);
                Debug.Log($"FAIL {message}\n{stack}");
                EditorApplication.Exit(1);
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode) return;
                var game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Check(game));
            };
        }

        static IEnumerator Check(Expedition game)
        {
            InputSystem.AddDevice<Keyboard>().MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            Time.captureDeltaTime=1f/60;
            for(int i=0;i<300 && game.Drover==null;i++) yield return null;
            if(ReliefMap.Revision!=2 || game.Drover==null) throw new InvalidOperationException($"Need Dray on new land, got {game.Hull.Name} on {ReliefMap.Revision}, paused {game.Paused}, title {game.AtTitle}");
            var site=LandingSite.Current;
            var t=CaveChecks.Nearest(site.East,site.North,out _).tube;
            var bend=CaveChecks.Along(t,13);
            float roof=OceanWorld.IntactHeight(bend.x,bend.z);
            double lat=bend.x/OceanWorld.Radius, lon=bend.z/OceanWorld.Radius;
            Debug.Log($"RELIEF mouth {t.x},{t.z} bend {bend} roof {roof}");
            for(int i=0;i<600;i++)
            {
                game.Local.ManualEntry(lat,lon,roof+25,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                yield return null;
                if(i>40 && GroundLedger.Open(bend.x,bend.z) && DugGround.Laid && OceanWorld.TryFloor(t.x,t.z,out _)) break;
            }
            if(!GroundLedger.Open(bend.x,bend.z) || !DugGround.Laid) throw new InvalidOperationException("Tube did not stream");
            Physics.SyncTransforms();
            // Freeze the ship frame for the ground probes. Wheels aboard an
            // airborne ship deliberately ignore all terrain.
            var origin=new double3(game.Latitude*OceanWorld.Radius,game.Local.Position.y,game.SurfaceAngle*OceanWorld.Radius);
            game.Local.Park(LandingSite.SurveyFrame(origin));
            Vector3 Here(double3 p) => (float3)(p-origin);
            var mouth=Here(new double3(t.x,t.floor,t.z));
            Vector3 way=(float3)math.normalize(CaveChecks.Along(t,1)-CaveChecks.Along(t,0));
            way=Vector3.ProjectOnPlane(way,Vector3.up).normalized;
            foreach(var ride in new Vehicle[]{game.Trike,game.Drover})
            {
                ride.Mouth(mouth,way);
                ride.Return();
            }
            var marker=new GameObject("Cave survey").transform;
            marker.position=Here(bend);
            game.Trike.Root.SetPositionAndRotation(marker.position,Quaternion.LookRotation(way));
            var camera=new ChaseView(game.Trike);
            var head=marker.position+Vector3.up*1.5f;
            float least=float.MaxValue;
            for(int i=0;i<120;i++)
            {
                camera.Look(new Vector2(3,0));
                camera.Follow(game,marker,head,Vector3.up,i==0,65,16f/9,.08f,1f/60);
                var eye=origin+(float3)marker.position;
                least=Mathf.Min(least,GroundLedger.Gap(eye.x,eye.y,eye.z)??float.MaxValue);
                if(Physics.Linecast(head,marker.position,out var hit) && HullSweep.Firm(hit.collider))
                    throw new InvalidOperationException("Camera crossed rock");
            }
            if(!(least>.05f && least<1)) throw new InvalidOperationException($"Camera gap {least}");
            Debug.Log($"PASS camera minimum gap {least:F2}");
            game.Trike.Return();
            marker.position=mouth;
            game.Home.Wall(marker,t,way);
            foreach(int species in new[]{FaunaKinds.Reedhart,FaunaKinds.Sailback})
                game.Fauna.Rim(t,way,species);
            Object.Destroy(marker.gameObject);

            game.Local.ManualEntry(lat,lon,roof+25,Vector3.down*35);
            game.StopTurn(Quaternion.identity);
            for(int i=0;i<300 && game.Local.ImpactCount==0;i++) yield return null;
            float first=game.Local.Position.y;
            for(int i=0;i<1200 && game.Local.Active;i++) yield return null;
            bool struck=false;
            foreach(var c in game.Local.Contacts.Latest())
            {
                struck|=c.What=="Ground" && c.Speed>25 && GroundLedger.Open(c.East,c.North) &&
                    math.distance(new double2(c.East,c.North),bend.xz)<1;
                Debug.Log($"RELIEF {c.What} at {c.East:F1},{c.North:F1} height {c.Height:F2} speed {c.Speed:F2} open {GroundLedger.Open(c.East,c.North)}");
            }
            Debug.Log($"RELIEF active {game.Local.Active} embedded {game.Local.Embedded} buried {game.Local.Buried} first {first}");
            Debug.Log($"RELIEF Dray hits {game.Local.ImpactCount} at {game.Local.Position.y:F2}, roof {roof:F2}, speed {game.Local.ContactSpeed:F2}, ground records {GroundLog.Order.Count}");
            if(!struck || game.Local.Active || game.Local.ImpactCount==0 || !(first>=roof && first<roof+15 && game.Local.Position.y>bend.y))
                throw new InvalidOperationException("Dray missed roof");
            SessionState.EraseBool(Key);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }

    public readonly partial struct LandingSite
    {
        internal static LandingSite SurveyFrame(double3 p) => new(0,p.x,p.z,(float)p.y,Vector3.up);
    }

    public abstract partial class Vehicle
    {
        internal void Mouth(Vector3 mouth,Vector3 way)
        {
            float yaw=Quaternion.LookRotation(way).eulerAngles.y;
            for(float d=4;d<=10;d+=.5f)
            {
                if(!Park(mouth-way*d,yaw)) continue;
                Solid=false;
                float far=-d;
                for(int i=0;i<240 && !Loose && far<2;i++)
                {
                    Drive(.55f,0,false,1f/60);
                    far=Vector3.Dot(Root.position-mouth,way);
                }
                if(Loose || !(far>=0 && Mathf.Abs(Root.position.y-mouth.y)<1.5f))
                    throw new InvalidOperationException($"{Spec.Callsign} failed at {Root.position-mouth}");
                Debug.Log($"PASS {Spec.Callsign} from {-d} to {far:F2}, rise {Root.position.y-mouth.y:F2}, loose {Loose}");
                Solid=true;
                return;
            }
            throw new InvalidOperationException($"{Spec.Callsign} no parking");
        }
    }

    internal sealed partial class HomeField
    {
        internal void Wall(Transform root,LavaTube t,Vector3 way)
        {
            root.rotation=Quaternion.LookRotation(way);
            var site=new HomeSite { Anchor=new HomeAnchor { East=t.x,North=t.z,Level=t.floor,Heading=root.eulerAngles.y } };
            var view=new View { Site=site,Root=root,Awake=true };
            var crew=new RobotCrew(1,true);
            // Walk the exposed floor towards the flanks. No step over the
            // sill limit should be reachable before the builder holds.
            for(int n=0;n<=8;n++)
            {
                var start=Vector2.up*(n*.5f);
                var leg=new RobotLeg { Kind=RobotLeg.Sort.Move,From=start,To=start+Vector2.right*8 };
                float last=Floor(site,start,float.NaN);
                for(int i=0;i<=70;i++)
                {
                    var at=crew.At[0]=start+Vector2.right*(i*.1f);
                    float y=Floor(site,at,float.NaN);
                    if(!float.IsFinite(y)) throw new InvalidOperationException("No ground for tracks");
                    if(Mathf.Abs(y-last)>.35f)
                        throw new InvalidOperationException($"Robot crossed {y-last:F2} m at {at} before holding");
                    Look(view,crew,default,0,leg,y,default,null);
                    if(crew.Units[0].Held) break;
                    last=y;
                }
            }

            // Put the bay exit four metres inside. Run the frame schedule
            // from the charger through pickup and the loaded right turn.
            float rise=Floor(site,new(2.1f,4),float.NaN)-Floor(site,new(2,4),float.NaN);
            if(!(rise>2)) throw new InvalidOperationException($"Missing tube wall, rise {rise}");
            crew=new RobotCrew(1,true);
            var charger=new HomeFitting { Kind=HomeKind.Charger,State=HomeFitting.OneBay,Id=1,X=13,Z=41 };
            var u=crew.Units[0];
            u.Begin(RobotTask.Frame);
            u.Frame=new HomePart(HomeShape.Key(HomeShape.First+3,HomeShape.First+1,HomeShape.Ground,HomeShape.Floor),HomeKind.Deck,HomePart.Frame);
            u.From=RobotPlan.Bay(charger,0);
            u.Way=new[]{new Vector2(8,4)};
            for(int tick=0;tick<900;tick++)
            {
                Work(view,crew,charger,0,1f/60,false);
                if(crew.At[0].x>=2) throw new InvalidOperationException($"Builder reached wall at {crew.At[0]}");
                if(u.Held && u.Waits>=1) break;
            }
            if(!u.Laden || !u.Held || u.Waits<1 || u.Pace!=0 || crew.At[0].x<.3f)
                throw new InvalidOperationException($"Builder {u.FrameWork} at {crew.At[0]}, waited {u.Waits}");
            Debug.Log($"PASS loaded builder stopped at {crew.At[0]} before {rise:F2} m rise");
        }
    }

    public sealed partial class FaunaField
    {
        internal void Rim(LavaTube t,Vector3 way,int species)
        {
            // Find a walkable approach ending at a real lip. Require the
            // species' footing test itself to reject the next step.
            var foot=FaunaTemper.Of(species).Foot;
            var p=new FaunaContact { Species=species,Scale=1,Act=FaunaAct.Graze };
            for(int lane=-6;lane<=6;lane++)
            {
                int steps=0;
                for(int i=-40;i<=80;i++)
                {
                    double x=t.x+i*.1*way.x+lane*.3*way.z,z=t.z+i*.1*way.z-lane*.3*way.x;
                    if(steps==0) (p.East,p.North)=(x,z);
                    if(Free(p,x,z,float.MaxValue,out float y,out _))
                    {
                        steps++;
                        (p.East,p.North)=(x,z);
                        continue;
                    }
                    if(steps>=4 && !Support(x,z,foot.Above(p.Dry),out _,out _) &&
                        OceanWorld.TryFloor(x+way.x,z+way.z,out float beyond) && beyond-y>1)
                    {
                        Debug.Log($"PASS {p.Name} stops {i*.1:F1} in after {steps} steps, rise {beyond-y:F2} m ahead");
                        return;
                    }
                    steps=0;
                }
            }
            throw new InvalidOperationException($"No approach for {p.Name}");
        }
    }
}
#endif
