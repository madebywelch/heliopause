using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal readonly struct FloatingPlate
        {
            internal readonly double x,z;
            internal readonly float level,radius,turn;
            internal readonly Vector2 lee;
            internal FloatingPlate(double x,double z,float level,float radius,float turn,Vector2 lee) =>
                (this.x,this.z,this.level,this.radius,this.turn,this.lee)=(x,z,level,radius,turn,lee);
        }

        internal readonly List<FloatingPlate> plates=new();
        readonly List<Matrix4x4> platePoses=new();
        Mesh plateLeaf;
        Material plateSkin;

        // A low reach with open salt water nearby. The highest wet sample
        // gives the upstream direction even where the last few metres are flat.
        internal static bool PlateMouth(double x,double z,out Vector2 downstream)
        {
            downstream=default;
            bool sea=false;
            float highest=0;
            // Adjacent rocks share cached contact vertices.
            int e=(int)System.Math.Round(x/16)*16,n=(int)System.Math.Round(z/16)*16;
            for(int i=0;i<8;i++)
            {
                float a=i*Mathf.PI/4;
                var way=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                for(int r=24;r<=96;r*=2)
                {
                    int dx=Mathf.RoundToInt(r*way.x/Spacing)*Spacing;
                    int dz=Mathf.RoundToInt(r*way.y/Spacing)*Spacing;
                    var p=ReliefMap.RiverPoint(e+dx,n+dz);
                    if(p.x>=p.y-OpenOcean.Draft-.2f) continue;
                    if(p.y==0) sea=true;
                    if(p.y<=highest) continue;
                    highest=p.y;
                    downstream=-way;
                }
            }
            return sea && highest>0;
        }

        void Raft(double x,double z,float rock,float bed,float level,uint state)
        {
            if(level>3 || bed-level is < -2 or > 1 || level-bed>rock*1.4f ||
                !PlateMouth(x,z,out var lee)) return;
            float start=Mathf.Atan2(lee.y,lee.x)+(Draw(ref state)-.5f)*.8f;
            float reach=1.72f*rock+.56f;
            int count=5+(int)(5*Draw(ref state));
            for(int i=0;i<count;i++)
            {
                // Two staggered rows across the wake, with younger leaves outside.
                float a=start+((i%5)-2+(i>=5?.5f:0)+.24f*Draw(ref state))*.76f/reach;
                float d=reach+(i>=5?.68f:0)+.23f*Draw(ref state);
                float radius=(.29f+.19f*Draw(ref state))*(i>=5?.77f:1);
                float turn=360*Draw(ref state);
                double u=x+d*Mathf.Cos(a),v=z+d*Mathf.Sin(a);
                if(!TryFloor(u,v,out float bottom)) continue;
                float stage=Waterline(u,v),water=stage-OpenOcean.Draft;
                if(water-bottom is <.22f or >2 || !QuietMargin(u,v,stage) ||
                    stage==0 && Coast(u,v).y>.25f || OverlapsRock(u,v,radius) ||
                    DryPit(u,v) || GroundLedger.Disturbed(u,v)) continue;
                if(Habitat.Sample(u,v,bottom,Vector3.up).Zone.Celsius<=1) continue;
                plates.Add(new FloatingPlate(u,v,water,radius,turn,lee));
            }
        }

        // A slightly cupped peltate leaf. The radial folds carry the pale
        // veins out from the gold attachment to a narrow lifted rim.
        static Mesh PlateLeaf()
        {
            var points=new List<Vector3>();
            var colors=new List<Color>();
            var uv=new List<Vector2>();
            var faces=new List<int>();
            void Add(Vector3 p,Color tint)
            {
                points.Add(p);
                colors.Add(tint);
                uv.Add(Vector2.right); // FoldrayNest's vertex-coloured blade surface
            }
            const int sides=48;
            var gold=new Color(.78f,.42f,.045f);
            Add(Vector3.up*.035f,gold);
            for(int ring=0;ring<5;ring++)
            for(int i=0;i<sides;i++)
            {
                bool vein=i%4==0;
                float a=(i+(i%4==1?-.87f:i%4==3?.87f:0))*2*Mathf.PI/sides;
                float wave=.024f*Mathf.Sin(3*a)+.012f*Mathf.Sin(7*a);
                float r=ring switch {0=>.16f,1=>.19f,2=>.93f,3=>1,_=>.99f};
                float y=ring switch {0=>.016f,1=>.008f,2=>.02f,3=>.057f,_=>.016f};
                var tint=ring switch
                {
                    0=>gold, 3=>new Color(.26f,.42f,.085f), 4=>new Color(.035f,.10f,.04f),
                    _=>vein ? new Color(.47f,.56f,.12f) : Color.Lerp(new Color(.042f,.19f,.092f),
                        new Color(.12f,.36f,.13f),.5f+.5f*Mathf.Sin(5*a))
                };
                float edge=r*(1+wave);
                Add(new Vector3(edge*Mathf.Sin(a),y+r*wave+(vein?.008f:0),edge*Mathf.Cos(a)),tint);
                int b=1+ring*sides+i,c=1+ring*sides+(i+1)%sides;
                int prev=ring==0?0:b-sides;
                faces.Add(prev); faces.Add(b); faces.Add(c);
                if(ring==0) continue;
                faces.Add(prev); faces.Add(c); faces.Add(c-sides);
            }
            int centre=points.Count;
            Add(Vector3.down*.022f,new Color(.085f,.145f,.042f));
            for(int i=0;i<sides;i++)
            {
                faces.Add(centre);
                faces.Add(centre-sides+(i+1)%sides);
                faces.Add(centre-sides+i);
            }
            var mesh=new Mesh{name="Floating plate",hideFlags=HideFlags.DontSave};
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateNormals();
            return mesh;
        }

#if UNITY_EDITOR
        internal bool HidePlates;
#endif
        void DrawPlates(Vector3 camera,Quaternion inv)
        {
#if UNITY_EDITOR
            if(HidePlates) return;
#endif
            platePoses.Clear();
            foreach(var leaf in plates)
            {
                var p=new Vector3((float)(leaf.x-east),leaf.level-height,(float)(leaf.z-north));
                var delta=p-camera;
                float square=delta.sqrMagnitude;
                if(square>=58*58 || view.cone!=Vector3.zero && !view.Visible(delta,square,1,18*18)) continue;
                float lift=game.Waters.Under(inv*p);
                if(lift< -2) continue;
                p.y+=lift+.012f+.018f*(leaf.radius-.22f)/.26f;
                float size=leaf.radius*Mathf.SmoothStep(1,0,Mathf.InverseLerp(40,58,Mathf.Sqrt(square)));
                platePoses.Add(Matrix4x4.TRS(inv*p,inv*Quaternion.Euler(0,leaf.turn,0),Vector3.one*size));
            }
            if(platePoses.Count==0) return;
            if(!plateLeaf) plateLeaf=PlateLeaf();
            if(!plateSkin) plateSkin=new Material(Resources.Load<Shader>("FoldrayNest"))
                {hideFlags=HideFlags.DontSave,enableInstancing=true};
            var draw=new RenderParams(plateSkin){receiveShadows=true,shadowCastingMode=nearParams.shadowCastingMode};
            for(int i=0;i<platePoses.Count;i+=511)
                Graphics.RenderMeshInstanced(draw,plateLeaf,0,platePoses,Mathf.Min(511,platePoses.Count-i),i);
        }
    }
}
