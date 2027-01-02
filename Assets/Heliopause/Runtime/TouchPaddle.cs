using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The controls of Swift where there is no screen: a ridged metal paddle in a shallow
    // recess for every field, up for on. Pushed up it bares a lit edge. It stands where the glass plate of the
    // other ships would, with the same fields, so aim, hand and plan do not know the difference.
    // One renderer draws one paddle, and its 32 bits also say how far up it stands.
    sealed partial class TouchPlate
    {
        // How far a paddle moves and how long it takes, in metres and seconds.
        const float Travel=.024f, Throw=.13f, Give=.20f;
        // A push that has no answer yet moves it this far towards the other end.
        const float Nudge=.22f;

        static Material metal;
        static Mesh paddle;
        static readonly int lightId=Shader.PropertyToID("_TouchLight");
        static readonly List<TouchPlate> moving=new();

        // Where each paddle goes, where it is, and the rest of a push. Null on glass.
        float[] goals, stands, pushes;

        void MountPaddles(Transform node,int place,int fields)
        {
            if(!metal)
            {
                metal=new Material(Resources.Load<Shader>("TouchPaddle")){ name="Touch paddle" };
                if(signs) metal.SetTexture("_Signs",signs);
                paddle=CastPaddle();
                Light(1);
            }
            for(int i=0;i<fields;i++)
            {
                var part=new GameObject("Paddle").transform;
                part.SetParent(node,false);
                part.localPosition=new((i-(fields-1)*.5f)*Pitch,0,0);
                drawn[place*fields+i]=Draw(part,paddle,metal);
            }
        }

        // Less at night and when the battery runs low, as on the screens.
        internal static void Light(float amount) => Shader.SetGlobalFloat(lightId,amount);

        // Without power a paddle stays where it was left, only its light goes.
        void Aim(int field,State state)
        {
            if(goals==null || state is State.Dead or State.Refused) return;
            Aim(field,state switch { State.Off=>0, State.Half=>.5f, _=>1 });
        }

        void Aim(int field,float goal)
        {
            if(goals==null || goals[field]==goal) return;
            goals[field]=goal;
            Stir();
        }

        void Push(int field)
        {
            if(goals==null) return;
            pushes[field]=1;
            Stir();
        }

        void Stir() { if(!moving.Contains(this)) moving.Add(this); }

        static void Move(float dt)
        {
            for(int i=moving.Count-1;i>=0;i--)
                if(!moving[i].frame || !moving[i].Step(dt)) moving.RemoveAt(i);
        }

        // False once every paddle rests.
        bool Step(float dt)
        {
            bool busy=false;
            for(int i=0;i<goals.Length;i++)
            {
                stands[i]=Mathf.MoveTowards(stands[i],goals[i],dt/Throw);
                pushes[i]=Mathf.MoveTowards(pushes[i],0,dt/Give);
                busy|=stands[i]!=goals[i] || pushes[i]!=0;
            }
            PaintPaddles();
            return busy;
        }

        float Stand(int field)
        {
            float way=stands[field]<.5f ? Nudge : -Nudge;
            return Mathf.Clamp01(stands[field]+way*Mathf.Sin(pushes[field]*Mathf.PI));
        }

        // Sign in five bits, state in three, one for the red lamp of a door, eight for the stand.
        void PaintPaddles()
        {
            int fields=states.Length;
            for(int i=0;i<drawn.Length;i++)
            {
                if(!drawn[i]) continue;
                int field=i%fields;
                uint bits=symbols>>5*field&31;
                if(powered) bits|=(uint)(sulks[field] ? State.Refused : states[field])<<5;
                if((lamps?[i/fields]??0)!=0) bits|=1u<<8;
                drawn[i].SetShaderUserValue(bits|(uint)Mathf.RoundToInt(Stand(field)*255)<<9);
            }
        }

        static void DisposePaddles()
        {
            if(metal) UnityEngine.Object.Destroy(metal);
            if(paddle) UnityEngine.Object.Destroy(paddle);
            (metal,paddle)=(null,null);
            moving.Clear();
        }

        // Millimetres, the front towards -Z and the wall at 0. Everything behind Lip lies
        // in the wall. TouchPaddle.shader draws it there without a hole in the hull,
        // so Lip and Travel stand in both files. The paddle is cast half way up.
        static Mesh CastPaddle()
        {
            const int round=6, count=4*(round+1);
            const float lip=-2.2f, floor=10.5f;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var maps=new List<Vector2>();
            var faces=new List<int>();
            void Vertex(float x,float y,float z,Vector3 n,float kind)
            {
                points.Add(new Vector3(x,y,z)*.001f);
                normals.Add(n.normalized);
                maps.Add(new(kind,0));
            }
            // Bands between rounded outlines, from the outer one inwards: inset, height, and
            // how far the normal leans out, 1 is sideways and -1 towards the middle.
            void Shell(float w,float h,float r,float kind,params (float inset,float z,float lean)[] rings)
            {
                for(int k=0;k+1<rings.Length;k+=2)
                {
                    int first=points.Count;
                    for(int i=0;i<count;i++)
                    {
                        int corner=i/(round+1);
                        float a=(corner+i%(round+1)/(float)round)*Mathf.PI*.5f;
                        var way=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                        var c=new Vector2(corner is 0 or 3 ? w-r : r-w,corner<2 ? h-r : r-h);
                        foreach(var (inset,z,lean) in new[]{ rings[k],rings[k+1] })
                        {
                            var p=c+way*(r-inset);
                            Vertex(p.x,p.y,z,new(way.x*lean,way.y*lean,-(1-Mathf.Abs(lean))),kind);
                        }
                    }
                    for(int i=0;i<count;i++)
                    {
                        int a=first+2*i, b=first+2*((i+1)%count);
                        faces.Add(a); faces.Add(a+1); faces.Add(b);
                        faces.Add(b); faces.Add(a+1); faces.Add(b+1);
                    }
                }
                // Close it over the last outline.
                int edge=points.Count-2*count, middle=points.Count;
                var last=rings[^1];
                if(kind==0) return;
                Vertex(0,0,last.z,Vector3.back,kind);
                for(int i=0;i<count;i++)
                {
                    faces.Add(middle); faces.Add(edge+2*((i+1)%count)+1); faces.Add(edge+2*i+1);
                }
            }
            Shell(30.5f,46,15,0, (0,14,1),(0,-1.2f,1), (0,-1.2f,.9f),(1.5f,-3,.1f), (1.5f,-3,0),(3,-3,0), (3,-3,-.1f),(4,lip,-.8f));
            Shell(26.5f,42,11,1, (0,lip,-1),(1,9,-.95f), (1,9,-.8f),(2.2f,floor,-.1f));
            Shell(22.5f,28,7,2, (0,floor-1,1),(0,lip,1), (0,lip,1),(0,-3,1), (0,-3,.85f),(1.5f,-4.4f,.16f));
            // Three ridges across the lower half, for a finger in a glove.
            var along=new[]{ (-15.2f,0f),(-14.4f,.7f),(-13,1f),(13,1f),(14.4f,.7f),(15.2f,0f) };
            for(int ridge=0;ridge<3;ridge++)
            {
                const int across=6;
                int first=points.Count;
                foreach(var (x,full) in along)
                    for(int j=0;j<=across;j++)
                    {
                        float a=Mathf.PI*j/across;
                        float lean=full<1 ? .5f*Mathf.Sign(x) : 0;
                        Vertex(x,-11.5f-4.6f*ridge-1.4f*Mathf.Cos(a),-4.3f-1.7f*full*Mathf.Sin(a),new(lean,-Mathf.Cos(a),-Mathf.Sin(a)-.15f),2);
                    }
                for(int s=0;s+1<along.Length;s++)
                    for(int j=0;j<across;j++)
                    {
                        int a=first+s*(across+1)+j, b=a+across+1;
                        faces.Add(a); faces.Add(a+1); faces.Add(b);
                        faces.Add(b); faces.Add(a+1); faces.Add(b+1);
                    }
            }
            var mesh=new Mesh{ name="Touch paddle" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,maps);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
