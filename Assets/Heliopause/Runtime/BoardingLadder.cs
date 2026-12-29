using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The way up to a crew door: four rigid sections in a flat drawer under the sill.
    // They run out, swing down and drop until the lowest one meets the ground, and two
    // rails stand up beside the doorway for the hands. Drawn in code, so it hangs on
    // any hull with a plan without a new export of her model.
    internal sealed class BoardingLadder
    {
        internal const string Name="Boarding ladder";
        // Metres. A section, how far each one runs out of the last, and the steps
        // between the rungs, which start at the sill.
        internal const float Length=.54f, Shift=.46f, Full=(Sections-1)*Shift, Pitch=.23f;
        const int Sections=4;
        const float StepDown=.62f;
        // Keep the wire stroke of the original two moving sections.
        internal const float TravelScale=Full/(2*Shift);
        // The sections lie behind each other, so that rungs pass rungs.
        const float Lane=.032f, Half=.205f, Rail=.47f, Shaft=.013f, Lap=.040f;
        // The hands' rails end this far above the sill.
        const float Top=.86f;
        const float Drawer=Length+.04f;

        // Where it hangs: ship metres out from the keel line, the wall behind it, the
        // height of its hinge against the sill, and where the floor of the door ends.
        readonly struct Seat
        {
            internal readonly float Hinge, Wall, Height, Edge, Sill, Floor;
            internal Seat(float hinge,float wall,float height,float edge,float sill,float floor) => (Hinge,Wall,Height,Edge,Sill,Floor)=(hinge,wall,height,edge,sill,floor);
        }
        static readonly Seat dray=new(2.80f,2.57f,-.225f,2.52f,0,2.57f), turnstone=new(2.955f,2.903f,-.022f,2.78f,0,2.51f);

        readonly ShipType ship;
        readonly Seat seat;
        readonly Transform frame, swing;
        readonly Transform[] sections=new Transform[Sections], rails=new Transform[2];
        readonly BoxCollider shape;
        readonly List<Mesh> meshes=new();
        readonly List<Material> paints=new();
        readonly List<MeshRenderer> skin=new();
        // For the frost, which settles on it as on the hull.
        internal IEnumerable<MeshRenderer> Skin => skin;
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly float first;

        internal float Rails { get; private set; }=-1;
        internal float Out { get; private set; }
        // How far the lower sections have run out, together.
        internal float Reach { get; private set; }
        internal Rungway Way { get; }=new();
        int Side => ship.Entry.Out;
        internal Vector3 Hinge => new(seat.Hinge*Side,seat.Height,ship.Entry.Z);
        internal Vector3 Tip => new(seat.Hinge*Side,Out<1 ? seat.Height : seat.Height-Length-Reach,ship.Entry.Z);
        internal bool Owns(Collider hit) => hit==shape;

        internal BoardingLadder(Transform root,ShipType ship)
        {
            this.ship=ship;
            seat=ship==ShipType.Turnstone ? turnstone : dray;
            // The first rung under the hinge that keeps the even step down from the sill.
            first=seat.Height;
            while(first<.17f) first+=Pitch;
            frame=new GameObject(Name).transform;
            frame.SetParent(root,false);
            frame.SetLocalPositionAndRotation(Hinge,Quaternion.LookRotation(Vector3.right*Side));
            Material Paint(string label,HullFinish.Kind kind,uint rgb,float rough,float coat=0)
            {
                var m=HullFinish.Create(label,kind,HullFinish.Place.Gear,HullFinish.Rgb(rgb),HullFinish.Rgb(rgb),0,rough,coat);
                m.SetFloat("_Handled",1);
                paints.Add(m);
                return m;
            }
            var finishes=new[]{ Paint("Ladder housing",HullFinish.Kind.Paint,0x3c4245,.5f), Paint("Ladder steel",HullFinish.Kind.Metal,0xaab0b2,.36f),
                Paint("Ladder grip",HullFinish.Kind.Grit,0x2b2f31,.62f), Paint("Ladder feet",HullFinish.Kind.Rubber,0x202427,.6f) };
            const int Body=0, Steel=1, Grip=2, Rubber=3;
            var down=Quaternion.Euler(90,0,0);
            var across=Quaternion.Euler(0,90,0);

            // The drawer: a frame round its mouth and the pivots of the rails.
            var c=new FreightCasting();
            float back=-(seat.Hinge-seat.Wall)*1000, front=-28, depth=front-back, mid=.5f*(front+back);
            c.Body(Body,new(0,24,mid),540,12,depth,3,1.5f);
            c.Body(Body,new(0,-128,mid),540,12,depth,3,1.5f);
            // A tread from the floor of the door to the housing, level with it. The plan
            // has it as the solid "Stair head".
            float gap=(seat.Wall-seat.Floor)*1000;
            if(gap>0) c.Body(Grip,new(0,24,back-.5f*gap),840,12,gap,3,1.5f);
            for(int s=-1;s<=1;s+=2) c.Body(Body,new(s*264,-52,mid),12,152,depth,3,1.5f);
            c.Body(Rubber,new(0,-52,back+4),520,144,6,2,1);
            for(int s=-1;s<=1;s+=2)
            {
                // Bolted to the sill, with a bar out to the pivot.
                c.Body(Body,new(s*Rail*1000,28,mid),62,96,depth,8,2);
                c.Body(Body,new(s*367,-8,mid),190,26,Min(depth,60),6,2);
                c.Body(Steel,new(s*Rail*1000,65,-14),44,44,62,22,3);
            }
            Hang(c,"Ladder housing",finishes,frame,default);

            swing=new GameObject("Ladder swing").transform;
            swing.SetParent(frame,false);
            for(int i=0;i<Sections;i++)
            {
                sections[i]=new GameObject("Ladder section").transform;
                sections[i].SetParent(swing,false);
                c=new FreightCasting();
                for(int s=-1;s<=1;s+=2)
                {
                    c.Body(Steel,new(s*Half*1000,-Length*500,0),24,26,Length*1000,6,2,down);
                    if(i<Sections-1)
                    {
                        // The latch that holds the next section out.
                        c.Body(Body,new(s*Half*1000,-Length*1000+34,-6),34,44,46,7,2.5f,down);
                        c.Body(Steel,new(s*(Half*1000+19),-Length*1000+34,0),12,12,10,6,1.5f,across);
                    }
                    else c.Body(Rubber,new(s*Half*1000,-Length*1000+20,0),38,40,42,9,4,down);
                }
                for(float y=first;y<Length-.03f;y+=Pitch)
                {
                    c.Body(Steel,new(0,-y*1000,0),2*Shaft*1000,2*Shaft*1000,Half*2000,Shaft*1000,1,across);
                    c.Body(Grip,new(0,-y*1000,0),30,30,318,15,1.5f,across);
                }
                if(i==0) c.Body(Steel,default,30,30,Half*2000+66,15,2.5f,across);
                float level=first;
                Hang(c,"Ladder section",finishes,sections[i],p =>
                {
                    // Boots rub the middle of a rung bright, gloves the outer third of it.
                    float near=1;
                    for(float y=level;y<Length;y+=Pitch) near=Min(near,Abs(p.y+y));
                    return near<.02f ? .55f+.45f*SmoothStep(1,0,Abs(p.x)/Half) : .3f*Clamp01((-p.y-.3f)/.2f);
                });
            }
            float high=Top-seat.Height-.065f;
            for(int i=0;i<2;i++)
            {
                rails[i]=new GameObject("Ladder rail").transform;
                rails[i].SetParent(frame,false);
                // Folded they cross the sill, so one passes in front of the other.
                rails[i].localPosition=new(i==0 ? Rail : -Rail,.065f,i==0 ? 0 : Lap);
                c=new FreightCasting();
                c.Body(Steel,default,40,40,30,20,3);
                c.Body(Steel,new(0,high*500,0),30,30,high*1000,15,5,down);
                c.Body(Grip,new(0,high*1000-.36f*1000,0),34,34,640,17,3,down);
                Hang(c,"Ladder rail",finishes,rails[i],p => .75f*Clamp01((p.y-.3f)/.3f));
            }

            shape=new GameObject(Name).AddComponent<BoxCollider>();
            shape.transform.SetParent(frame,false);
            shape.enabled=false;
            Pose(0,0,0);
        }

        // Moulds a part and writes into its wear map where it is handled.
        void Hang(FreightCasting cast,string label,Material[] finishes,Transform on,System.Func<Vector3,float> rubbed)
        {
            var mesh=cast.Finish(label,finishes,out var used);
            var at=mesh.vertices;
            var worn=new List<Vector4>(at.Length);
            foreach(var p in at) worn.Add(new Vector4(rubbed?.Invoke(p) ?? .12f,0,0,0));
            mesh.SetUVs(5,worn);
            mesh.UploadMeshData(true);
            meshes.Add(mesh);
            var part=new GameObject(label);
            part.transform.SetParent(on,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var shown=part.AddComponent<MeshRenderer>();
            shown.sharedMaterials=used;
            skin.Add(shown);
        }

        internal void Dispose()
        {
            foreach(var mesh in meshes) Object.Destroy(mesh);
            foreach(var paint in paints) Object.Destroy(paint);
        }

        // The rails, then the ladder: out of the drawer, down, and long.
        internal void Pose(float rise,float way,float reach)
        {
            reach=Clamp(reach,0,Full);
            if(rise==Rails && way==Out && reach==Reach) return;
            (Rails,Out,Reach)=(rise,way,reach);
            static float Part(float t,float from,float to) => SmoothStep(0,1,InverseLerp(from,to,t));
            float up=90*(1-SmoothStep(0,1,rise));
            rails[0].localRotation=Quaternion.Euler(0,0,up);
            rails[1].localRotation=Quaternion.Euler(0,0,-up);
            swing.localPosition=new(0,0,-Drawer*(1-Part(way,0,.36f)));
            swing.localRotation=Quaternion.Euler(-90*(1-Part(way,.32f,.68f)),0,0);
            // The lowest one goes first. Its rungs keep the step of those above.
            float gone=reach*Part(way,.66f,1);
            for(int i=1;i<Sections;i++) sections[i].localPosition=new(0,-Slide(i,gone),-i*Lane);
            float bottom=Length+gone;
            bool down=way==1;
            if(shape.enabled!=down) shape.enabled=down;
            if(!down) return;
            shape.center=new(0,-.5f*bottom,-.5f*(Sections-1)*Lane);
            shape.size=new(2*Half+.03f,bottom,(Sections-1)*Lane+.026f);
        }

        static float Slide(int i,float gone) => Max(0,gone-(Sections-1-i)*Shift);

        // Judge the last reachable rung even before the drawer opens.
        internal bool CanLand(float depth) => depth-(Full+first+Pitch)<StepDown;

        // How far the ground is below the hinge, along the ship. Infinite over nothing.
        internal float Depth(float far)
        {
            float least=float.PositiveInfinity;
            for(int s=-1;s<=1;s++) least=Min(least,Probe(new(s*Half,0,-Lane),far));
            return least;
        }

        // Whether it may swing down without touching the ground.
        internal bool Room(float depth) => depth>Length+.05f && Probe(new(0,0,.36f),2)>.46f && Probe(new(0,0,Length),2)>.12f;

        float Probe(Vector3 at,float far)
        {
            const float above=.8f;
            float least=float.PositiveInfinity;
            int count=Physics.RaycastNonAlloc(frame.TransformPoint(at)+frame.up*above,-frame.up,hits,far+above,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(HullSweep.Firm(hits[i].collider)) least=Min(least,hits[i].distance-above);
            return least;
        }

        // Boots here stand before it or are on it.
        internal bool Holds(Vector3 feet) => Rails>0 && Abs(feet.z-ship.Entry.Z)<.6f && feet.x*Side>seat.Edge-.3f && feet.x*Side<seat.Hinge+.62f && feet.y<.6f;

        // The rungs as they hang now. depth is what Depth said.
        internal Rungway Refresh(float depth)
        {
            var w=Way;
            float x=seat.Hinge*Side, z=ship.Entry.Z;
            w.Out=Vector3.right*Side;
            w.Edge=new(seat.Edge*Side,seat.Sill,z);
            // Leave the heel inside Turnstone's raised door seal.
            w.SealLift=ship==ShipType.Turnstone ? .12f : 0;
            w.Stand=new((seat.Edge-(w.SealLift>0 ? .51f : .40f))*Side,.035f,z);
            w.Rail=Rail;
            w.RailFoot=new(x,.12f,z);
            w.RailTop=Top-.06f;
            w.RailLane=Lap;
            w.Crest=false;
            // The ball of the foot on the rung and the hips well out, or the shins go
            // through the rungs above.
            w.Toe=.173f;
            w.Far=.50f;
            w.Splay=.9f;
            w.Bar=Out==1 ? new Vector3(x,seat.Height,z) : null;
            w.Treads.Clear();
            w.Treads.Add(w.Edge);
            float ground=seat.Height-depth, last=seat.Sill;
            if(Out==1)
            {
                rungs.Clear();
                for(int i=0;i<Sections;i++)
                {
                    float off=Slide(i,Reach);
                    for(float y=first;y<Length-.03f;y+=Pitch) rungs.Add(new(x-i*Lane*Side,seat.Height-y-off,z));
                }
                rungs.Sort((a,b)=>b.y.CompareTo(a.y));
                foreach(var rung in rungs)
                {
                    if(last-rung.y<.155f || rung.y-ground<.13f) continue;
                    w.Treads.Add(rung);
                    last=rung.y;
                }
            }
            // The ground is the lowest step wherever a boot reaches it from there.
            w.Grounded=last-ground<StepDown || w.Treads.Count==1 && last-ground<.95f;
            if(w.Grounded)
            {
                // On a slope it lies a little higher or lower where he stands than under the ladder.
                float there=seat.Height-Probe(new(0,0,w.Far+Rungway.Clear),4);
                w.Treads.Add(new(x,Abs(there-ground)<.3f ? there : ground,z));
            }
            w.Treads.Reverse();
            w.Ground=ground;
            return w;
        }
        readonly List<Vector3> rungs=new();
    }
}
