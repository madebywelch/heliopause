using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-pasture")]
        static IEnumerator Pasture(Vector3 spot,Vector3 light)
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
                if(!field.AimSedge(east+.38*i,north+.38*j,out var candidate,out _) || candidate.size<=lift.size) continue;
                lift=candidate;
            }
            if(lift.kind==0) throw new InvalidOperationException("No Ribbon Sedge in walking range");
            Vector3 At((int,int,int) site)
            {
                FloraField.SedgePoint(site,out double e,out double n);
                return Place(e,n,OceanWorld.Height(e,n));
            }
            var source=At(lift.Bed);
            field.MoveSedge(lift);
            if(!field.InHand(out _)) throw new InvalidOperationException("No lifted root");
            yield return Frames(12);
            yield return Still("pasture-gap",source+up*.77f-ahead*.69f,source+up*.035f,up,48);
            var eye=game.eyes.transform;
            eye.rotation=Quaternion.LookRotation(ahead-up*.26f,up);
            game.eyes.fieldOfView=62;
            for(int i=0;i<32;i++) { game.Tools.Tick(1f/30); yield return Frames(1); }
            if(!Part<Transform>(game.Tools,"sod").gameObject.activeInHierarchy)
                throw new InvalidOperationException("The plug is missing from the glove");
            Save("pasture-carry");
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
            var bed=At(set.Bed);
            yield return Still("pasture-set",bed+up*.49f-ahead*.87f+side*.16f,bed+up*.19f,up,43);
            game.enabled=true;
        }
    }
}
