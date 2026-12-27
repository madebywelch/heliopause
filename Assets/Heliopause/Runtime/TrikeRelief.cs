using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Heliopause
{
    // Height of a vehicle seen from above, in the frame of its chassis. Its
    // collider is one box, which would leave the spray hanging in the air.
    sealed class TrikeRelief
    {
        const float Cell=.02f;
        readonly float West,South,Top;
        readonly int Width,Length;
        internal float Area => Width*Length*Cell*Cell;
        readonly float[] heights;

        // Cells across and along, then the rear edge and a height above it all.
        internal TrikeRelief(int width,int length,float south,float top)
        {
            (Width,Length,West,South,Top)=(width,length,-.5f*width*Cell,south,top);
            heights=new float[width*length];
        }

        // Positions and normals, as they come from the packed model.
        internal void Add(byte[] vertices,Vector3 offset,int side=1)
        {
            var values=MemoryMarshal.Cast<byte,float>(vertices);
            for(int i=0;i<values.Length;i+=6)
            {
                int x=(int)((side*values[i]+offset.x-West)/Cell),z=(int)((values[i+2]+offset.z-South)/Cell);
                if((uint)x>=Width || (uint)z>=Length) continue;
                ref float height=ref heights[z*Width+x];
                height=Mathf.Max(height,values[i+1]+offset.y);
            }
        }

        float At(float x,float z)
        {
            int i=(int)((x-West)/Cell),j=(int)((z-South)/Cell);
            return (uint)i<Width && (uint)j<Length ? heights[j*Width+i] : 0;
        }

        // Follow one drop down from a random place above the trike.
        internal bool Strike(float u,float v,Vector3 direction,out Vector3 point,out Vector3 normal)
        {
            point=new(West+u*Width*Cell,Top,South+v*Length*Cell);
            normal=Vector3.up;
            var step=direction*(Cell/-direction.y);
            for(;point.y>.1f;point+=step)
            {
                if(At(point.x,point.z)<point.y) continue;
                normal=new Vector3(At(point.x-Cell,point.z)-At(point.x+Cell,point.z),2.5f*Cell,
                    At(point.x,point.z-Cell)-At(point.x,point.z+Cell)).normalized;
                return true;
            }
            return false;
        }
    }
}
