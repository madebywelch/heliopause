using System;
using UnityEngine;

namespace Heliopause
{
    // Interpolate fixed surveys. Moving the grid by a cell preserves the
    // shared edge, including when the two sides disagree about condensation.
    sealed class WeatherFog
    {
        const int Step=48;
        readonly (int x,int z,WorldClimate.OchreAir air)[] sites=new (int,int,WorldClimate.OchreAir)[4];
        uint seed;

        Vector2 Sample(int x,int z,double seconds)
        {
            ref var site=ref sites[(x&1)+2*(z&1)];
            if(site.air==null || site.x!=x || site.z!=z)
                site=(x,z,new WorldClimate.OchreAir(x*Step,z*Step));
            float density=site.air.At(BinarySystem.Time,seconds).FogDensity;
            return new Vector2(density,density*site.air.Floor);
        }

        internal void Upload(Expedition game,double east,double north,float height,float altitude,bool roofed)
        {
            Vector4 bank=default;
            if(OceanWorld.World==OceanWorld.Ochre && altitude<300 && !roofed)
            {
                uint current=OceanWorld.Seed(OceanWorld.World);
                if(current!=seed) { Array.Clear(sites,0,sites.Length); seed=current; }
                int x=(int)Math.Floor(east/Step),z=(int)Math.Floor(north/Step);
                float u=(float)(east/Step-x),v=(float)(north/Step-z);
                double t=game.weather.Airflow.Seconds;
                var fog=Vector2.Lerp(Vector2.Lerp(Sample(x,z,t),Sample(x+1,z,t),u),
                    Vector2.Lerp(Sample(x,z+1,t),Sample(x+1,z+1,t),u),v);
                if(fog.x>0)
                {
                    float floor=fog.y/fog.x;
                    float fade=Mathf.Clamp01((300-altitude)/120);
                    bank=new Vector4(fog.x*fade,height-floor,game.Outside && game.Tools?.Current==Inventory.Tool.Lamp ? 1 : 0,0);
                }
            }
            Shader.SetGlobalVector("_PanFog",bank);
        }
    }
}
