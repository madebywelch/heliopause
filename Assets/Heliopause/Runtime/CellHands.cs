using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The pilot's own gloves on a fuel cell. The right one releases, carries
    // and fits it. In an exchange the left draws the old cell while the right
    // still holds the new one, then hands it over.
    internal sealed class CellHands
    {
        readonly Expedition game;
        readonly HeldTools tools;
        readonly Transform eye;
        readonly Hand right;
        Hand left;
        FuelCellBody load;
        Hand bearer;
        int hauled;
        // Clasp closes the glove on a cell it picks up. Fetch brings the cell
        // up from there, and heft is the arm giving under the weight.
        float clasp,fetch,heft,lift,swing,heading,startBail;
        Pose origin;

        internal sealed class Hand
        {
            internal readonly Transform Mount;
            internal readonly ToolGrip Grip;
            internal readonly float Side;
            // At the visor, where nothing here may move it.
            internal bool Lent;
            // Knuckles up on a level bail, whichever hand it is.
            internal Quaternion Glove => Quaternion.Euler(0,0,90*Side);
            internal Hand(Transform mount,ToolGrip grip,float side) { Mount=mount; Grip=grip; Side=side; }

            // Where the grip would sit with the arm hanging as the suit left it.
            Pose Hanging(Transform body)
            {
                var wrist=Grip.Wrist;
                var turn=Quaternion.LookRotation(wrist.position-Grip.Elbow.position,body.up);
                return new Pose(wrist.position-turn*new Vector3(Side*ToolGrip.Cuff.x,ToolGrip.Cuff.y,ToolGrip.Cuff.z),turn);
            }

            internal void Reach(Transform body,Vector3 at,Quaternion frame,float hold,float flare)
            {
                Bring(body,at,frame*Glove,hold,flare,1);
            }

            // Part of the way from where the arm hangs, with hold below one.
            internal void Bring(Transform body,Vector3 at,Quaternion turn,float hold,float flare,float scale)
            {
                if(!Grip.Wrist) return;
                Mount.localScale=Vector3.one*scale;
                var rest=hold<1?Hanging(body):default;
                Mount.SetPositionAndRotation(Vector3.Lerp(rest.position,at,hold),hold<1?Quaternion.Slerp(rest.rotation,turn,hold):turn);
                Grip.Pose(1,1,scale,flare);
            }
        }

        internal CellHands(Expedition game,HeldTools tools,Transform mount,ToolGrip grip)
        {
            this.game=game;
            this.tools=tools;
            eye=game.eyes.transform;
            right=new Hand(mount,grip,1);
        }

        internal Hand Right => right;

        internal Hand Left()
        {
            if(left!=null) return left;
            var mount=new GameObject("Left hand").transform;
            mount.SetParent(eye,false);
            return left=new Hand(mount,ToolGrip.Create(game,mount,true),-1);
        }

        // Returns true while the right hand is in use.
        internal bool Tick(bool free,float dt)
        {
            var cells=game.Cells;
            var held=free?cells.Held:null;
            bool working=cells.Grasp(out var work);
            // An arm cannot follow a cell the pilot has walked away from.
            if(working && (!free || Beyond(work.At))) { cells.DropGrasp(); working=false; }
            bool leaving=held!=null && cells.Releasing(held.Id);
            bool waiting=leaving && hauled!=0 && hauled!=held.Id && cells.Ledger.Find(hauled)?.Mounted==true;
            int id=held==null?0:!leaving?held.Id:waiting?hauled:0;
            // The right hand is seating the other cell, so the left keeps this one.
            var by=id==0?null:working && !waiting && work.Id!=id?Left():right;
            if(id!=hauled || by!=bearer) Take(id,by);
            if(id!=0) Haul(cells.Ledger.Find(id),waiting,dt);
            if(working) (waiting?Left():right).Reach(game.transform,work.At,work.Frame,work.Hold,.12f);
            if(left!=null && by!=left && !left.Lent && !(working && waiting)) left.Grip.Pose(0,0,1);
            return id!=0 && by==right || working && !waiting;
        }

        // Both gloves on the safety line, one pulling while the other reaches
        // ahead. Also the one that puts the hook on its rail.
        internal bool Line(Spacewalk walk)
        {
            float hold=SmoothStep(0,1,walk.Clasp), fasten=walk.Fasten;
            if(hold<=0 && fasten<=0 || Carrying) return false;
            var body=game.transform;
            if(hold<=0)
            {
                var hook=Lifeline.Hook(walk.Line.On);
                // Crouched, the rail is level with the eyes and the arm would cover the view.
                if(game.Feet.Crouched || (hook-eye.position).sqrMagnitude>1.45f*1.45f || Beyond(hook)) return false;
                Clutch(right,hook,Vector3.up,Mathf.SmoothStep(0,1,fasten));
                return true;
            }
            Clutch(right,walk.Hand(false,out var way),way,hold);
            Clutch(Left(),walk.Hand(true,out way),way,hold);
            return true;

            void Clutch(Hand hand,Vector3 at,Vector3 line,float weight)
            {
                // The cord runs through the fist, knuckles turned in and ahead.
                var knuckles=Vector3.ProjectOnPlane(body.rotation*new Vector3(-hand.Side*.75f,.25f,.6f),line);
                if(knuckles.sqrMagnitude<.01f) knuckles=Vector3.ProjectOnPlane(body.up,line);
                var turn=Quaternion.LookRotation(knuckles,line);
                // An arm on its way down opens the hand again.
                hand.Reach(body,at,turn*Quaternion.Inverse(hand.Glove),weight,Lerp(.9f,.2f,weight));
            }
        }

        bool Carrying => hauled!=0 || game.Freight?.CarriedBy(game.FreightPeer)!=null;

        bool Beyond(Vector3 at)
        {
            var to=eye.InverseTransformPoint(at);
            return to.z<-.1f || to.sqrMagnitude>2.7f*2.7f;
        }

        void Take(int id,Hand by)
        {
            if(id!=0 && id==hauled)
            {
                // Across to the other hand, from where it hangs.
                origin=new Pose(load.Root.position,load.Root.rotation);
                startBail=FuelCellKit.Raised;
                clasp=0;
                fetch=1;
            }
            else if(id!=0)
            {
                load??=new FuelCellBody(game.Cells,eye,true);
                bool known=game.Cells.Origin(id,out origin,out bool drawn);
                startBail=drawn?FuelCellKit.Drawn:0;
                // The glove is already on a cell it has just drawn.
                clasp=drawn?0:1;
                fetch=lift=known?1:0;
                if(!known) clasp=0;
                heft=1;
            }
            if(load!=null) load.Visible=id!=0;
            hauled=id;
            bearer=by;
            heading=eye.eulerAngles.y;
        }

        // 24 kg on a swinging bail. It leaves its rails where the drawer
        // stopped, drops as the arm takes the weight and lags every turn.
        void Haul(FuelCell cell,bool spare,float dt)
        {
            var cam=game.eyes;
            float side=bearer.Side, half=Tan(cam.fieldOfView*Deg2Rad*.5f);
            float span=Min(half/.625f,half*cam.aspect/1.08f);
            float scale=.86f*Min(1,span);
            lift=MoveTowards(lift,spare?.5f:1,dt/.3f);
            clasp=MoveTowards(clasp,0,dt/.18f);
            if(clasp==0) fetch=MoveTowards(fetch,0,dt/.42f);
            if(fetch==0) heft=MoveTowards(heft,0,dt/.95f);
            float raised=SmoothStep(0,1,lift), sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI;
            float turn=DeltaAngle(heading,eye.eulerAngles.y);
            heading=eye.eulerAngles.y;
            swing=Lerp(swing,Clamp(turn/Max(dt,.001f)*.045f,-9,9),1-Exp(-6*dt));
            float dip=heft*heft*Sin((1-heft)*7.2f);
            var grip=new Vector3(side*.07f*span,half*(-.215f-.62f*(1-raised)-.11f*dip+.026f*sway*Sin(2*phase)),.58f);
            // The face looks back up at the pilot. The forearm comes in from
            // the side at the height of the bail, over the top of the case.
            var attitude=Quaternion.Euler(16+5*dip,side*35-.5f*swing,3.4f*sway*Cos(phase)-swing);
            float bail=FuelCellKit.Raised;
            float t=SmoothStep(0,1,1-fetch);
            if(fetch>0)
            {
                bail=Lerp(startBail,FuelCellKit.Raised,t);
                var start=origin.position+origin.rotation*FuelCellKit.Grip(startBail);
                grip=Vector3.Lerp(eye.InverseTransformPoint(start),grip,t);
                attitude=Quaternion.Slerp(Quaternion.Inverse(eye.rotation)*origin.rotation,attitude,t);
                scale=Lerp(1,scale,t);
            }
            else
            {
                float clear=tools.Retract(eye,grip,attitude,FuelCellKit.Half,FuelCellKit.Handle,scale,dt);
                grip*=clear;
                scale*=clear;
            }
            var mount=bearer.Mount;
            var frame=eye.rotation*attitude;
            if(clasp>0) bearer.Reach(game.transform,eye.TransformPoint(grip),frame,SmoothStep(0,1,1-clasp),.12f);
            else
            {
                // Gripped towards the shoulder, which keeps the readout clear.
                var hold=attitude*new Vector3(side*.02f,0,0);
                mount.localPosition=grip+hold*scale;
                mount.localScale=Vector3.one*scale;
                mount.localRotation=attitude*bearer.Glove;
                bearer.Grip.Pose(1,raised,scale,.12f+1.3f*t);
                // The arm may have drawn the grip in along the line of sight.
                scale=mount.localScale.x;
                grip=mount.localPosition-hold*scale;
            }
            load.Pose(bail,0);
            load.Root.localScale=Vector3.one*scale;
            load.Root.SetPositionAndRotation(eye.TransformPoint(grip)-frame*FuelCellKit.Grip(bail)*scale,frame);
            load.Show(cell,false);
            game.Cells.Carry(cell.Id,new Pose(load.Root.position,load.Root.rotation));
        }

        internal void Dispose()
        {
            load?.Dispose();
            if(left==null) return;
            left.Grip.Dispose();
            if(left.Mount) Object.Destroy(left.Mount.gameObject);
        }
    }
}
