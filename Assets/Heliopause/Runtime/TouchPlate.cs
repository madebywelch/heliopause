using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The one kind of control on every ship: dark glass, flush in its wall, with
    // one to four fields that light up. Swift has metal paddles in its place, see
    // TouchPaddle.cs, and lit fields on the glass of her helm, see TouchGlass.cs.
    // Doors and ramps have a plate with a single field on both faces of their
    // wall and a pad in front of it for the hand.
    // Everything a plate shows is one number of its renderer, so all plates of
    // a ship draw with one material and no mesh is ever made again.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    sealed partial class TouchPlate
    {
        internal enum Make { Plate, Paddle, Light }
        internal enum State { Dead, Off, Half, On, Moving, Refused }

        // Metres. The plan of a ship keeps this much of its wall clean.
        internal const float Field=.064f, Pitch=.072f, Height=.092f, Proud=.006f;
        internal static float Width(int fields) => .020f+Pitch*fields;
        // The solid of a wall may stand a hand's breadth before its drawn face, so
        // the pads of doors reach out as far as that.
        const float Reach=.11f;
        internal const float Front=Reach+.02f;
        const float Finger=Expedition.HandReach, Patience=.45f, Sulk=1.1f;

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Mesh[] casts=new Mesh[4];
        static Material finish;
        static Texture2DArray signs;
        static readonly int pressId=Shader.PropertyToID("_TouchPress");
        static readonly List<TouchPlate> all=new();

        readonly Transform frame;
        // How far the touched face stands before the place.
        readonly float proud;
        readonly ShipPlan.Panel[] places;
        readonly Transform[] faces;
        // One for each glass, or one for each paddle, place after place.
        readonly MeshRenderer[] drawn;
        readonly BoxCollider[] pads=Array.Empty<BoxCollider>();
        readonly State[] states;
        readonly bool[] sulks;
        uint symbols, shown;

        // The control of one opening, the same field at each of its places.
        internal TouchPlate(Transform frame,ShipPlan.Panel[] places,Sign sign,bool solid=true,float reach=Reach,float width=.14f,Make make=Make.Plate)
        {
            this.frame=frame;
            this.places=places;
            proud=make==Make.Light ? 0 : Proud;
            faces=new Transform[places.Length];
            drawn=new MeshRenderer[places.Length];
            if(solid) pads=new BoxCollider[places.Length];
            for(int i=0;i<places.Length;i++)
            {
                faces[i]=Mount(places[i].position,places[i].normal,Vector3.up,i,1,make);
                if(!solid) continue;
                // A little larger than the plate, or it takes a steady hand from a walk.
                pads[i]=faces[i].gameObject.AddComponent<BoxCollider>();
                (pads[i].center,pads[i].size)=(new(0,0,-reach*.5f),new(width,width,reach));
            }
            (states,sulks)=Ready(new[]{ sign },make);
            if(solid) all.Add(this);
        }

        // A plate in a room. TouchBoard says what its fields do.
        internal TouchPlate(Transform frame,Vector3 center,Vector3 normal,Vector3 up,Sign[] fields,bool live=true,Make make=Make.Plate)
        {
            if(fields.Length is 0 or >4) throw new ArgumentException("A touch plate has one to four fields");
            this.frame=frame;
            proud=make==Make.Light ? 0 : Proud;
            places=new[]{ new ShipPlan.Panel{ position=center,normal=normal } };
            drawn=new MeshRenderer[make==Make.Paddle ? fields.Length : 1];
            faces=new[]{ Mount(center,normal,up,0,fields.Length,make) };
            (states,sulks)=Ready(fields,make);
            if(live) all.Add(this);
        }

        (State[],bool[]) Ready(Sign[] fields,Make make)
        {
            for(int i=0;i<fields.Length;i++) symbols|=(uint)fields[i]<<5*i;
            var start=new State[fields.Length];
            Array.Fill(start,State.Off);
            shown=symbols;
            for(int i=0;i<start.Length;i++) shown|=(uint)State.Off<<20+3*i;
            if(make==Make.Paddle)
            {
                (goals,stands,pushes)=(new float[fields.Length],new float[fields.Length],new float[fields.Length]);
                // The first picture shows them where they belong.
                Stir();
            }
            else foreach(var face in drawn) face.SetShaderUserValue(shown);
            return (start,new bool[fields.Length]);
        }

        Transform Mount(Vector3 center,Vector3 normal,Vector3 up,int place,int fields,Make make)
        {
            if(!finish)
            {
                finish=new Material(Resources.Load<Shader>("TouchPlate")){ name="Touch plate" };
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    finish.SetTexture("_Signs",signs=TouchSigns.Draw());
                Shader.SetGlobalVector(pressId,new Vector4(0,0,0,-1));
            }
            var node=new GameObject("Touch plate").transform;
            node.SetParent(frame,false);
            // The front looks along -Z, as on every stamp.
            node.SetLocalPositionAndRotation(center,Quaternion.LookRotation(-normal,up));
            if(make==Make.Paddle) MountPaddles(node,place,fields);
            else if(make==Make.Light) drawn[place]=MountLight(node,fields);
            else drawn[place]=Draw(node,casts[fields-1] ? casts[fields-1] : casts[fields-1]=Cast(fields),finish);
            var near=node.gameObject.AddComponent<LODGroup>();
            near.SetLODs(new[]{ new LOD(.008f,make==Make.Paddle ? drawn[(place*fields)..(place*fields+fields)] : new Renderer[]{ drawn[place] }) });
            near.RecalculateBounds();
            return node;
        }

        static MeshRenderer Draw(Transform node,Mesh shape,Material look)
        {
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=shape;
            var face=node.gameObject.AddComponent<MeshRenderer>();
            face.sharedMaterial=look;
            face.shadowCastingMode=ShadowCastingMode.Off;
            return face;
        }

        internal static void Dispose()
        {
            foreach(var mesh in casts) if(mesh) UnityEngine.Object.Destroy(mesh);
            Array.Clear(casts,0,casts.Length);
            if(finish) UnityEngine.Object.Destroy(finish);
            if(signs) UnityEngine.Object.Destroy(signs);
            (finish,signs)=(null,null);
            DisposePaddles();
            DisposeLights();
            all.Clear();
            touched=null;
            late=false;
        }

        // ---------------------------------------------------------------- state

        internal void Set(int field,State state)
        {
            if(states[field]==state) return;
            states[field]=state;
            sulks[field]=false;
            Aim(field,state);
            Paint();
        }

        internal State Shown(int field) => states[field];

        // Keep tracking the leaf by hand while the glass is dark.
        bool powered=true;
        internal void PowerDoor(bool live)
        {
            if(powered==live) return;
            powered=live;
            if(!live && lamps!=null) Array.Clear(lamps,0,lamps.Length);
            Paint();
        }

        // The control of an opening, from 0, shut, to 1, open.
        internal void Show(float stroke,bool busy=false)
        {
            Set(0,busy || stroke is >0 and <1 ? State.Moving : stroke<=0 ? State.Off : State.On);
            // The paddle of a door travels with the leaf and arrives when it does.
            Aim(0,Mathf.Clamp01(stroke));
        }

        // Single-field doors use the second symbol's first bit for a red lamp:
        // the room beyond needs a suit. Good air beyond shows nothing.
        // Keep it per face even when a press repaints the shared door symbol.
        uint[] lamps;

        internal void ShowAir(ShipAir.Layout layout,ShipAir.Room a,bool goodA,bool goodB)
        {
            lamps??=new uint[faces.Length];
            for(int i=0;i<faces.Length;i++)
            {
                // Sample on the viewer's side, clear of the jamb. Some plates
                // sit around a corner, so their normals need not be opposed.
                var place=places[i];
                bool facingA=layout.At(place.position+place.normal*Front)==a;
                uint lamp=(facingA ? goodB : goodA) ? 0 : 1u<<5;
                if(lamps[i]==lamp) continue;
                lamps[i]=lamp;
                if(goals==null && drawn[i]) drawn[i].SetShaderUserValue(shown|lamp);
            }
            if(goals!=null) PaintPaddles();
        }

        void Paint()
        {
            if(goals!=null) { PaintPaddles(); return; }
            uint next=symbols;
            if(powered)
                for(int i=0;i<states.Length;i++) next|=(uint)(sulks[i] ? State.Refused : states[i])<<20+3*i;
            if(next==shown) return;
            shown=next;
            for(int i=0;i<drawn.Length;i++)
                if(drawn[i]) drawn[i].SetShaderUserValue(next|(lamps?[i]??0u));
        }

        // ----------------------------------------------------------------- hand

        internal bool Owns(Collider hit) => hit && Array.IndexOf(pads,hit)>=0;

        static bool IsPad(Collider hit)
        {
            foreach(var plate in all) if(plate.Owns(hit)) return true;
            return false;
        }

        // A pad stands well before its glass, so a look from the side at the plate
        // next to a door goes through the pad of the door first. The glass decides.
        internal static bool Passed(Ray ray,Collider hit) => IsPad(hit) && Room(ray);

        // Whether the eye rests on the glass of a plate in a room.
        internal static bool Room(Ray ray)
        {
            foreach(var plate in all)
                if(plate.pads.Length==0 && plate.frame && plate.Under(ray,Finger,0,out _)>=0) return true;
            return false;
        }

        // Whether the eye rests on any glass, as loosely as a walker's press counts.
        internal static bool Aimed(Ray ray)
        {
            foreach(var plate in all)
                if(plate.frame && plate.Under(ray,Finger,.02f,out _)>=0) return true;
            return false;
        }

        // For whoever stands before one of the places and looks at it.
        internal bool Aim(Ray ray,float reach)
        {
            foreach(var place in places)
            {
                var way=frame.TransformDirection(place.normal);
                var to=frame.TransformPoint(place.position)+way*Front-ray.origin;
                float along=Vector3.Dot(to,ray.direction);
                if(to.sqrMagnitude>reach*reach || along<=0 || Vector3.Dot(to,way)>=0 || (to-ray.direction*along).sqrMagnitude>.18f*.18f) continue;
                if(!Physics.Raycast(ray.origin,to.normalized,to.magnitude-.02f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        // The field under the ray, or -1. slack is how far beside the glass a
        // look still counts: more for somebody who walks past than for a seated one.
        internal int Under(Ray ray,float reach,float slack,out float distance)
        {
            distance=reach;
            int found=-1;
            foreach(var face in faces)
            {
                if(!face || !face.gameObject.activeInHierarchy) continue;
                var t=face;
                float into=Vector3.Dot(ray.direction,t.forward);
                if(into<.05f) continue;
                float d=Vector3.Dot(t.position-t.forward*proud-ray.origin,t.forward)/into;
                if(d<.05f || d>=distance) continue;
                var at=t.InverseTransformPoint(ray.GetPoint(d));
                float half=Pitch*.5f*states.Length;
                if(Mathf.Abs(at.y)>Height*.5f+slack || Mathf.Abs(at.x)>half+slack) continue;
                // Solids of the hull may stand up to a hand's breadth before the glass.
                if(Physics.Raycast(ray.origin,ray.direction,out var hit,d-.16f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !IsPad(hit.collider)) continue;
                distance=d;
                found=Mathf.Clamp(Mathf.FloorToInt((at.x+half)/Pitch),0,states.Length-1);
                nearest=t;
            }
            return found;
        }
        Transform nearest;

        internal Vector3 Middle(int field) => Middle(faces[0],field);
        Vector3 Middle(Transform plate,int field) =>
            plate.TransformPoint((field-(states.Length-1)*.5f)*Pitch,goals==null ? .004f : .004f+(stands[field]-.5f)*Travel,-proud);

        // A finger on the glass of whatever plate the ray meets. The light answers
        // when the hand arrives, or at once if both hands are busy. When nothing has changed a
        // moment later, the field turns amber.
        static TouchPlate touched;
        static bool late;
        static State before;
        static int spot;
        static float since;

        internal static void Press(Ray ray,float slack=.02f,TouchHand hand=null)
        {
            TouchPlate plate=null;
            float reach=Finger;
            int field=-1;
            bool sure=false;
            for(int i=all.Count-1;i>=0;i--)
            {
                if(!all[i].frame) { all.RemoveAt(i); continue; }
                // The glass that is really under the eye wins over one that is only near.
                bool exact=all[i].Under(ray,Finger,0,out _)>=0;
                int under=all[i].Under(ray,exact && !sure ? Finger : reach,slack,out float d);
                if(under<0 || sure && !exact) continue;
                (plate,field,reach,sure)=(all[i],under,d,exact);
            }
            if(plate==null) return;
            var at=plate.nearest;
            var point=at.InverseTransformPoint(plate.Middle(at,field));
            // Begin can finish a previous press. Keep its glass until it answers.
            late=hand?.Begin(at,point,Vector3.back)==true;
            (touched,spot,before,since)=(plate,field,plate.states[field],0);
            (press,pressed)=(at,point);
            if(!late) Answer();
        }

        internal static void Land()
        {
            if(!late) return;
            late=false;
            if(touched!=null && press) Answer();
        }

        static void Answer()
        {
            touched.Push(spot);
            Glow();
        }
        static Transform press;
        static Vector3 pressed;

        static void Glow()
        {
            var p=press.TransformPoint(pressed);
            // Without power the glass does not answer the finger.
            Shader.SetGlobalVector(pressId,new Vector4(p.x,p.y,p.z,!touched.powered || before==State.Dead ? -1 : since));
        }

        // slow is how long an answer may take, for a guest whose captain decides.
        // True in the frame in which the answer turns out to be no.
        internal static bool Tick(float dt,float slow=0)
        {
            Move(dt);
            if(touched==null || late) return false;
            float was=since;
            since+=dt;
            if(!press || !touched.frame)
            {
                touched=null;
                Shader.SetGlobalVector(pressId,new Vector4(0,0,0,-1));
                return false;
            }
            Glow();
            float due=Patience+slow;
            if(was<due && since>=due && touched.powered && touched.states[spot]==before && before is not (State.Moving or State.Dead))
            {
                touched.sulks[spot]=true;
                touched.Paint();
                return true;
            }
            if(since<due+Sulk) return false;
            touched.sulks[spot]=false;
            touched.Paint();
            touched=null;
            Shader.SetGlobalVector(pressId,new Vector4(0,0,0,-1));
            return false;
        }

        // ---------------------------------------------------------------- glass

        // A rounded slab: skirt, bevel, a frame three millimetres wide, a chamfer
        // down to the glass and the pane itself. Texture coordinates are
        // millimetres from the middle, 1 on the pane, and the number of fields.
        static Mesh Cast(int fields)
        {
            const int round=7;
            float w=Width(fields)*500, h=Height*500;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var maps=new List<Vector4>();
            var faces=new List<int>();
            int count=4*(round+1);
            Vector2 Rim(int i,float inset,out Vector2 way)
            {
                int corner=i/(round+1);
                float a=(corner+i%(round+1)/(float)round)*Mathf.PI*.5f;
                way=new(Mathf.Cos(a),Mathf.Sin(a));
                const float r=9;
                var c=new Vector2(corner is 0 or 3 ? w-r : r-w,corner<2 ? h-r : r-h);
                return c+way*Mathf.Max(.5f,r-inset);
            }
            void Vertex(Vector2 p,float z,Vector3 n,float pane)
            {
                points.Add(new Vector3(p.x,p.y,z)*.001f);
                normals.Add(n.normalized);
                maps.Add(new Vector4(p.x,p.y,pane,fields));
            }
            // Between two outlines. lean tips the normal outwards, 0 is straight ahead.
            void Band(float inset0,float z0,float lean0,float inset1,float z1,float lean1)
            {
                int first=points.Count;
                for(int i=0;i<count;i++)
                {
                    var p=Rim(i,inset0,out var way);
                    Vertex(p,z0,new Vector3(way.x*lean0,way.y*lean0,-(1-Mathf.Abs(lean0))),0);
                    p=Rim(i,inset1,out way);
                    Vertex(p,z1,new Vector3(way.x*lean1,way.y*lean1,-(1-Mathf.Abs(lean1))),0);
                }
                for(int i=0;i<count;i++)
                {
                    int a=first+2*i, b=first+2*((i+1)%count);
                    faces.Add(a); faces.Add(a+1); faces.Add(b);
                    faces.Add(b); faces.Add(a+1); faces.Add(b+1);
                }
            }
            const float proud=Proud*1000;
            Band(0,14,1,0,1.6f-proud,1);
            Band(0,1.6f-proud,1,1.6f,-proud,0);
            Band(1.6f,-proud,0,3.4f,-proud,0);
            Band(3.4f,-proud,-.5f,4.2f,.8f-proud,-.5f);
            int middle=points.Count;
            Vertex(Vector2.zero,.8f-proud,Vector3.back,1);
            for(int i=0;i<count;i++) Vertex(Rim(i,4.2f,out _),.8f-proud,Vector3.back,1);
            for(int i=0;i<count;i++)
            {
                faces.Add(middle); faces.Add(middle+1+(i+1)%count); faces.Add(middle+1+i);
            }
            var mesh=new Mesh{ name=$"Touch plate {fields}" };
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
