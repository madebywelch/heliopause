using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        BreathCloud breathCloud;

        float Condensation(bool outside)
        {
            if(!outside)
                return Atmosphere.Pressure(AirRoom)<6 ? 0 : InverseLerp(10,-18,Atmosphere.Celsius(AirRoom));
            if(HomeRoom is { } room)
                return room.Pressure<6 ? 0 : InverseLerp(10,-18,(float)room.Celsius);
            return InOrbit || !OceanWorld.HasAir(OceanWorld.World) || AmbientPressure<6 ? 0 :
                InverseLerp(10,-18,Elements.Open);
        }

        internal void Exhale(BubbleHelmet face,float flow,Vector3 velocity,bool outside,float dt,ref float pending)
        {
            float cold=Condensation(outside);
            if(cold<=0) return;
            float force=Clamp01(Sqrt(flow*.5f));
            pending+=Min(dt,.15f)*22*force;
            if(pending<1) return;
            bool open=outside && HomeRoom==null;
            var inverse=Quaternion.Inverse(Rotation);
            var up=open ? inverse*Vector3.up : Vector3.up;
            var wind=open ? inverse*weather.LocalAir.SurfaceWind*.12f : Vector3.zero;
            float life=1+cold*(open ? 1+Squall.Humidity(OceanWorld.World) : 1.5f);
            var jet=velocity+face.Exhale*(1.8f+1.7f*force);
            breathCloud??=new BreathCloud();
            while(pending>=1)
            {
                pending--;
                breathCloud.Add(face.Mouth,jet,wind+up*.105f,life,cold*Lerp(.52f,1,force));
            }
        }
    }

    // One batch for all mouths. Positions stay in the same metres as the
    // deck and terrain even when a wearer turns, leaves or changes suit.
    internal sealed class BreathCloud
    {
        const int Limit=128;
        struct Puff
        {
            internal Vector3 Start,Jet,Drift;
            internal float Age,Life,Strength,Seed;
        }

        readonly Puff[] puffs=new Puff[Limit];
        readonly Vector4[] centres=new Vector4[Limit], shapes=new Vector4[Limit];
        readonly Material material=new(Resources.Load<Shader>("BreathCloud")) { hideFlags=HideFlags.HideAndDontSave };
        readonly MaterialPropertyBlock props=new();
        int count,sequence;

        internal void Add(Vector3 mouth,Vector3 jet,Vector3 drift,float life,float strength)
        {
            if(count==Limit) return;
            sequence=(sequence+1)%1024;
            float seed=sequence*2.4f;
            var scatter=new Vector3(Sin(seed),Cos(1.7f*seed),Cos(seed));
            puffs[count++]=new Puff { Start=mouth,Jet=jet+scatter*.43f,Drift=drift+scatter*.067f,
                Life=life,Strength=strength,Seed=seed };
        }

        internal void Draw(float dt)
        {
            Bounds bounds=default;
            for(int i=0;i<count;i++)
            {
                ref var puff=ref puffs[i];
                float t=puff.Age+=dt;
                if(t>=puff.Life)
                {
                    puff=puffs[--count];
                    i--;
                    continue;
                }
                // Integrate exponential drag towards the surrounding air.
                float travel=(1-Exp(-4.6f*t))/4.6f;
                var p=puff.Start+puff.Jet*travel+puff.Drift*(t-travel);
                if(i==0) bounds=new Bounds(p,Vector3.zero);
                else bounds.Encapsulate(p);
                centres[i]=new Vector4(p.x,p.y,p.z,.025f+.135f*Sqrt(t));
                shapes[i]=new Vector4(.27f*puff.Strength*(1-SmoothStep(0,1,t/puff.Life)),puff.Seed+t*2,t,0);
            }
            if(count==0) return;
            bounds.Expand(.6f);
            props.SetVectorArray("_Centres",centres);
            props.SetVectorArray("_Shapes",shapes);
            var draw=new RenderParams(material) { matProps=props,worldBounds=bounds,
                shadowCastingMode=ShadowCastingMode.Off };
            Graphics.RenderPrimitives(draw,MeshTopology.Triangles,6,count);
        }

        internal void Dispose() => Object.Destroy(material);
    }
}
