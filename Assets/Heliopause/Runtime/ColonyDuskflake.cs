using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal sealed partial class ColonyField
    {
        readonly List<LifeTown> chimneys=new();
        readonly Dictionary<uint,DuskflakeSwarm> swarms=new();
        readonly List<uint> silent=new();
        // Shader arrays keep the length they are first set with.
        readonly Vector4[] climb=new Vector4[DuskflakeSwarm.Most],spots=new Vector4[DuskflakeSwarm.Most],ways=new Vector4[DuskflakeSwarm.Most];
        Material silver,plume;
        MaterialPropertyBlock flight,visit;
        static readonly Func<double,double,bool> Gone=(x,z) => FloraField.Scoured(x,z) || Homes.Overgrown(Ochre,x,z,2);

        internal bool TrySwarm(LifeTown town,out DuskflakeSwarm swarm) => swarms.TryGetValue(town.Seed,out swarm);

        // The weather clock is shared separately from the sun. Sample the
        // chimney itself so two visitors on opposite slopes see the same lean.
        internal int Duskflakes()
        {
            int drawn=0;
            double now=BinarySystem.Time;
            var eye=game.eyes.transform.position;
            var turn=Quaternion.Inverse(game.Rotation);
            if(swarms.Count>chimneys.Count)
            {
                silent.Clear();
                foreach(var (key,swarm) in swarms) if(!chimneys.Contains(swarm.Town)) silent.Add(key);
                foreach(uint key in silent) swarms.Remove(key);
            }
            foreach(var town in chimneys)
            {
                if(!town.Alive) continue;
                if(!swarms.TryGetValue(town.Seed,out var swarm) || swarm.Town!=town)
                    swarms[town.Seed]=swarm=new DuskflakeSwarm(town,game.weather.GetComponent<FloraField>().tread);
                if(!swarm.Evening(now,game.weather.Airflow.SeaTime) || !swarm.Scan(6) || swarm.Count==0) continue;
                swarm.Look(Gone);
                var blow=game.weather.Airflow.Front(town.East/Radius,town.North/Radius).SurfaceWind;
                var wind=new Vector2(blow.x,blow.z);
                if(wind.sqrMagnitude>16 || !Dry(town.East,town.North,out float y,out var up)) continue;
                var vent=up*.39f+Vector3.up*(y-town.Height);
                var middle=Surface(town.East,town.North,town.Height,Vector3.up,game).GetPosition();
                var mouth=middle+turn*vent;
                float range=Vector3.Distance(mouth,eye);
                if(range>=260) continue;
                bool close=range<110;
                int over=0,among=0;
                for(int k=0;k<swarm.Count;k++)
                {
                    var flake=swarm.At(k,now,vent,wind,beams.AsSpan(0,lamps));
                    float alpha=flake.Alpha*swarm.Calm(k,wind.magnitude);
                    if(alpha<=0) continue;
                    if(flake.Place==DuskflakeSwarm.Place.Flower) swarm.Visit(k);
                    if(flake.Place==DuskflakeSwarm.Place.Column) climb[over++]=new Vector4(k,alpha,0,0);
                    else if(close)
                    {
                        spots[among]=new Vector4(flake.At.x,flake.At.y,flake.At.z,alpha);
                        ways[among++]=new Vector4(flake.Way.x,flake.Way.y,flake.Way.z,flake.Still+2*k);
                    }
                }
                if(over>0)
                {
                    if(!silver) silver=new Material(Resources.Load<Shader>("LifeDuskflake"));
                    flight??=new MaterialPropertyBlock();
                    flight.SetMatrix("_Chimney",Matrix4x4.TRS(mouth,turn,Vector3.one));
                    flight.SetVector("_Flight",new Vector4(wind.x,wind.y,(float)(now%64),Hash(town.Seed)));
                    flight.SetFloat("_Visibility",Mathf.InverseLerp(260,215,range));
                    flight.SetVectorArray("_Climb",climb);
                    Cloud(silver,flight,new Bounds(mouth+turn*Vector3.up*2.8f,Vector3.one*9),6,over);
                }
                if(among>0)
                {
                    if(!plume) plume=new Material(Resources.Load<Shader>("LifeDuskflakeWing"));
                    visit??=new MaterialPropertyBlock();
                    visit.SetMatrix("_Town",Matrix4x4.TRS(middle,turn,Vector3.one));
                    visit.SetVector("_Beat",new Vector4((float)(now%64),Mathf.InverseLerp(110,85,range),0,0));
                    visit.SetVectorArray("_Spot",spots);
                    visit.SetVectorArray("_Way",ways);
                    Cloud(plume,visit,new Bounds(mouth,Vector3.one*(2*town.Radius+12)),18,among);
                }
                drawn+=over+among;
            }
            return drawn;
        }

        static void Cloud(Material material,MaterialPropertyBlock props,Bounds bounds,int corners,int count)
        {
            var draw=new RenderParams(material) {layer=Sightlines.Landscape,matProps=props,worldBounds=bounds,
                shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false};
            Graphics.RenderPrimitives(draw,MeshTopology.Triangles,corners,count);
        }
    }
}
