using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The foot and the bark of large Tidewillows: by day from two metres and from
    // a few paces, then at night from nine metres in a beam like the hand lamp's.
    public static partial class LookViews
    {
        [LookView("willow-foot")]
        static IEnumerator WillowFoot(Vector3 spot,Vector3 light) => WillowStand(false);

        [LookView("willow-rain")]
        static IEnumerator WillowRain(Vector3 spot,Vector3 light) => WillowStand(true);

        static IEnumerator WillowStand(bool rain)
        {
            Helmet(false);
            HideShip(true);
            bool Wood(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return normal.y>.97f && bed.Suitable(0) && bed.Wooded>.5f && bed.Glade<.5f;
            }
            double east=0,north=0;
            yield return Settle(9,Wood,0,6,(x,z)=>(east,north)=(x,z));
            var plants=game.weather.GetComponent<FloraField>();
            IEnumerator Grow()
            {
                for(int frame=0;frame<90;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);
            }
            if(rain && !game.weather.DebugPanel.Set(game,WeatherPreset.Rain))
                throw new InvalidOperationException("Rain unavailable in the wood.");
            yield return Grow();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var trees=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                .Where(t=>t.field==plants && t.shape.enabled && t.transform.position.magnitude<45)
                .OrderByDescending(t=>t.transform.lossyScale.y).ToArray();
            if(trees.Length==0) throw new InvalidOperationException("No standing trees in the wood.");
            var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
            sun=Quaternion.Inverse(game.Rotation)*sun;
            (Vector3 root,Vector3 way) Stand(int i,float far)
            {
                var root=trees[i].transform.position;
                // No other trunk near the eye, and the sun from behind one shoulder.
                var way=Enumerable.Range(0,24)
                    .Select(k=>Vector3.ProjectOnPlane(Quaternion.AngleAxis(15*k,up)*game.transform.right,up).normalized)
                    .OrderByDescending(w=>Mathf.Min(3,trees.Where(t=>t!=trees[i])
                        .Select(t=>Vector3.Distance(t.transform.position,root+w*far)).DefaultIfEmpty(9).Min())-Mathf.Abs(Vector3.Dot(w,sun)-.6f))
                    .First();
                return (root,way);
            }
            IEnumerator Shoot(string label,int i,float far,float aim,float fov)
            {
                var (root,way)=Stand(i,far);
                var eye=root+way*far+up*1.7f;
                game.eyes.transform.position=eye;
                // The litter of a new eye point lies down over a few frames.
                for(int frame=0;frame<60;frame++) { plants.Refresh(true); yield return Frames(1); }
                Log($"{label} root {root:F2} scale {trees[i].transform.lossyScale.y:F2}");
                yield return Still(label,eye,root+up*aim,up,fov);
            }
            if(rain)
            {
                yield return Shoot("willow-rain",0,3.4f,-.35f,64);
                yield break;
            }
            yield return Shoot("willow-foot-near",0,2,.55f,68);
            yield return Shoot("willow-foot-second",Mathf.Min(1,trees.Length-1),2,.9f,68);
            yield return Shoot("willow-foot-paces",0,5.5f,1.1f,62);

            double midnight=0;
            float lowest=2;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
            {
                float high=SolarSystem.Surface(OceanWorld.World,east/OceanWorld.Radius,north/OceanWorld.Radius,0,t).Direction.y;
                if(high<lowest) (lowest,midnight)=(high,t);
            }
            BinarySystem.Reset(midnight);
            yield return Grow();
            trees=trees.Where(t=>t && t.shape.enabled).ToArray();
            if(trees.Length==0) throw new InvalidOperationException("The wood is gone at night.");
            // As Wares.Dim sets the hand lamp at this distance.
            var lamp=new GameObject("Hand lamp beam").AddComponent<Light>();
            lamp.transform.SetParent(game.eyes.transform,false);
            lamp.transform.localPosition=new Vector3(.25f,-.25f,.4f);
            lamp.type=LightType.Spot;
            lamp.range=60;
            lamp.spotAngle=74;
            lamp.innerSpotAngle=12;
            lamp.intensity=260;
            lamp.color=new Color(1,.94f,.84f);
            lamp.shadows=LightShadows.Soft;
            yield return Shoot("willow-foot-lamp",0,9,1.1f,62);
            UnityEngine.Object.DestroyImmediate(lamp.gameObject);
            HideShip(false);
            game.enabled=true;
        }
    }
}
