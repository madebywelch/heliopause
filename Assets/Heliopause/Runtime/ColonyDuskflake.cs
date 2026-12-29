using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal sealed partial class ColonyField
    {
        readonly List<LifeTown> chimneys=new();
        Material silver;
        MaterialPropertyBlock flight;

        // The weather clock is shared separately from the sun. Sample the
        // chimney itself so two visitors on opposite slopes see the same lean.
        internal int Duskflakes()
        {
            int drawn=0;
            double now=BinarySystem.Time;
            var eye=game.eyes.transform.position;
            var turn=Quaternion.Inverse(game.Rotation);
            foreach(var town in chimneys)
            {
                if(!town.Alive) continue;
                var day=WorldClimate.DayAt(Ochre,town.East/Radius,town.North/Radius,town.Height,now);
                if(day.Sunlit || day.Now<=12 || day.Now>45) continue;
                float open=PanewortPlant.Opening((day.Length-day.Sunrise)/3600);
                if(open<=0) continue;
                var wind=game.weather.Airflow.Front(town.East/Radius,town.North/Radius).SurfaceWind;
                if(wind.sqrMagnitude>16 || !Heart(town,out var heart)) continue;
                var mouth=heart.MultiplyPoint3x4(Vector3.up*.39f);
                float range=Vector3.Distance(mouth,eye);
                if(range>=260) continue;
                float rise=Mathf.Clamp01((float)(day.Length-day.Sunset)/60);
                float warmth=Mathf.InverseLerp(12,14,day.Now);
                int adults=LifeTown.Brood(town.Scraps);
                int count=Mathf.FloorToInt(Mathf.Min(300,adults)*open*rise*warmth);
                if(count==0) continue;
                if(!silver) silver=new Material(Resources.Load<Shader>("LifeDuskflake"));
                flight??=new MaterialPropertyBlock();
                flight.SetMatrix("_Chimney",Matrix4x4.TRS(mouth,turn,Vector3.one));
                flight.SetVector("_Flight",new Vector4(wind.x,wind.z,(float)(now%64),Hash(town.Seed)));
                flight.SetFloat("_Visibility",Mathf.InverseLerp(260,215,range));
                var draw=new RenderParams(silver) {layer=Sightlines.Landscape,matProps=flight,
                    worldBounds=new Bounds(mouth+turn*Vector3.up*2.8f,Vector3.one*9),
                    shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false};
                Graphics.RenderPrimitives(draw,MeshTopology.Triangles,6,count);
                drawn+=count;
            }
            return drawn;
        }
    }
}
