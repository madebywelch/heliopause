using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Lows in the middle latitudes of every world and the bands the wind draws.
    // Synoptic.hlsl lays the same ones out for the clouds.
    static class Synoptic
    {
        const int Lows=8;
        static readonly int Axes=Shader.PropertyToID("_Low"), Trades=Shader.PropertyToID("_Trade");

        static float Hash(int world,int i,int channel) => SiteSeed(world,i,300+channel)*(1f/4294967296f);

        static float Fade(float from,float to,float v)
        {
            float t=Mathf.Clamp01((v-from)/(to-from));
            return t*t*(3-2*t);
        }

        // Four to a hemisphere, spaced so that none ever touches another, and far
        // enough from the equator that no landing site lies under one.
        static (float latitude,float reach) Belt(int world,int i) =>
            ((i%2==0 ? 1 : -1)*(.56f+.26f*Hash(world,i,0)),.23f+.09f*Hash(world,i,1));

        static Vector4 Low(int world,int i,float latitude,float reach,double seconds)
        {
            double angle=2*System.Math.PI*((i/2+.5*(i%2)+.26*Hash(world,i,2))/(Lows/2))+seconds*.0000052;
            float c=Mathf.Cos(latitude);
            return new Vector4(Mathf.Sin(latitude),c*(float)System.Math.Cos(angle),c*(float)System.Math.Sin(angle),
                latitude>0 ? reach : -reach);
        }

        internal static void Upload(float seconds)
        {
            for(int world=0;world<WorldCount;world++)
            {
                for(int i=0;i<Lows;i++)
                {
                    var (latitude,reach)=Belt(world,i);
                    axes[world*Lows+i]=Low(world,i,latitude,reach,seconds);
                }
                trades[world]=Squall.Flow(world).normalized;
            }
            Shader.SetGlobalVectorArray(Axes,axes);
            Shader.SetGlobalVectorArray(Trades,trades);
        }
        static readonly Vector4[] axes=new Vector4[WorldCount*Lows], trades=new Vector4[WorldCount];

        internal static (Vector3 shift,float wet) Around(int world,Vector3 up,Vector3 layer,float seconds)
        {
            for(int i=0;i<Lows;i++)
            {
                var (latitude,reach)=Belt(world,i);
                // Most of the world is under none. Leave before the costly part.
                if(Mathf.Abs(up.x-Mathf.Sin(latitude))>=reach) continue;
                var low=Low(world,i,latitude,reach,seconds);
                Vector3 axis=low, d=up-axis;
                float r=d.magnitude/reach;
                if(r>=1) continue;
                var north=new Vector3(0,-axis.z,axis.y).normalized;
                var east=Vector3.Cross(axis,north);
                float turn=Mathf.Sign(low.w), spin=1-Fade(0,1,r), twist=turn*3.6f*spin*spin;
                var plane=d-axis*Vector3.Dot(d,axis);
                float u=turn*Mathf.Atan2(Vector3.Dot(d,north),Vector3.Dot(d,east)+1e-10f)+3.1f*Mathf.Log(r+.07f);
                u+=2.3f*(Noise(layer*.0000083f)-.5f)+2.4f*(Noise(layer*.000029f)-.5f)+1.5f*(Noise(layer*.000107f)-.5f);
                float edge=1-Fade(.55f,1,r), eye=Fade(.03f,.16f,r);
                float wet=edge*eye*(.34f*Fade(.05f,.95f,Mathf.Cos(u))-.36f*Fade(.10f,.95f,Mathf.Cos(u-2.1f)))+.14f*(1-Fade(.05f,.24f,r));
                return (plane*(Mathf.Cos(twist)-1)+Vector3.Cross(axis,plane)*Mathf.Sin(twist),wet);
            }
            return default;
        }

        internal static float Weave(int world,Vector3 p,float band,Vector3 location)
        {
            // The first landing sites of every world keep the weather they were chosen for.
            float abroad=Fade(140000,320000,location.magnitude);
            // Around the landing on Vesper lie banks some 45 km wide, see Banks in Synoptic.hlsl.
            float homeward=world==0 ? Fade(6000,30000,location.magnitude)*(1-abroad) : 0;
            if(abroad<=0 && homeward<=0) return 0;
            var wind=Squall.Flow(world).normalized;
            var q=p-wind*(.62f*Vector3.Dot(p,wind));
            float banks=homeward>0 ? homeward*(1.3f*(Noise(RotateBand(q)*.000022f+new Vector3(31,7,13)+Vector3.one*(band*.6f))-.5f)-.07f) : 0;
            if(abroad<=0) return banks;
            float basin=Noise(RotateBand(p)*.00000074f+new Vector3(17,3,29));
            float swell=Noise(q*.0000021f+Vector3.one*(basin*1.3f));
            float front=1-Fade(.02f,.11f,Mathf.Abs(Noise(RotateBand(q)*.0000013f+new Vector3(5,41,11)+Vector3.one*(swell*.9f))-.5f));
            float fray=Noise(RotateBand(q)*.0000115f+Vector3.one*(band*1.9f));
            float wet=.71f*(basin-.5f)+.30f*(swell-.5f)+.16f*(front-.28f)+.22f*(fray-.5f)+.18f*Squall.Humidity(world)-.144f;
            if(world==0) wet+=.60f*(basin-.5f)+.22f*(front-.5f)-.12f*(fray-.5f);
            return abroad*wet+banks;
        }
    }
}
