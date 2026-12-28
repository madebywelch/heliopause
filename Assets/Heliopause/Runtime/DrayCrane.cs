using System.Collections.Generic;
using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The bridge crane under the hauler's roof, the three stands it serves and the
    // two locks that hold a crate to each. The crane follows the work. Whoever puts
    // a case on a stand sees the hook come over and steady it while the locks close,
    // and the box on the front wall sends it anywhere else.
    sealed class DrayCrane : System.IDisposable
    {
        const float Travel=1.15f, Cross=.75f, Hoist=.85f, Link=.06f, Held=.35f, Locked=58;
        // Hook over the parked place, the three stands and the head of the ramp.
        readonly Vector2[] stops={new(.95f,3.87f),default,default,default,new(.3f,-7.9f)};
        const float Seat=2.032f;
        readonly ShipRig rig;
        readonly List<Transform> links=new();
        readonly KestrelModel.Part[] chain;
        readonly float[] stroke;
        Vector2 at;
        float drop, wait, shown=-1;
        int goal, work=-1;
        internal int Stop => goal;
        internal bool Moving { get; private set; }
        // Where the machine is, for its sound.
        internal Vector3 Trolley => rig.Root.TransformPoint(at.x,Seat+.4f,at.y);

        internal DrayCrane(ShipRig rig,KestrelModel model,ShipType ship)
        {
            this.rig=rig;
            stroke=new float[ship.Bays];
            at=stops[0];
            for(int i=0;i<ship.Bays;i++) stops[1+i]=new(ship.Bay(i).x,ship.Bay(i).z);
            var found=new List<KestrelModel.Part>();
            foreach(var part in model.Parts) if(part.Parent=="Hoist chain") found.Add(part);
            chain=found.ToArray();
        }

        // Once a stand has something new on it, or lost it.
        internal void Serve(int stand) => (work,goal)=(stand,1+stand);
        internal void Send(int stop)
        {
            work=-1;
            goal=Clamp(stop,0,stops.Length-1);
        }
        internal string Name(int stop) => stop==0 ? "front wall" : stop==stops.Length-1 ? "ramp" : "stand "+stop;
        internal int Next => (goal+1)%stops.Length;

        // Straight to a stop, as a save left it.
        internal void Settle(int stop)
        {
            Send(stop);
            at=stops[goal];
            drop=0;
            Pose();
        }

        internal void Tick(float dt)
        {
            var target=stops[goal];
            bool over=(target-at).sqrMagnitude<.0001f;
            // Never swing a lowered hook through the hold.
            float reach=over && work>=0 ? Seat-1.10f : 0;
            var (was,low)=(at,drop);
            if(over || drop>.01f) drop=MoveTowards(drop,reach,Hoist*dt);
            if(!over && drop<=.01f) at=new(MoveTowards(at.x,target.x,Cross*dt),MoveTowards(at.y,target.y,Travel*dt));
            if(over && work>=0 && drop==reach && (wait+=dt)>Held) (work,wait)=(-1,0);
            Moving=was!=at || low!=drop;
            if(Moving) Pose();
        }

        // Shuts and opens with the crate, whoever carries the news.
        internal void Grip(int stand,bool full,float dt)
        {
            float next=MoveTowards(stroke[stand],full ? 1 : 0,dt/.5f);
            if(next==stroke[stand]) return;
            stroke[stand]=next;
            foreach(string side in new[]{"inner","outer"}) rig.Turn($"Stand {stand+1} lock {side}",Locked*SmoothStep(0,1,next));
        }

        void Pose()
        {
            rig.Slide("Hoist bridge",at.y-stops[0].y);
            rig.Slide("Hoist trolley",at.x-stops[0].x);
            rig.Slide("Hoist hook",drop);
            int count=CeilToInt(drop/Link);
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
