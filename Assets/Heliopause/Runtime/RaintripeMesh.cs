using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Each tongue has two skins joined by a 2 mm rim. Grow it wet and
        // store the displacement and normal of the dry pose with each vertex.
        // Only the last few centimetres roll back, exposing the rose underside.
        void RaintripeLobes()
        {
            stout=.002f;
            int rows=Pick(8,5,3), columns=Pick(13,7,3);
            int skin=rows*columns;
            Color face=new Color(.05f,.035f,.03f).gamma;
            Color back=new Color(.42f,.33f,.30f).gamma;
            void Triangle(int i,int j,int k)
            {
                faces.Add(i);
                faces.Add(j);
                faces.Add(k);
            }
            void Seal(int i,int j)
            {
                Triangle(j,i,i+skin);
                Triangle(j,i+skin,j+skin);
            }
            for(int lobe=0;lobe<6;lobe++)
            {
                int first=points.Count;
                float phase=Sample(lineage.Seed,lobe+130);
                // Two fans spring from opposite lips of a seam. Offset
                // their bases and splay the tips away from the fracture.
                float rowAngle=lobe<3?0:PI+.45f*(Sample(21)-.5f);
                float lane=lobe%3-1;
                var root=Ray(rowAngle+PI*.5f)*(.044f*lane+.023f*(phase-.5f))
                    +Ray(rowAngle)*(.004f+.014f*Sample(lineage.Seed,lobe+12));
                float a=rowAngle+.69f*lane+.38f*(phase-.5f);
                var along=Ray(a);
                var side=Ray(a+PI*.5f);
                float span=(.051f+.020f*Sample(lobe+67))*lineage.Width;
                float length=(.100f+.071f*Sample(lineage.Seed,lobe+82))*lineage.Length;
                float radius=.027f+.005f*phase;
                float angle=(105+10*Sample(lobe+113))*Deg2Rad;
                for(int under=0;under<2;under++)
                for(int row=0;row<rows;row++)
                {
                    float t=row/(rows-1f);
                    float fan=.28f+.72f*Sin(.64f*t*PI);
                    for(int col=0;col<columns;col++)
                    {
                        float alpha=(col/(columns-1f)-.5f)*PI;
                        float u=Sin(alpha);
                        float wave=Sin(4*alpha+5*t+18*phase);
                        float tip=length-.041f*(1-Cos(alpha))+.004f*wave+.014f*u*(phase-.5f);
                        float reach=t*tip;
                        float width=u*span*fan*(1+.093f*Sin(13*t+11*phase))+.023f*t*(.5f-phase);
                        // A low transverse camber lets one edge ride over its neighbour.
                        float lift=-.0006f+Min(1,6*t)*.003f+
                            t*(.0036f*(1-u)+.0014f*(1+wave)+.0012f*phase);
                        var flat=root+along*reach+side*width+up*lift;
                        float arc=Max(0,reach-length+angle*radius);
                        float turn=arc/radius;
                        var normal=up*Cos(turn)-along*Sin(turn);
                        var dry=flat+along*(radius*Sin(turn)-arc)+up*(radius*(1-Cos(turn)));
                        if(under!=0)
                        {
                            flat-=up*stout;
                            dry-=normal*stout;
                            normal=-normal;
                        }
                        var fold=dry-flat;
                        points.Add(flat);
                        var color=under==0?face:Color.Lerp(face,back,SmoothStep(.33f,1,t));
                        color*=.77f+.17f*phase+.14f*t+.035f*wave;
                        color.a=1;
                        colors.Add(color);
                        uv.Add(new Vector4(u,t,0,range));
                        joints.Add(new Vector4(normal.x,normal.z,phase,2));
                        tissue.Add(new Vector4(fold.x,fold.y,fold.z,normal.y));
                        crown.Add(new Vector4(.66f*(1-t),0,0,-1));
                    }
                }
                for(int row=0;row<rows;row++)
                for(int col=0;col<columns;col++)
                {
                    int i=first+row*columns+col, j=i+skin;
                    if(col+1<columns && row+1<rows)
                    {
                        Triangle(i,i+1,i+columns);
                        Triangle(i+columns,i+1,i+columns+1);
                        Triangle(j,j+columns,j+1);
                        Triangle(j+columns,j+columns+1,j+1);
                    }
                    if(col+1<columns && row==0) Seal(i,i+1);
                    if(col+1<columns && row==rows-1) Seal(i+1,i);
                    if(row+1<rows && col==0) Seal(i+columns,i);
                    if(row+1<rows && col==columns-1) Seal(i,i+columns);
                }
            }
        }
    }
}
