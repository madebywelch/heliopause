using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Drops fall along parallel lines, so one picture of the ship from upwind
    // holds the end of every line. The streaks compare themselves with it on
    // the GPU. No drop needs a collision query, however heavy the rain.
    sealed class RainShelter : IDisposable
    {
        const int Width=512,Length=1024;
        static readonly int View=Shader.PropertyToID("_ShelterView");
        readonly int Picture,Frame;
        readonly CommandBuffer commands=new(){name="Rain shelter"};
        readonly RenderTexture picture;
        readonly Material water;
        readonly int pass;
        readonly Mesh cube;

        // A lining drawn smaller than it is, where a gate stands open.
        internal (BoxCollider part,Bounds room) Trim;
        // The box around the ship that is lined up with the rain.
        internal Vector3 Centre {get;private set;}
        internal Vector3 Along {get;private set;}
        internal Vector3 Across {get;private set;}
        internal Vector3 Down {get;private set;}
        internal Vector3 Extent {get;private set;}

        internal RainShelter(Material streaks,string name="_RainShelter",string frame="_RainToShelter")
        {
            (Picture,Frame)=(Shader.PropertyToID(name),Shader.PropertyToID(frame));
            water=streaks;
            pass=streaks.FindPass("Shelter");
            cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            picture=new RenderTexture(Width,Length,0,RenderTextureFormat.RFloat){name="Rain shelter",filterMode=FilterMode.Point};
        }

        // Half a degree moves the edge of the shelter by 3 cm at deck height.
        internal bool Turned(Vector3 direction) => Vector3.Dot(direction,Down)<.99996f;

        internal void Draw(Vector3 direction,List<Collider> skin)
        {
            // The long side of the picture follows the keel.
            var keel=Mathf.Abs(direction.z)>.97f ? Vector3.up : Vector3.forward;
            Down=direction;
            Along=Vector3.ProjectOnPlane(keel,direction).normalized;
            Across=Vector3.Cross(Along,direction);
            var low=Vector3.positiveInfinity;
            var high=Vector3.negativeInfinity;
            foreach(var part in skin)
            {
                if(!part.enabled) continue;
                Shape(part,out var mesh,out var pose);
                if(!mesh) continue; // A pane that is broken right out.
                var box=mesh.bounds;
                var centre=pose.MultiplyPoint3x4(box.center);
                Vector3 x=pose.MultiplyVector(new(box.extents.x,0,0)),y=pose.MultiplyVector(new(0,box.extents.y,0)),
                    z=pose.MultiplyVector(new(0,0,box.extents.z));
                Vector3 Span(Vector3 v) => new(Vector3.Dot(v,Across),Vector3.Dot(v,Along),Vector3.Dot(v,Down));
                Vector3 Size(Vector3 v) { v=Span(v); return new(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z)); }
                var half=Size(x)+Size(y)+Size(z);
                var at=Span(centre);
                low=Vector3.Min(low,at-half);
                high=Vector3.Max(high,at+half);
            }
            Extent=(high-low)*.5f+Vector3.one*.1f;
            var middle=(high+low)*.5f;
            Centre=Across*middle.x+Along*middle.y+Down*middle.z;
            var frame=Matrix4x4.identity;
            void Row(int i,Vector3 axis)
            {
                float scale=.5f/Extent[i];
                frame.SetRow(i,new Vector4(axis.x*scale,axis.y*scale,axis.z*scale,.5f-middle[i]*scale));
            }
            Row(0,Across);
            Row(1,Along);
            Row(2,Down);

            commands.Clear();
            commands.SetRenderTarget(picture);
            commands.ClearRenderTarget(false,true,new Color(9,0,0));
            commands.SetGlobalMatrix(Frame,frame);
            commands.SetGlobalMatrix(View,frame);
            foreach(var part in skin)
            {
                if(!part.enabled) continue;
                Shape(part,out var mesh,out var pose);
                if(!mesh) continue;
                for(int i=0;i<mesh.subMeshCount;i++) commands.DrawMesh(mesh,pose,water,i,pass);
            }
            commands.SetGlobalTexture(Picture,picture);
            Graphics.ExecuteCommandBuffer(commands);
        }

        void Shape(Collider part,out Mesh mesh,out Matrix4x4 pose)
        {
            pose=part.transform.localToWorldMatrix;
            if(part is BoxCollider box)
            {
                mesh=cube;
                var room=box==Trim.part ? Trim.room : new Bounds(box.center,box.size);
                pose*=Matrix4x4.TRS(room.center,Quaternion.identity,room.size);
            }
            else mesh=((MeshCollider)part).sharedMesh;
        }

        internal void Clear()
        {
            Down=Vector3.zero;
            Shader.SetGlobalMatrix(Frame,Matrix4x4.zero);
        }

        public void Dispose()
        {
            Clear();
            commands.Release();
            picture.Release();
            UnityEngine.Object.Destroy(picture);
        }
    }
}
