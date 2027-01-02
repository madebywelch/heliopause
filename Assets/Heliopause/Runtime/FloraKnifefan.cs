using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Mountain flax, hp-um4raj. Old blades splay low, the folded new
        // spears stay upright. All three ranks clasp the same short stock.
        // The mesh is the adult. Flora.shader stands each blade up by the
        // angle stored here while the plant is young, outer rank first to open.
        const float Spear=.25f;

        // The same pose as Unfurl in Flora.shader, for the scanner.
        internal static bool Spears(Vector4 joint) => joint.w==Spear;
        internal static Vector3 Raise(Vector3 p,Vector4 joint,float age)
        {
            float turn=Sqrt(joint.x*joint.x+joint.y*joint.y);
            if(joint.w!=Spear || turn<=0) return p;
            float open=SmoothStep(0,1,(age-.12f+.03f*Min(1,turn))/.06f);
            var ray=new Vector3(joint.x,0,joint.y)/turn;
            var pivot=up*(Soil+.036f)+ray*.07f;
            return pivot+Quaternion.AngleAxis(turn*(1-open)*Rad2Deg,Cross(ray,up))*(p-pivot);
        }

        void Knifefan(WillowPart part)
        {
            const float cut = 1.05f;
            if (collision || lod < 2)
            {
                int sides = collision ? 7 : Pick(10,4,3);
                if (part != WillowPart.Log)
                    SunroofWood(new Shoot(down*.23f,up*(cut+.23f),zero),.18f,.086f,sides,Pick(5,1,1));
                if (part != WillowPart.Stump)
                    SunroofWood(new Shoot(up*cut,up*.42f,zero),.086f,.024f,sides,Pick(3,1,1));
            }
            if (collision) return;

            int first = points.Count;
            float lean = lineage.Population == 0 ? .14f : -.19f;
            for (int i=0;i<30;i+=lod==2 ? 2 : 1)
            {
                int rank = i<12 ? 0 : i<22 ? 1 : 2;
                float angle = i*2*PI/(12-2*rank)+rank*.43f+.24f*(Sample(i)-.5f);
                var ray = Ray(angle);
                float rise = .92f+.62f*rank+.42f*(Sample(40+i)-.5f);
                float reach = 1.67f-.61f*rank+.36f*(Sample(80+i)-.5f);
                var foot = up*(Soil+.036f)+ray*.07f;
                var tip = up*(Soil+rise)+ray*reach+right*lean;
                var side = Ray(angle+PI*.5f);
                // Direction and angle from the adult pose up to a tight spear.
                var flat = new Vector3(tip.x-foot.x,0,tip.z-foot.z);
                float turn = Max(0,1.45f-Atan2(tip.y-foot.y,flat.magnitude));
                var hinge = flat.normalized*turn;
                var spear = new Vector3(hinge.x,hinge.z,0);
                var fold = Cross(side,(tip-foot).normalized);
                float width = (.19f+.09f*Sample(120+i))*(lod==2 ? 1.52f : 1);
                float blade = 1.06f+.88f*Sample(160+i);
                var green = Color.Lerp(new Color32(64,85,44,255),new Color32(146,166,74,255),
                    .16f*rank+.63f*Sample(200+i));

                // The widest ring lies at the cut on tall blades. Both
                // halves keep identical margins and wind weights there.
                float split = Min(1,(cut-foot.y)/(tip.y-foot.y));
                if (part==WillowPart.Log && split>=1) continue;
                int columns = Pick(7,3,2);
                int previous = -1;
                void Ring(float t, float scale)
                {
                    int row = points.Count;
                    var centre = Vector3.Lerp(foot,tip,t);
                    var tone = Color.Lerp(new Color32(46,54,26,255),green,Sqrt(t));
                    for (int j=0;j<columns;j++)
                    {
                        float u = 2f*j/(columns-1)-1;
                        var margin = (side*u+fold*(.46f*Abs(u)+.22f*u*t))*width*scale;
                        var tint = Color.Lerp(tone,new Color32(196,184,94,255),
                            j==columns/2 && columns>2 ? .19f : .08f*Abs(u));
                        Vertex(centre+margin,tint,u,t,.034f*t*t,spear,margin,lever:t*t,blade:blade);
                        if (previous<0 || j==0) continue;
                        Tri(previous+j-1,previous+j,row+j-1);
                        Tri(row+j-1,previous+j,row+j);
                    }
                    previous = row;
                }

                if (lod==2 && part==WillowPart.Whole)
                {
                    int start = points.Count;
                    Vertex(foot,shade,0,0,0,spear,blade:blade);
                    Ring(.41f,1);
                    Vertex(tip,green,0,1,.034f,spear,lever:1,blade:blade);
                    Tri(start,start+2,start+1);
                    Tri(start+1,start+2,start+3);
                    continue;
                }
                if (part!=WillowPart.Log)
                {
                    Ring(0,.19f);
                    if (lod==0) Ring(.19f,.65f);
                    Ring(.36f,1);
                }
                if (split<1) Ring(split,1.4f*(1-split));
                if (part==WillowPart.Stump && split<1) continue;
                if (lod==0 && split<.74f) Ring(.74f,.37f);
                int end = points.Count;
                Vertex(tip,green,0,1,.034f,spear,lever:1,blade:blade);
                for (int j=previous;j<end-1;j++) Tri(j,j+1,end);
            }
            for (int i=first;i<joints.Count;i++)
            {
                var joint = joints[i];
                joint.w = Spear;
                joints[i] = joint;
            }
        }
    }
}
