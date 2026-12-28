using System.Collections.Generic;
using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Where the machine stands, as every deck that shows her needs it.
    internal struct CranePose
    {
        // The hook over the deck, starboard and ahead, and how far it is down.
        internal Vector2 At;
        internal float Drop;
        // Tangents of the lean of the chain, and the way the load on it faces.
        internal Vector2 Swing;
        internal float Turn;

        internal readonly bool Valid => At.x is >=-2 and <=2 && At.y is >=-12 and <=5 && Drop is >=0 and <=3 &&
            Swing.sqrMagnitude<.25f && Turn is >=-360 and <=360;
        internal readonly bool Same(in CranePose o) => (At-o.At).sqrMagnitude<1e-6f && Abs(Drop-o.Drop)<.001f &&
            (Swing-o.Swing).sqrMagnitude<4e-6f && Abs(DeltaAngle(Turn,o.Turn))<.3f;
    }

    // The bridge crane under the hauler's roof. She moves only while somebody has her control. The girder reaches
    // to port on a boom that slides out of it, and the runways slide out over the ramp.
    sealed class DrayCrane : System.IDisposable
    {
        const float Travel=1.15f, Cross=.75f, Hoist=.85f, Link=.06f;
        // Where the model has the hook, starboard and ahead, and the height of its seat.
        static readonly Vector2 Parked=new(.95f,3.87f);
        const float Seat=2.032f;
        // The end stops. Past the sill there is a deck to reach only when the ramp lies on the ground.
        static readonly Vector2 Least=new(-1.45f,-11.4f), Most=new(1.42f,3.87f);
        const float Sill=-8.25f, Aboard=1.80f, Lowest=2.65f;
        // Past here the trolley is off the girder that the model has.
        const float Girder=-.30f;
        // The chain leaves the trolley here, and the grip of a case hangs so far over its middle.
        const float Drum=2.35f;
        internal const float Hang=.20f;
        // The hook leans no further than this.
        const float Lean=.10f;
        readonly ShipRig rig;
        readonly List<Transform> links=new();
        readonly KestrelModel.Part[] chain;
        readonly Transform bridge, boom;
        readonly Transform[] rails=new Transform[2];
        Stamp arm, rail;
        CranePose pose;
        Vector3 speed;
        Vector2 sway;
        float shown=-1;
        internal bool Moving { get; private set; }
        internal CranePose Pose => pose;
        // Where the machine is, for its sound.
        internal Vector3 Trolley => rig.Root.TransformPoint(pose.At.x,Seat+.4f,pose.At.y);
        // The control on the forward wall, on the deck of the ship.
        internal readonly Vector3 Control;
        // What hangs on the hook, in kilograms, or nothing.
        internal float Load;
        // The asked speed along each axis of the ship, up in the middle, for one frame.
        internal Vector3 Push;
        // The way the load should face, while something below it waits.
        internal float? Facing;
        // Whether a shape at this place touches something solid.
        internal System.Func<Vector3,Vector3,Quaternion,bool> Touches;
        // The ramp lies open on the ground, and she may reach out over it.
        internal bool Out;

        internal DrayCrane(ShipRig rig,KestrelModel model)
        {
            this.rig=rig;
            pose.At=Parked;
            var found=new List<KestrelModel.Part>();
            foreach(var part in model.Parts) if(part.Parent=="Hoist chain") found.Add(part);
            chain=found.ToArray();
            bridge=rig.Body("Hoist bridge");
            int at=System.Array.FindIndex(rig.Plan.touch,t=>t.name=="Hoist pendant");
            Control=at<0 ? new(1.52f,1.45f,4.44f) : rig.Body(rig.Plan.touch[at].body).TransformPoint(rig.Plan.touch[at].grip);
            if(at>=0) Control=rig.Root.InverseTransformPoint(Control);
            var c=new FreightCasting();
            c.Body(Alloy,default,1500,112,84,10,4);
            arm=new Stamp("Crane boom",c);
            boom=arm.Instance(bridge);
            c=new FreightCasting();
            c.Body(Alloy,default,84,116,4000,10,4);
            rail=new Stamp("Crane runway",c);
            for(int i=0;i<2;i++) rails[i]=rail.Instance(bridge.parent);
            Draw();
        }

        // Straight to where she was left.
        internal void Settle(in CranePose at)
        {
            pose=at;
            pose.At=Vector2.Max(Least,Vector2.Min(Most,pose.At));
            pose.Drop=Clamp(pose.Drop,0,Lowest);
            speed=default;
            sway=default;
            Draw();
        }

        internal void Follow(in CranePose to,float dt)
        {
            speed=default;
            var was=pose;
            float t=1-Exp(-14*dt);
            pose.At=Vector2.Lerp(pose.At,to.At,t);
            pose.Drop=Lerp(pose.Drop,to.Drop,t);
            pose.Swing=Vector2.Lerp(pose.Swing,to.Swing,t);
            pose.Turn=LerpAngle(pose.Turn,to.Turn,t);
            Moving=(was.At-pose.At).sqrMagnitude+(was.Drop-pose.Drop)*(was.Drop-pose.Drop)>1e-7f;
            if(!was.Same(pose)) Draw();
        }

        internal void Tick(float dt)
        {
            var push=Push;
            Push=default;
            if(!(dt>0)) return;
            var (was,before)=(pose,speed);
            Drive(push,dt);
            Moving=was.At!=pose.At || Abs(was.Drop-pose.Drop)>1e-5f;
            Swing(new Vector2(speed.x-before.x,speed.z-before.z)/dt,dt);
            if(Moving || was.Swing!=pose.Swing || was.Turn!=pose.Turn) Draw();
        }

        // A load takes longer to start and to stop and comes up slower.
        void Drive(Vector3 push,float dt)
        {
            float heavy=Clamp01(Load/60), ease=Lerp(2.2f,1.1f,heavy);
            var want=new Vector3(push.x*Cross,push.y*Hoist*Lerp(1,.6f,heavy),push.z*Travel);
            // Nothing may hang in the way of a ramp that shuts.
            bool recall=!Out && pose.At.y<Sill-.01f;
            if(recall) want=new Vector3(0,Hoist,Travel);
            float low=pose.At.y>Sill ? Aboard : Lowest;
            if(pose.Drop>low+.01f) want.y=Hoist;
            // Slower towards an end stop, so that she comes to it without a knock.
            float Way(float v,float to,float p,float least,float most)
            {
                v=MoveTowards(v,to,ease*dt);
                float room=v>0 ? most-p : p-least, limit=Sqrt(2*ease*Max(0,room));
                return Clamp(v,-limit,limit);
            }
            speed.x=Way(speed.x,want.x,pose.At.x,Least.x,Most.x);
            speed.y=-Way(-speed.y,-want.y,pose.Drop,0,Max(low,pose.Drop));
            speed.z=Way(speed.z,want.z,pose.At.y,Out ? Least.y : Min(Sill,pose.At.y),Most.y);
            if(Load>0 && Facing is float face)
            {
                float turn=pose.Turn+DeltaAngle(pose.Turn,face);
                Try(new CranePose { At=pose.At,Drop=pose.Drop,Swing=pose.Swing,Turn=MoveTowards(pose.Turn,turn,90*dt) });
            }
            Facing=null;
            if(speed==Vector3.zero) return;
            bool stuck=recall || Blocked(pose);
            int steps=Clamp(CeilToInt(speed.magnitude*dt/.02f),1,12);
            float h=dt/steps;
            for(int i=0;i<steps;i++)
            {
                var next=pose;
                next.Drop=Clamp(pose.Drop-speed.y*h,0,Max(low,pose.Drop));
                // Whatever has come into her way, up is the way out of it.
                if(stuck && speed.y>0) { pose=next; stuck=recall || Blocked(pose); }
                else if(!Try(next) && !Slid(next)) speed.y=0;
                if(stuck && !recall && pose.Drop>.02f) { speed.x=speed.z=0; continue; }
                next=pose;
                next.At.x=Clamp(pose.At.x+speed.x*h,Least.x,Most.x);
                if(stuck) pose=next;
                else if(!Try(next)) { sway.x-=speed.x*.12f; speed.x=0; }
                next=pose;
                next.At.y=Clamp(pose.At.y+speed.z*h,Least.y,Most.y);
                if(stuck) pose=next;
                else if(!Try(next)) { sway.y-=speed.z*.12f; speed.z=0; }
            }
        }

        // Hangs behind when she starts, runs on when she stops, and comes to rest.
        void Swing(Vector2 pull,float dt)
        {
            if(pose.Swing==Vector2.zero && sway==Vector2.zero && pull==Vector2.zero) return;
            float length=Length(pose), left=Min(dt,.1f);
            var next=pose;
            for(;left>0;left-=.01f)
            {
                float h=Min(left,.01f);
                sway+=(-9.81f/length*next.Swing-1.5f*sway-.3f/length*pull)*h;
                next.Swing=Vector2.ClampMagnitude(next.Swing+sway*h,Lean);
            }
            if(next.Swing.sqrMagnitude<1e-6f && sway.sqrMagnitude<1e-5f) { next.Swing=default; sway=default; }
            if(Blocked(pose)) { pose.Swing=next.Swing; return; }
            if(Try(next)) return;
            // What it knocks against sends it back. Where it leans on something the
            // trolley gives way until the chain hangs straight.
            sway*=-.3f;
            next=pose;
            next.Swing*=Exp(-4*dt);
            Slid(next);
        }

        // The same step with the trolley moved so that a leaning load keeps its place.
        bool Slid(CranePose next)
        {
            next.At+=pose.Swing*Length(pose)-next.Swing*Length(next);
            next.At=Vector2.Max(Least,Vector2.Min(Most,next.At));
            return Try(next);
        }
        float Length(in CranePose p) => Drum-Seat+p.Drop+(Load>0 ? Hang : 0);

        bool Try(in CranePose next)
        {
            if(Blocked(next)) return false;
            pose=next;
            return true;
        }

        static Quaternion Leaning(in CranePose p) => Quaternion.FromToRotation(Vector3.down,new Vector3(p.Swing.x,-1,p.Swing.y));

        // A point so far below the seat of the hook, on the deck of the ship.
        static Vector3 Below(in CranePose p,float metres) =>
            new Vector3(p.At.x,Drum,p.At.y)+Leaning(p)*(Vector3.down*(Drum-Seat+p.Drop+metres));

        // The case that hangs on the hook.
        internal static Pose Case(in CranePose p) => new(Below(p,Hang),Leaning(p)*Quaternion.Euler(0,p.Turn,0));
        internal Pose Case() => Case(pose);
        internal Vector3 Hook => Below(pose,0);

        // The empty hook comes to rest with its seat at the grip of a case.
        static readonly Vector3 Slack=Vector3.one*.024f;
        bool Blocked(in CranePose p)
        {
            if(Touches==null) return false;
            var at=Load>0 ? Case(p) : new Pose(Below(p,-.07f),Leaning(p));
            return Touches(rig.Root.TransformPoint(at.position),(Load>0 ? Size-Slack : new Vector3(.10f,.18f,.10f))*.5f,rig.Root.rotation*at.rotation);
        }

        internal bool Owns(Transform part) => part.IsChildOf(bridge);

        // The case that has just been hooked keeps the way it faces.
        internal void Take(float turn) => pose.Turn=DeltaAngle(0,turn);

        void Draw()
        {
            rig.Slide("Hoist bridge",pose.At.y-Parked.y);
            rig.Slide("Hoist trolley",pose.At.x-Parked.x);
            boom.localPosition=new(.10f+Min(0,pose.At.x-Girder),2.5625f,4.1f);
            for(int i=0;i<2;i++) rails[i].localPosition=new(i==0 ? -.62f : 1.6f,2.722f,-6.3f+Min(0,pose.At.y-Sill));
            // Chain and hook lean about the drum. Their meshes lie in the parked place.
            var turn=Leaning(pose);
            var drum=new Vector3(Parked.x,Drum,Parked.y);
            rig.Body("Hoist chain").SetLocalPositionAndRotation(drum-turn*drum,turn);
            rig.Body("Hoist hook").SetLocalPositionAndRotation(drum-turn*(drum+Vector3.up*pose.Drop),turn);
            int count=CeilToInt(pose.Drop/Link);
            if(count==shown) return;
            shown=count;
            for(int i=links.Count;i<count;i++)
            {
                var link=new GameObject("Chain link").transform;
                link.SetParent(rig.Body("Hoist chain"),false);
                link.localPosition=Vector3.down*(Link*(i+1));
                foreach(var part in chain)
                {
                    var shape=new GameObject(part.Name);
                    shape.transform.SetParent(link,false);
                    shape.AddComponent<MeshFilter>().sharedMesh=part.Mesh;
                    shape.AddComponent<MeshRenderer>().sharedMaterial=part.Renderer.sharedMaterial;
                }
                links.Add(link);
            }
            for(int i=0;i<links.Count;i++) links[i].gameObject.SetActive(i<count);
        }

        public void Dispose()
        {
            foreach(var link in links) if(link) Object.Destroy(link.gameObject);
            if(boom) Object.Destroy(boom.gameObject);
            foreach(var part in rails) if(part) Object.Destroy(part.gameObject);
            arm.Dispose();
            rail.Dispose();
        }

        // A steel cradle as wide as the stand, with the case on its lid. The feet
        // rest .8 m under the middle of the case, and the front faces the aisle.
        internal const float Rise=.80f;
        internal static readonly Quaternion Tilt=Quaternion.Euler(44,0,0);
        static readonly Vector3 Face=new(0,-.318f,-.628f);
        internal static readonly Vector3 Label=Face-Tilt*Vector3.forward*.013f;

        internal static Stamp Crate()
        {
            var c=new FreightCasting();
            var up=Quaternion.Euler(-90,0,0);
            var side=Quaternion.Euler(0,90,0);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Boot,new(s*430,-765,0),150,70,1150,12,5);
                c.Body(Alloy,new(0,-712,s*555),1180,46,64,12,5);
                c.Body(Alloy,new(s*565,-712,0),64,46,1046,12,5);
                c.Body(Alloy,new(0,-222,s*555),1180,52,64,14,6);
                c.Body(Alloy,new(s*565,-222,0),64,52,1046,14,6);
                // Pressed sides with two ribs each, a hand's breadth inside the posts.
                c.Body(Shell,new(0,-466,s*540),1046,440,24,20,6);
                c.Body(Shell,new(s*548,-466,0),1010,440,24,20,6,side);
                for(int k=-1;k<=1;k++)
                {
                    c.Body(Shell,new(k*300,-466,s*556),70,396,18,16,6);
                    c.Body(Shell,new(s*564,-466,k*300),70,396,18,16,6,side);
                }
                for(int e=-1;e<=1;e+=2)
                {
                    c.Body(Alloy,new(s*560,-466,e*550),76,76,470,16,7,up);
                    c.Body(Lock,new(s*560,-690,e*550),92,92,64,18,8,up);
                    c.Body(Lock,new(s*560,-206,e*550),92,92,40,18,8,up);
                    c.Body(Steel,new(s*560,-180,e*550),30,30,14,15,3,up);
                }
            }
            c.Body(Boot,new(0,-206,0),1080,1080,20,24,5,up);
            c.Body(Alloy,new(0,-190,0),560,360,14,24,4,up);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Steel,new(s*262,-160,0),34,60,240,10,4);
                c.Body(Lock,new(s*262,-124,0),46,18,150,8,3);
            }
            c.Body(Alloy,Face*1000+Tilt*Vector3.forward*44,790,170,70,30,8,Tilt);
            c.Body(Ink,Face*1000,680,118,20,18,5,Tilt);
            return new Stamp("Hauler crate",c);
        }
    }
}
