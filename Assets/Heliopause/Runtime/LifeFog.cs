using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class LifeFrost
    {
        readonly HearthSteam fog=new();
        readonly Matrix4x4[] flakes=new Matrix4x4[36];

        void NightFog()
        {
            if(game.Sun.Direction.y>=0) return;
            foreach(var lake in lakes)
            {
                var tide=lake.Tide(BinarySystem.Time);
                var row=lake.Angles(tide.SetOut);
                int first=tide.SetOut?lake.Mouths.Length-row.Length:0;
                // Cold fog lies in the lowest ground of the shore and the rises stand out of it.
                var low=lake.Mouths[first];
                for(int i=1;i<row.Length;i++) if(lake.Mouths[first+i].Height<low.Height) low=lake.Mouths[first+i];
                var centre=Root(low.East,low.North,low.Height+.6f);
                float radius=Clamp(.4f*lake.Width,100,250);
                fog.Draw(centre,turn,0,0,low.Index,BinarySystem.Time,new Vector3(0,tide.Draught,radius));
            }
        }

        void MouthFog(LifeLake lake,in LifeLake.Mouth m,Vector3 root,float distance)
        {
            var tide=lake.Tide(BinarySystem.Time);
            if(!tide.Out(m.Set))
            {
                if(distance<60) DrawIn(m,root,tide.Draught);
                return;
            }
            if(game.Sun.Direction.y<0 || game.weather.LocalAir.SurfaceWind.sqrMagnitude>=4) return;
            float flow=tide.Draught;
            fog.Draw(root,turn,flow,0,m.Index,BinarySystem.Time,new Vector3(.6f+.6f*flow,.42f*flow,0));
        }

        // A few splinters of the collar skitter over the live snow. Fade at both
        // ends of the path so rewinding the clock needs no particle history.
        void DrawIn(in LifeLake.Mouth m,Vector3 root,float flow)
        {
            int count=0;
            for(int i=0;i<flakes.Length;i++)
            {
                float angle=2*PI*OceanWorld.Hash(unchecked(m.Seed+(uint)i*0x9e3779b9u));
                float t=(float)((BinarySystem.Time/(7+i%5)+i*.618034)%1);
                float radius=(m.Tower?1.3f:.6f)+3*(1-t);
                float x=radius*Cos(angle),z=radius*Sin(angle);
                if(!OceanWorld.TryFloor(m.East+x,m.North+z,out float y)) continue;
                float size=.11f*flow*Clamp01(8*Min(t,1-t));
                var p=root+turn*new Vector3(x,y-m.Height+.025f+.045f*Abs(Sin(15*t+angle)),z);
                // They rock but stay upright: the normals of the frost are lit from above.
                float rock=14*t+angle;
                flakes[count++]=Matrix4x4.TRS(p,turn*Quaternion.Euler(22*Sin(rock),720*t,22*Cos(rock)),Vector3.one*size);
            }
            if(count==0) return;
            var look=new RenderParams(crystal) { layer=Sightlines.Landscape,shadowCastingMode=ShadowCastingMode.Off };
            Graphics.RenderMeshInstanced(look,forms[0],0,flakes,count);
        }
    }
}
