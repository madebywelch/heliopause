using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Where a working glove belongs. Hold runs from the hanging arm to the
    // cell, and the frame is the cell's own.
    internal struct CellGrasp
    {
        internal int Id;
        internal Vector3 At;
        internal Quaternion Frame;
        internal float Hold;
        internal bool Drawing; // On its way out of the mount.
    }

    // One mount in a trike or dock. It follows the ledger and plays the
    // difference: lever, bail and slide on the way out, the reverse going in.
    // When this pilot does the work the glove reaches the lever first and
    // stays with the cell. A crewmate's swap plays without it.
    internal sealed class CellSocket
    {
        enum Act { Rest, Reach, Withdraw, Approach, Insert, Part }
        const float Throw=.22f, Regrip=.32f, Pull=.5f; // Lever, then bail, then rails.
        const float Reach=.2f, Out=.85f, Approach=.26f, In=.62f, Part=.24f;
        readonly FuelCells owner;
        internal readonly CellPlace Place;
        internal readonly int Slot;
        internal readonly Transform Mount, Shield;
        FuelCellBody body;
        Act act;
        int ship, shown;
        float phase, clock, bail, lever;
        bool live, gloved;
        Pose from;

        internal CellSocket(FuelCells owner,CellPlace place,int slot,Transform mount,Transform shield,int ship=-1)
        {
            this.owner=owner;
            this.ship=ship;
            Place=place;
            Slot=slot;
            Mount=mount;
            Shield=shield;
            owner.Sockets.Add(this);
        }

        // One dock is drawn for whichever ship the pilot is aboard. Another
        // ship's cells were always there, so nothing moves and nothing sounds.
        internal int Ship
        {
            get => ship;
            set
            {
                if(ship==value) return;
                ship=value;
                Clear();
            }
        }

        void Clear()
        {
            if(body!=null) body.Visible=false;
            act=Act.Rest;
            shown=0;
            phase=clock=0;
            live=gloved=false;
        }

        internal FuelCell Cell => owner.Ledger.At(Place,ship,Slot);
        bool Leaving => act is Act.Reach or Act.Withdraw;
        internal bool Releasing(int id) => Leaving && shown==id && Mount.gameObject.activeInHierarchy;

        // The opening has to face the reader. Nobody reaches a bay through
        // the saddle or from behind the wall.
        internal bool Hit(Ray ray,out float distance)
        {
            distance=0;
            if(!Mount || !Mount.gameObject.activeInHierarchy) return false;
            var p=Mount.InverseTransformPoint(ray.origin);
            var d=Mount.InverseTransformDirection(ray.direction);
            if(d.z<.08f || p.z>-FuelCellKit.Half.z) return false;
            distance=(-FuelCellKit.Half.z-p.z)/d.z;
            var at=p+d*distance;
            return Abs(at.x)<FuelCellKit.Half.x+.012f && Abs(at.y)<FuelCellKit.Half.y+.012f;
        }

        internal bool Grasp(out CellGrasp hand)
        {
            hand=default;
            if(!gloved || act==Act.Rest || !Mount.gameObject.activeInHierarchy) return false;
            var seat=body.Root;
            // Off the lever and onto the bail before the drawer moves.
            float t=SmoothStep(0,1,(phase-Throw)/(Regrip-Throw));
            var at=Vector3.Lerp(FuelCellKit.Tip(lever),FuelCellKit.Grip(bail),act==Act.Approach?1:t);
            hand=new CellGrasp { Id=shown, At=seat.position+seat.rotation*at, Frame=seat.rotation, Drawing=Leaving,
                Hold=act==Act.Reach?SmoothStep(0,1,1-clock):act==Act.Part?SmoothStep(0,1,clock):1 };
            return true;
        }

        // The pilot walked off or needs the hand. The cell finishes alone.
        internal void Drop() => gloved=false;

        internal void Tick(float dt)
        {
            var cell=Cell;
            int id=cell?.Id??0;
            if(shown!=0 && shown!=id && !Leaving)
            {
                gloved=owner.Held?.Id==shown;
                act=Act.Reach;
                clock=gloved?1:0;
            }
            if(act==Act.Reach && (clock=MoveTowards(clock,0,dt/Reach))==0)
            {
                act=Act.Withdraw;
                owner.Play(CellCue.Release,Mount.position);
            }
            else if(act==Act.Withdraw) Withdraw(dt);
            if(act is Act.Rest or Act.Part && shown==0 && id!=0) Receive(id);
            else if(act==Act.Approach && (clock=MoveTowards(clock,0,dt/Approach))==0)
            {
                act=Act.Insert;
                owner.Play(CellCue.Slide,Mount.position);
            }
            else if(act==Act.Insert) Insert(dt);
            else if(act==Act.Part && (clock=MoveTowards(clock,0,dt/Part))==0) act=Act.Rest;
            live=true;
            if(shown==0) return;
            lever=SmoothStep(0,1,phase/Throw)*FuelCellKit.Unlatched;
            bail=SmoothStep(0,1,(phase-Regrip)/(Pull-Regrip))*FuelCellKit.Drawn;
            float slide=SmoothStep(0,1,(phase-Pull)/(1-Pull));
            var seat=new Pose(Mount.TransformPoint(0,0,-slide*FuelCellKit.Stroke),Mount.rotation);
            if(act==Act.Approach)
            {
                float t=SmoothStep(0,1,1-clock);
                bail=Lerp(FuelCellKit.Raised,FuelCellKit.Drawn,t);
                seat=new Pose(Vector3.Lerp(from.position,seat.position,t),Quaternion.Slerp(from.rotation,seat.rotation,t));
            }
            body.Pose(bail,lever);
            body.Root.SetPositionAndRotation(seat.position,seat.rotation);
            if(owner.Ledger.Find(shown) is FuelCell content) body.Show(content,!Leaving && phase==0 && owner.Charging(content));
        }

        void Receive(int id)
        {
            body??=new FuelCellBody(owner,Mount);
            body.Visible=true;
            shown=id;
            gloved=owner.Placed(id);
            phase=live?1:0;
            act=!live?Act.Rest:owner.FromHand(id,out from)?Act.Approach:Act.Insert;
            clock=1;
        }

        void Withdraw(float dt)
        {
            float next=MoveTowards(phase,1,dt/Out);
            if(phase<Pull && next>=Pull) owner.Play(CellCue.Slide,Mount.position);
            phase=next;
            if(phase<1) return;
            owner.Released(shown,new Pose(body.Root.position,body.Root.rotation),true);
            body.Visible=false;
            act=Act.Rest;
            shown=0;
        }

        void Insert(float dt)
        {
            // Its weight carries the drawer home once it is moving.
            phase=MoveTowards(phase,0,dt/In*(phase>Pull?Lerp(1.9f,1,phase):1.1f));
            if(phase>0) return;
            act=Act.Part;
            clock=1;
            body.Wake();
            owner.Play(CellCue.Latch,Mount.position);
        }

        // Out of sight there is nothing to act out.
        internal void Rest() => Clear();

        internal void Dispose()
        {
            owner.Sockets.Remove(this);
            body?.Dispose();
        }
    }

    // The receivers either side of a trike's spine, below the saddle.
    internal sealed class TrikeCells : IDisposable
    {
        readonly CellSocket[] sockets=new CellSocket[CellLedger.Bays];

        // Port first. The drawers follow the fall of the lower frame rail.
        internal static Pose Seat(int bay) => new(new Vector3(bay==0?-.122f:.122f,.5936f,-.025f),
            Quaternion.Euler(3.6f,0,0)*Quaternion.Euler(0,bay==0?90:-90,0));

        internal TrikeCells(FuelCells owner,TrikeModel bike,int ship)
        {
            for(int i=0;i<sockets.Length;i++)
            {
                // The drawers ride on the sprung body. The solid shape stays on the root.
                var mount=FuelCellKit.Build(FuelCellKit.Part.Receiver,bike.Body);
                mount.name="Fuel cell bay "+(i+1);
                var seat=Seat(i);
                mount.SetLocalPositionAndRotation(seat.position,seat.rotation);
                sockets[i]=new CellSocket(owner,CellPlace.Bay,i,mount,bike.Root,ship);
            }
        }

        // The session assigns a peer number after the solo ship was built.
        internal void Tick(int ship,float dt)
        {
            foreach(var socket in sockets)
            {
                socket.Ship=ship;
                socket.Tick(dt);
            }
        }

        internal void Rest() { foreach(var socket in sockets) socket.Rest(); }
        public void Dispose() { foreach(var socket in sockets) socket.Dispose(); }
    }

    // Four slots on the port wall aft of the service reel, clear of the wheel
    // track. The cells charge from the same metered bus as the trike line.
    internal sealed class CellDock : IDisposable
    {
        internal static readonly Vector3 Center=new(-2.039f,1.21f,-15.62f);
        internal static readonly Quaternion Facing=Quaternion.Euler(0,-90,0);
        static readonly Color Frost=new(.71f,.84f,.88f),Teal=new(.32f,1,.80f),Amber=new(1,.62f,.2f),Rule=new(.09f,.17f,.19f);
        readonly FuelCells owner;
        readonly CellSocket[] sockets=new CellSocket[CellLedger.Slots];
        readonly Panel status;
        int drawn=int.MinValue;

        internal static Vector3 Seat(int slot) => new((slot%2==0?-1:1)*.2f,slot<2?.054f:-.138f,0);

        internal CellDock(FuelCells owner,Transform hold,bool solid)
        {
            this.owner=owner;
            var root=FuelCellKit.Build(FuelCellKit.Part.Dock,hold);
            root.name="Fuel cell dock";
            root.SetLocalPositionAndRotation(Center,Facing);
            if(solid)
            {
                // The cabinet only. A cell adds nothing a walker could catch.
                var box=root.gameObject.AddComponent<BoxCollider>();
                box.center=new(0,-.013f,.018f);
                box.size=new(.86f,.49f,.14f);
            }
            for(int i=0;i<sockets.Length;i++)
            {
                var mount=FuelCellKit.Build(FuelCellKit.Part.Receiver,root);
                mount.name="Dock slot "+(i+1);
                mount.localPosition=Seat(i);
                sockets[i]=new CellSocket(owner,CellPlace.Dock,i,mount,root);
            }
            var face=new GameObject("Dock status").transform;
            face.SetParent(root,false);
            face.localPosition=new(0,.193f,-.0405f);
            status=new Panel(face,owner.Typeface,owner.Ink);
        }

        internal void Tick(int ship,float dt)
        {
            foreach(var socket in sockets)
            {
                socket.Ship=ship;
                socket.Tick(dt);
            }
            int docked=0,filling=0,ready=0,state=owner.Atlas;
            foreach(var socket in sockets)
            {
                var cell=socket.Cell;
                state=state*31+(cell==null?-1:cell.Percent);
                if(cell==null) continue;
                docked++;
                if(cell.Percent==100) ready++;
                else if(owner.Charging(cell)) filling++;
            }
            state=state*31+filling;
            if(state==drawn) return;
            drawn=state;
            string line=docked==0?"NO CELLS DOCKED":filling>0?$"CHARGING {filling}":ready==docked?$"{ready} READY":"LOW SHIP POWER";
            var tint=filling>0?Teal:docked>ready?Amber:Frost;
            status.Text(-166,-6.5f,line,18,tint,false,152);
            for(int i=0;i<sockets.Length;i++)
            {
                float x=8+i*41;
                var cell=sockets[i].Cell;
                status.Text(x,-6,(i+1).ToString(),12,Frost);
                status.Bar(x+10,0,24,9,Rule);
                if(cell!=null) status.Bar(x+10,0,Max(1,24*cell.Level),9,cell.Level<=.2f?Amber:Teal);
            }
            status.Present();
        }

        public void Dispose()
        {
            foreach(var socket in sockets) socket.Dispose();
            status.Dispose();
        }
    }
}
