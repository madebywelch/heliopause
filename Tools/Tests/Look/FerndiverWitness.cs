using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal Vector3 DiverSite(Vector3 eyeWay, Vector3 fallback)
        {
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var layer=layers[3];
            float best=-1000;
            foreach(var patch in layer.patches)
            for(int i=0;i<patch.count;i++)
            {
                var plant=patch.plants[i];
                var root=plant.root+new Vector3((float)(patch.x*(double)layer.side-game.Latitude*OceanWorld.Radius),-game.Local.Position.y,(float)(patch.z*(double)layer.side-game.SurfaceAngle*OceanWorld.Radius));
                if(root.magnitude<20 || root.magnitude>42 || plant.bloom) continue;
                var point=inv*root;
                if((point+eyeWay*24).magnitude<16) continue;
                float score=-Mathf.Abs(plant.scale-.65f)-.008f*root.magnitude;
                if(score<=best) continue;
                var eye=point+eyeWay*23;
                var w=game.Rotation*eye;
                if(!OceanWorld.TryFloor(game.Latitude*OceanWorld.Radius+w.x,game.SurfaceAngle*OceanWorld.Radius+w.z,out float floor)) continue;
                eye+=up*(floor-game.Local.Position.y-w.y+1.65f);
                if(Physics.Linecast(point+up*.32f,eye) || Physics.CheckSphere(point+up*.55f,.38f)) continue;
                score-=Mathf.Abs(Vector3.Dot(up,eye-point)-1.9f)*.14f;
                if(score>best) { best=score; fallback=point; }
            }
            return fallback;
        }
    }

    public sealed partial class FaunaField
    {
        internal void StartDiver(Vector3 point,Vector3 way)
        {
            while(Count>0) Remove(Count-1);
            var w=game.Rotation*point;
            var side=game.Rotation*way;
            double x=east+w.x,z=north+w.z;
            Support(x,z,out var y,out var up);
            var p=new FaunaContact{Id=77,Herd=77,Species=FaunaKinds.Ferndiver,Scale=.5f,FullScale=.5f,AgeYears=5,LifespanYears=12,Maturity=1,PaceFactor=1,Vitality=1};
            for(uint key=77;key<240;key++)
            {
                ShyPlan(key,1,x,z,LifeClock.Now,5,out double e,out double n,out var act);
                if(act!=FaunaAct.Walk || Vector2.Dot(new Vector2((float)(e-x),(float)(n-z)).normalized,new Vector2(side.x,side.z))<.94f) continue;
                p.Herd=key;
                break;
            }
            Introduce(p,x,z,y,up,Mathf.Atan2(side.x,side.z));
        }
        internal void StartWatcher(Vector3 point,Vector3 way,int species)
        {
            while(Count>0) Remove(Count-1);
            var w=game.Rotation*point;
            var facing=game.Rotation*way;
            double x=east+w.x,z=north+w.z;
            Support(x,z,out var y,out var up);
            var p=new FaunaContact{Id=904,Herd=904,Species=species,Scale=1,FullScale=1,
                Age=FaunaAge.Adult,AgeYears=5,LifespanYears=12,Maturity=1,PaceFactor=1,Vitality=1};
            Introduce(p,x,z,y,up,Mathf.Atan2(facing.x,facing.z));
        }

        internal FaunaContact WalkerStep(Vector3 feet,float dt)
        {
            walking=true; pilot=game.Rotation*feet; avoid=visitors=0; searches=2;
            Listen(dt);
            if(animals[0].pose.Species!=FaunaKinds.Ferndiver)
            {
                Muster(dt);
                Sense(dt);
                animals[0].pose.Alert=animals[0].mind.flee;
                if(animals[0].pose.Predator) PerceiveHunters(dt);
                herd.Prepare(this,dt);
            }
            Decide(0,dt);
            Move(0,dt);
            ref var a=ref animals[0];
            ref var p=ref a.pose;
            p.Position=inverse*Relative(p.East,p.North,a.ground);
            var up=Lean(a.slope,p.Species);
            p.Normal=inverse*up; p.Up=inverse*Vector3.up;
            var forward=Vector3.ProjectOnPlane(new Vector3(p.Direction.x,0,p.Direction.y),up).normalized;
            p.Forward=inverse*forward;
            FaunaSight.Advance(ref p,a.heading,false,new FaunaBeat(LifeClock.Now,dt));
            PlantFeet(ref a,up,forward,dt);
            flora.Brush(this,dt);
            return p;
        }
    }
}
