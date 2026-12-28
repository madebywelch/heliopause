using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Out of the rain the pilot wipes the glass once with the side of a glove.
    // The path on the glass is an arc about the elbow, in the same half screen
    // heights as the drops. Hand and water both follow it, so neither can miss
    // the other.
    internal sealed class VisorWipe
    {
        // Seconds for the arm to come up, to cross and to go down again.
        const float Up=.32f, Across=.50f, Down=.34f, Apart=20;
        // The glove works a hand's width from the eye, a little further out
        // than the real dome, or it would black out the view.
        const float Glass=.205f, View=.625f, Reach=2.05f, Inner=1.73f, Outer=2.78f;
        readonly Expedition game;
        readonly CellHands hands;
        readonly Transform eye;
        readonly Mesh glove=ToolGrip.MakeGlove(Glove.Shape.Flat);
        readonly System.Random chance=new(4177);
        CellHands.Hand arm;
        float time, pace, drop, tilt, from, to, last=float.NegativeInfinity;
        bool falling;
        Vector2 elbow;

        internal bool Active => arm!=null;
        // Which hand is at the glass: 1 right, -1 left, 0 none.
        internal float Side => arm?.Side??0;

        internal VisorWipe(Expedition game,CellHands hands)
        {
            this.game=game;
            this.hands=hands;
            eye=game.eyes.transform;
            // Its glove is made now. Made on the first wipe it would cost that frame.
            hands.Left();
        }

        // spare: on foot with nothing in both hands. held: what the right one has.
        internal void Tick(bool spare,Tool held,float dt)
        {
            var visor=game.Visor;
            bool free=spare && !game.Feet.Climbing && !game.Pack.Scoped && held is not (Tool.Builder or Tool.Kit or Tool.Mover);
            if(arm==null)
            {
                visor.Wiping=free && visor.Drenched && visor.Dry>0 && Time.time-last>Apart;
                // A step under cover takes a second or two to be sure of.
                if(!visor.Wiping || visor.Dry<(game.Outside && !game.Home.Indoors?1.3f:.6f)) return;
                Begin(held);
            }
            if(!free) Drop();
            Move(dt);
        }

        void Begin(Tool held)
        {
            float Vary(float by) => ((float)chance.NextDouble()*2-1)*by;
            arm=held!=Tool.None || chance.Next(3)==0?hands.Left():hands.Right;
            arm.Lent=true;
            arm.Grip.Wear(glove);
            time=0;
            drop=1;
            falling=false;
            pace=1+Vary(.09f);
            tilt=26+Vary(5);
            // Down beside the shoulder, so the wrist stays as straight as a real one.
            // Ice grows along the lower rim, so the hand goes for it further down.
            bool ice=game.Visor.Icy;
            elbow=new Vector2(arm.Side*((ice?.95f:1.25f)+Vary(.07f)),(ice?-2.72f:-1.90f)+Vary(.07f));
            from=arm.Side*.24f;
            to=-arm.Side*(1.18f+Vary(.06f));
            last=Time.time;
            game.Visor.Wipe(elbow,Inner,Outer,from,ice?.35f:1);
        }

        // Let the arm fall. What it has wiped so far stays wiped.
        internal void Drop() => falling=true;

        internal void End()
        {
            if(arm==null) return;
            arm.Grip.Pose(0,0,1);
            arm.Grip.Wear(null);
            arm.Lent=false;
            arm=null;
            game.Visor.Wiping=false;
        }

        void Move(float dt)
        {
            float before=time;
            time+=dt*pace;
            const float touch=.8f*Up, leave=touch+.92f*Across;
            if(falling) drop=Max(0,drop-dt/.14f);
            if(drop==0 || time>=leave+Down) { End(); return; }
            if(before<touch+.04f && time>=touch+.04f && game.sounds) game.sounds.Suit.Wipe();
            float t=Clamp01((time-touch)/Across), angle=Lerp(from,to,t*t*(3-2*t));
            float raised=Min(SmoothStep(0,1,time/Up),1-SmoothStep(0,1,(time-leave)/Down))*SmoothStep(0,1,drop);
            if(time>touch && time<touch+Across && !falling) game.Visor.Sweep(angle);

            var cam=game.eyes;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), scale=half/View, side=arm.Side;
            var away=new Vector2(Sin(angle),Cos(angle));
            var at=(elbow+away*Reach)*(half*Glass);
            // It meets the glass on the way across and lifts off at the end.
            float off=.045f*(1-SmoothStep(0,1,Min(t,1-t)*6));
            // The palm faces the eye, fingers along the arc's radius, and the
            // edge of the little finger leads with the thumb held off the glass.
            var reach=new Vector3(away.x,away.y,-.14f).normalized;
            var thumb=Quaternion.AngleAxis(-side*tilt,reach)*(side*new Vector3(away.y,-away.x,0));
            // Up against a wall the whole hand comes closer along the sight lines.
            float room=Physics.Raycast(eye.position,eye.forward,out var wall,.30f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                ?Max(.4f,(wall.distance-.02f)/.28f):1;
            // The elbow swings out as the hand crosses, which keeps the forearm
            // within some 20 degrees of the line of the hand.
            float flare=-.59f-.88f*side*angle;
            arm.Bring(game.transform,eye.TransformPoint(new Vector3(at.x,at.y,Glass-.028f*scale+off)*room),
                eye.rotation*Quaternion.LookRotation(reach,thumb),raised,flare,Lerp(1,scale*room,raised));
        }

        internal void Dispose()
        {
            End();
            Object.Destroy(glove);
        }
    }
}
