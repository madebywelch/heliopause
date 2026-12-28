#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Two building robots on their own, posed and driven by hand on sand in low
    // sun, without the pad and its plan. robo-still are portraits, robo-work a
    // take, a lay and a weld as they run, robo-drive the belts and what they
    // leave, robo-rise one that gets up again, robo-night the lamp and the arc.
    public static class RobotLooks
    {
        static Expedition game;
        static Func<int,IEnumerator> frames;
        static Action<string> save;
        static Transform site;
        static readonly RobotModel[] robots=new RobotModel[2];
        static readonly RobotState[] states=new RobotState[2];
        static Transform[] laid;

        static float Ground(float x,float z)
        {
            var at=site.TransformPoint(new(x,6,z));
            return Physics.Raycast(at,-site.up,out var hit,20,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?6-hit.distance:0;
        }
        static Vector3 On(float x,float z,float up=0) => new(x,Ground(x,z)+up,z);

        public static IEnumerator Run(Expedition owner,string views,Vector3 near,float sunward,Func<int,IEnumerator> wait,Action<string> still,Action<double> skip)
        {
            (game,frames,save)=(owner,wait,still);
            bool Wanted(string label) => views=="robo" || Array.IndexOf(views.Split(','),label)>=0;
            game.enabled=false;
            site=new GameObject("Robot ground").transform;
            // The flattest spot around, seen with the sun from the side.
            float best=9;
            var chosen=near;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            for(int i=0;i<160;i++)
            {
                float r=2+i*.22f, a=i*2.39996f;
                site.SetPositionAndRotation(near+new Vector3(Sin(a)*r,0,Cos(a)*r),Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,sunward+118,0));
                site.position=site.TransformPoint(On(0,0));
                if(!Physics.Raycast(site.TransformPoint(0,6,0),-site.up,out var under,20,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(under.collider)) continue;
                float low=0, high=0;
                for(int k=0;k<12;k++)
                {
                    float h=Ground(Cos(k)*2.6f,Sin(k)*2.6f);
                    (low,high)=(Min(low,h),Max(high,h));
                }
                if(high-low>=best) continue;
                (best,chosen)=(high-low,site.position);
            }
            if(best>8) throw new InvalidOperationException("No ground for robots");
            site.position=chosen;
            Debug.Log(FormattableString.Invariant($"LOOK robot ground relief {best:F2}"));
            for(int i=0;i<2;i++) robots[i]=RobotModel.Build(site,game);
            if(Wanted("robo-still")) yield return Stills();
            if(Wanted("robo-work")) yield return Work("robo-work");
            if(Wanted("robo-drive")) yield return Drive();
            if(Wanted("robo-rise")) yield return Rise();
            if(Wanted("robo-night"))
            {
                // An hour after the sun has gone.
                double late=0;
                while(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+late).Direction.y>-.16f)
                    if((late+=SolarSystem.Period/2000)>2*SolarSystem.Period) throw new InvalidOperationException("The sun never sets here");
                skip(late);
                // The sky follows the clock only while the game runs.
                game.enabled=true;
                yield return frames(90);
                game.enabled=false;
                yield return Work("robo-night");
            }
            foreach(var robot in robots) robot.Dispose();
        }

        static void Eye(Vector3 at,Vector3 to,float fov)
        {
            var eye=game.eyes.transform;
            eye.position=site.TransformPoint(at);
            eye.rotation=Quaternion.LookRotation(site.TransformPoint(to)-eye.position,site.up);
            game.eyes.fieldOfView=fov;
        }

        static void Show()
        {
            for(int i=0;i<2;i++) robots[i].Show(states[i],Time.deltaTime);
        }

        static IEnumerator Go(int count)
        {
            for(int i=0;i<count;i++) { Show(); yield return frames(1); }
        }

        static RobotState Rest(float x,float z,float heading,RobotRing ring=RobotRing.Working) => new(){Position=On(x,z),Heading=heading,Ring=ring};

        static IEnumerator Stills()
        {
            // Rolls in, so that belts and tracks are as after some work.
            void Place(float back)
            {
                states[0]=Rest(0,-back,0);
                states[1]=Rest(2.2f,-2.9f-back*.6f,-32,RobotRing.Resting);
            }
            for(int i=0;i<150;i++) { Place(6*(1-i/149f)); Show(); yield return frames(1); }
            Eye(On(2.1f,2.7f,1.25f),On(.05f,0,.50f),42);
            yield return Go(60);
            save("robo-front");
            Eye(On(-2.7f,-.1f,.85f),On(0,.1f,.52f),40);
            yield return Go(24);
            save("robo-side");
            Eye(On(1.5f,-2.4f,1.35f),On(0,-.1f,.42f),44);
            yield return Go(24);
            save("robo-back");
            Eye(On(1.25f,.25f,.42f),On(.36f,.12f,.22f),44);
            yield return Go(24);
            save("robo-track");
            Eye(On(.62f,1.55f,.95f),On(.03f,.75f,.72f),44);
            yield return Go(24);
            save("robo-head");
            Eye(On(-.95f,-.15f,1.10f),On(0,.40f,.75f),46);
            yield return Go(24);
            save("robo-turret");
            Eye(On(.4f,2.0f,.55f),On(.1f,.7f,.12f),46);
            yield return Go(24);
            save("robo-blade");
            states[0].Job=RobotJob.Watch;
            states[0].Target=states[1].Position+new Vector3(0,.5f,0);
            states[1].Ring=RobotRing.Charging;
            Eye(On(3.2f,1.4f,1.5f),On(.9f,-1.4f,.55f),46);
            yield return Go(50);
            save("robo-watch");
            states[0]=Rest(0,0,0);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<200;i++)
            {
                states[0].Position=On(0,.0005f*i);
                Show();
            }
            Debug.Log(FormattableString.Invariant($"LOOK robot costs {watch.Elapsed.TotalMilliseconds/400:F3} ms a frame of one moving, seen close"));
            foreach(float far in new[]{4f,9,15,30})
            {
                Eye(On(.62f*far,.78f*far,1.7f),On(0,0,.5f),46);
                yield return Go(16);
                var cost=robots[0].Cost();
                Debug.Log($"LOOK robot at {far} m: {cost.triangles} triangles, {cost.batches} draws");
                save($"robo-from-{far:00}");
            }
        }

        static Transform Slab(Vector3 at,float turn)
        {
            var t=new GameObject("Slab").transform;
            t.SetParent(site,false);
            t.localPosition=at;
            t.localRotation=Quaternion.Euler(0,turn,0);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=RobotModel.PlateMesh(0);
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterials=RobotModel.PlateCoats(0);
            var box=t.gameObject.AddComponent<BoxCollider>();
            box.center=new(0,-.04f,0);
            box.size=new(1.49f,.08f,1.49f);
            return t;
        }

        // One takes a plate from a pile and lays it. The other welds beside it.
        static IEnumerator Work(string label)
        {
            bool night=label.EndsWith("night");
            float floor=Ground(0,0)+.075f;
            var spots=new[]{new Vector3(-1.5f,floor,1.64f),new Vector3(-1.5f,floor,3.14f),new Vector3(0,floor,3.14f)};
            laid=new Transform[7];
            for(int i=0;i<3;i++) laid[i]=Slab(spots[i],0);
            var pile=new Vector3(1.64f,Ground(1.64f,0),0);
            for(int i=0;i<4;i++) laid[3+i]=Slab(pile+new Vector3(0,.09f+.082f*i,0),2-i*1.5f);
            Physics.SyncTransforms();
            var top=laid[6];
            var goal=new Vector3(0,floor,1.64f);
            var corner=new Vector3(-.75f,floor,2.39f);
            void Second(float t)
            {
                // Beads along the joint, one after the other.
                float cycle=t/RobotModel.WeldTime;
                int k=FloorToInt(cycle);
                states[1]=new RobotState{Position=new(-2.05f,floor-.0f,2.39f),Heading=90,Ring=RobotRing.Working,Job=RobotJob.Weld,Share=cycle-k,Lamp=night,
                    Target=corner+new Vector3(-.12f+.24f*(k%3-1)*.9f,0,0),End=corner+new Vector3(.10f+.24f*(k%3-1)*.9f,0,0)};
            }
            float clock=0;
            IEnumerator Until(float seconds,Action<float> first,params (float at,string name)[] marks)
            {
                float t=0;
                int mark=0;
                while(t<seconds)
                {
                    first(t/seconds);
                    Second(clock);
                    Show();
                    yield return frames(1);
                    (t,clock)=(t+Time.deltaTime,clock+Time.deltaTime);
                    if(mark<marks.Length && t/seconds>=marks[mark].at) save(label+"-"+marks[mark++].name);
                }
            }
            RobotState One(float heading) => new(){Position=On(0,0),Heading=heading,Ring=RobotRing.Working,Lamp=night};
            Eye(night?new(3.2f,1.6f,4.6f):new(-3.3f,1.75f,-2.6f),new(-.2f,.45f,1.1f),52);
            yield return Until(1.5f,u=>states[0]=One(90));
            yield return Until(RobotModel.TakeTime,u=>
            {
                var s=One(90);
                (s.Job,s.Share,s.Target,s.Turn)=(RobotJob.Take,u,pile+new Vector3(0,.336f,0),2-3*1.5f);
                states[0]=s;
                if(u>=RobotModel.Lifted && top.gameObject.activeSelf) top.gameObject.SetActive(false);
            },(.16f,"take-1"),(.31f,"take-2"),(.45f,"take-3"),(.62f,"take-4"),(.80f,"take-5"),(.97f,"take-6"));
            yield return Until(1.6f,u=>
            {
                var s=One(90*(1-SmoothStep(0,1,u)));
                s.Laden=true;
                states[0]=s;
            },(.5f,"turn"));
            Eye(night?new(3.0f,1.3f,3.6f):new(2.9f,1.45f,3.9f),new(-.5f,.35f,1.4f),50);
            Transform down=null;
            yield return Until(RobotModel.LayTime,u=>
            {
                var s=One(0);
                (s.Job,s.Share,s.Target,s.Turn)=(RobotJob.Lay,u,goal,0);
                states[0]=s;
                if(u>=RobotModel.Laid && !down) down=Slab(goal,0);
            },(.12f,"lay-1"),(.33f,"lay-2"),(.50f,"lay-3"),(.66f,"lay-4"),(.785f,"lay-5"),(.90f,"lay-6"),(.99f,"lay-7"));
            Eye(new(.55f,.62f,3.35f),new(-.75f,.12f,2.35f),44);
            yield return Until(RobotModel.WeldTime*1.4f,u=>
            {
                var s=One(0);
                (s.Job,s.Target)=(RobotJob.Watch,corner);
                states[0]=s;
            },(.10f,"weld-1"),(.32f,"weld-2"),(.55f,"weld-3"),(.75f,"weld-4"),(.95f,"weld-5"));
            foreach(var slab in laid) UnityEngine.Object.Destroy(slab.gameObject);
            UnityEngine.Object.Destroy(down.gameObject);
            yield return Go(2);
        }

        static IEnumerator Drive()
        {
            // A kerb of one plate, a turn on the spot and a curve.
            var slab=Slab(On(0,1.2f,.07f),0);
            Physics.SyncTransforms();
            Eye(On(2.6f,.6f,.9f),On(0,.9f,.3f),46);
            float dt=1/30f;
            states[1]=Rest(-3,2,140,RobotRing.Resting);
            for(int i=0;i<150;i++)
            {
                float t=i*dt, z=-3.2f+1.2f*t;
                states[0]=Rest(0,z,0);
                Show();
                yield return frames(1);
                if(i is 78 or 88 or 98 or 118) save($"robo-kerb-{i:000}");
            }
            UnityEngine.Object.Destroy(slab.gameObject);
            Vector2 at=new(0,2.8f);
            float heading=0;
            for(int i=0;i<330;i++)
            {
                float turn=i<60?75:i<200?-24:0, speed=i<60?0:i<290?1.3f:0;
                heading+=turn*dt;
                at+=speed*dt*new Vector2(Sin(heading*Deg2Rad),Cos(heading*Deg2Rad));
                states[0]=Rest(at.x,at.y,heading);
                Show();
                yield return frames(1);
                if(i==40) Eye(On(at.x-1.4f,at.y+2.6f,1.2f),On(at.x,at.y,.3f),50);
                if(i==44) save("robo-spin");
                if(i==150) Eye(On(at.x+1.3f,at.y+2.5f,1.3f),On(at.x-.6f,at.y-1.2f,.1f),58);
                if(i==156) save("robo-curve");
            }
            Eye(On(at.x-1.5f,at.y-.9f,1.4f),On(at.x-2.2f,at.y-3.6f,0),58);
            yield return Go(20);
            save("robo-tracks");
            for(int i=0;i<66;i++)
            {
                var s=states[0];
                (s.Job,s.Share)=(RobotJob.Shake,i/66f);
                states[0]=s;
                if(i==0) Eye(On(at.x+2,at.y+1.6f,1.1f),On(at.x,at.y,.45f),46);
                Show();
                yield return frames(1);
                if(i is 14 or 26) save($"robo-shake-{i}");
            }
        }

        static IEnumerator Rise()
        {
            states[1]=Rest(-3,2,140,RobotRing.Resting);
            Eye(On(1.0f,4.2f,1.3f),On(.5f,0,.4f),46);
            for(int i=0;i<200;i++)
            {
                var s=Rest(0,0,0,RobotRing.Help);
                float u=Clamp01((i-20)/180f);
                (s.Fallen,s.Job,s.Share)=(90,i<20?RobotJob.Rest:RobotJob.Rise,u);
                states[0]=s;
                Show();
                yield return frames(1);
                if(i is 18 or 60 or 95 or 120 or 145 or 170 or 198) save($"robo-rise-{i:000}");
            }
        }
    }
}
#endif
