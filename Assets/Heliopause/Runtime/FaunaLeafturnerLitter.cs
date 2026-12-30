using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A torn leaflet in front, a curl of litter behind, and split, empty backs.
    // All use the wet drift's material and a single draw for the whole opening.
    internal sealed class LeafturnerLitter
    {
        internal readonly Mesh mesh=new(){name="Turned leaves and cast shells"};
        const int Rows=15, Across=5;
        readonly Vector3[] points;
        readonly int[] start;
        readonly float[] rattle;
        bool dirty;
        internal readonly bool shells;

        internal LeafturnerLitter(Leafturners.Place[] sites,int count,bool shells)
        {
            this.shells=shells;
            var vertices=new List<Vector3>();
            var colors=new List<Color>();
            var uv=new List<Vector4>();
            var crown=new List<Vector4>();
            var faces=new List<int>();
            start=new int[count];
            rattle=new float[count];
            void Vertex(Vector3 p,Color color,float x,float y,int row,int col,int width)
            {
                int k=vertices.Count;
                vertices.Add(p);
                colors.Add(color);
                uv.Add(new Vector4(.85f*x,y,0,32));
                crown.Add(new Vector4(-.32f,0,0,1));
                if(row==0 || col==0) return;
                faces.Add(k-width-1); faces.Add(k-1); faces.Add(k-width);
                faces.Add(k-width); faces.Add(k-1); faces.Add(k);
            }
            for(int i=0;i<count;i++)
            {
                var site=sites[i];
                Vector3 At(float x,float y,float z) => site.at+site.turn*new Vector3(x,y,z);
                start[i]=vertices.Count;
                var shade=Color.Lerp(new Color(.15f,.062f,.018f),new Color(.31f,.21f,.055f),site.id%31/30f);
                for(int row=0;row<Rows;row++)
                for(int col=0;col<Across;col++)
                {
                    float x=col*.5f-1,t=row/(Rows-1f);
                    var tone=Color.Lerp(shade,new Color(.67f,.36f,.078f),.6f*(1-t));
                    Vertex(site.at,col==2?Color.Lerp(tone,Color.yellow,.12f):tone,x,t,row,col,Across);
                }
                for(int row=0;row<=7;row++)
                for(int col=0;col<=6;col++)
                {
                    float x=col/3f-1,t=row/7f;
                    float high=.0005f+.009f*(1-x*x)*SmoothStep(0,1,t*2.5f);
                    Vertex(At(x*.014f,high,-.068f+.046f*t+.003f*x),shade,x,t,row,col,7);
                }
                if(!shells || i%3!=0) continue;
                // The two sides gape along the dorsal seam. Each old plate
                // overlaps the next, with a pale rim along the broken edge.
                for(int side=-1;side<=1;side+=2)
                for(int row=0;row<=16;row++)
                for(int col=0;col<=4;col++)
                {
                    float t=row/16f,a=.22f+col*.355f,r=(.0027f+.0014f*Sin(PI*t))*(row%2==0?1:.87f);
                    var p=At(.009f+side*r*Sin(a)+.004f*t,.002f+r*Cos(a),-.014f+.017f*t);
                    var shell=col==0?new Color(.94f,.79f,.48f):Color.Lerp(new Color(.34f,.18f,.07f),new Color(.76f,.54f,.23f),row%2);
                    Vertex(p,shell,col*.25f,t,row,col,5);
                }
            }
            points=vertices.ToArray();
            mesh.MarkDynamic();
            mesh.SetVertices(points);
            mesh.SetTriangles(faces,0);
            mesh.SetColors(colors);
            mesh.SetUVs(0,uv);
            mesh.SetUVs(3,crown);
            for(int i=0;i<count;i++) Bend(i,in sites[i],0,0,0);
            Apply();
        }

        internal void Bend(int i,in Leafturners.Place site,float lift,float bite,float age)
        {
            // A fresh tip comes forward as the crawler withdraws. Pull narrow
            // strips out of alternate margins during the strokes of the jaw.
            float eaten=bite*SmoothStep(1,0,(age-7)/2);
            float height=lift*(.0026f+.00022f*Sin(19*age));
            if(shells && i%3==0)
            {
                float shake=.00065f*Sin(62*(age-7))*Clamp01(1-Abs(age-7.2f)*5);
                if(shake!=rattle[i])
                {
                    var push=site.turn*Vector3.right*(shake-rattle[i]);
                    int end=i+1<start.Length?start[i+1]:points.Length;
                    for(int k=end-2*17*5;k<end;k++) points[k]+=push;
                    rattle[i]=shake;
                    dirty=true;
                }
            }
            for(int row=0;row<Rows;row++)
            {
                float t=row/(Rows-1f),tip=Max(0,1-t*2);
                float half=.009f*Pow(Max(.012f,Sin(PI*Pow(t,.75f))),.76f);
                for(int col=0;col<Across;col++)
                {
                    float x=col*.5f-1;
                    float notch=col==0 || col==4?eaten*tip*(row%2==col/4?.47f:.12f):0;
                    float y=.00038f+height*tip*tip+.18f*half*x*x;
                    var p=site.at+site.turn*new Vector3(x*half*(1-notch)+.003f*Sin(4*t),y,.0093f+.062f*t+.003f*eaten*tip);
                    int k=start[i]+row*Across+col;
                    if((points[k]-p).sqrMagnitude<1e-12f) continue;
                    points[k]=p;
                    dirty=true;
                }
            }
        }

        internal void Apply()
        {
            if(!dirty) return;
            dirty=false;
            mesh.SetVertices(points);
            mesh.RecalculateNormals();
        }
    }
}
