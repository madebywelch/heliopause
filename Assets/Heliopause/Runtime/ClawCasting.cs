using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The one multi-tool. It looks the same in every mode: a round shell, and on its ring a short
    // nose with a deep lens. What it does shows on its screen and in the colour of its light.
    // Millimetres in the frame of the grip, Z to the work and Y up.
    public sealed partial class HeldTools
    {
        internal enum ClawMode { Dig, Scan, Look=3 }

        sealed partial class Casting
        {
            // Finishes that only this tool has, behind the common ones.
            internal const int Earth=13, Pane=14, Optic=19, Lip=20;
            internal static readonly Vector3 Bore=new(0,122,0);
            // The top of the lens, and the opening through which the loose ore goes in.
            internal static readonly Vector3 LensTop=(Bore+Vector3.forward*91)*.001f, Opening=(Bore+Vector3.forward*122)*.001f;

            static Pose Placed(Vector3 mm,Quaternion turn) => new(mm*.001f,turn);

            internal void Put(Pose at,Action draw)
            {
                int from=vertices.Count;
                draw();
                for(int i=from;i<vertices.Count;i++) { vertices[i]=at.position+at.rotation*vertices[i]; normals[i]=at.rotation*normals[i]; }
            }

            // All of it as one mesh that nothing moves in, for a picture and for the ground.
            internal void ClawFigure(bool upgraded)
            {
                ClawBody(upgraded);
                Seams(Resting);
                Emitter();
            }

            // What the printer makes for the upgrade: the new nose, standing on its joint, and
            // the finned side plate on its back beside it.
            internal void ClawUpgrade()
            {
                Put(new Pose(default,Quaternion.Euler(-90,0,0)),()=>{ Front(true); Emitter(); });
                PrintedPlate();
            }

            internal void ClawBody(bool upgraded)
            {
                ShellBody(upgraded);
                Front(upgraded);
            }

            // Everything that stands on the ring of the shell and never lights: a cone of ceramic
            // in two parts, and the dark bore that the lens lies in.
            void Front(bool upgraded)
            {
                Turned(Alloy,Bore,Ahead,new(30,60),new(39.6f,61.4f,.8f),new(39.6f,65,.8f),new(37,66));
                Turned(Ceramic,Bore,Ahead,new(35,65),new(39.2f,65.4f,1),new(37.4f,77,6),new(34.2f,88,1),new(31,88.4f));
                Turned(Ceramic,Bore,Ahead,new(31,92.6f),new(33,93,1),new(30.6f,104,1),new(28,104.4f));
                Turned(upgraded?AmberSeal:Rubber,Bore,Ahead,new(28,104),new(30,104.2f,.5f),new(29.4f,108,.5f),new(27,108.2f));
                Turned(Rubber,Bore,Ahead,new(24.6f,113),new(23,98),new(22,85),new(0,85));
            }

            // What lights: the deep lens, a clear ring at its height that shows it from behind,
            // and the steel lip that gets hot in a long cut.
            internal void Emitter()
            {
                Dome(Optic,Bore,Ahead,21.8f,85.5f,5.5f,6);
                Turned(Optic,Bore,Ahead,new(30.5f,88),new(33.2f,88.2f,.6f),new(32.4f,92.8f,.6f),new(30,93));
                Turned(Lip,Bore,Ahead,new(26,107.6f),new(29,108,.8f),new(28.4f,114,1.4f),new(24.4f,114.4f,1),new(23.8f,109));
            }

            static Vector3[] Plan(float w,float h,float r) => new Vector3[]{new(-w,-h,r),new(w,-h,r),new(w,h,r),new(-w,h,r)};

            // Steel wire in rubber, from the coupling to an end in the frame of the grip.
            // It leaves the coupling straight for the length of lead and comes to the end from before.
            internal void Hose(float lead,Vector3 before,Vector3 end,int turns,int cuts,int sides,float travel=0,float pressure=0)
            {
                Vector3 a=PlugRoot+Plug*30, b=a+Plug*lead;
                for(int i=0;i<=turns*cuts;i++)
                {
                    float t=i/(float)(turns*cuts), u=1-t;
                    line.Add(a*(u*u*u)+b*(3*u*u*t)+before*(3*u*t*t)+end*(t*t*t));
                    float wave=Max(0,Cos(2*PI*(3*t-travel)));
                    girth.Add((i%cuts==0?13:15.4f)+3*pressure*wave*wave);
                }
                Sweep(Rubber,sides);
            }

            internal void PackHose(Vector3 slack,Vector3 end,float travel=0,float pressure=0) =>
                Hose(350,slack*1000,end*1000,44,3,10,travel,pressure);

            // Keep the index buffer and UVs of the original hose.
            internal void BendHose(Mesh mesh,Vector3 slack,Vector3 end,float travel,float pressure)
            {
                PackHose(slack,end,travel,pressure);
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                vertices.Clear();
                normals.Clear();
                batch.Clear();
                faces[Rubber].Clear();
            }
        }
    }
}
