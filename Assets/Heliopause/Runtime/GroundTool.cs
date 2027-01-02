using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The earth mover. It takes ground up where the pilot aims, lays it down
    // again, or draws a place level. The hand is on one stroke at a time, which
    // grows with every step of the ground and becomes one record when it is done.
    sealed partial class GroundTool : IDisposable
    {
        internal const string BootsRefusal="Step back to pour here";
        internal const float Range=6, Full=40, Deepest=100, Least=.2f, Most=1.5f;
        // Longest stroke, and how long one stays in hand.
        internal const float Stretch=2.4f;
        const float Patience=1.6f;
        internal enum Work { None, Take, Give, Bore, Level }
        readonly Expedition game;
        readonly GroundStream stream;
        readonly CanSound can;
        readonly StoneLanding landing;
        readonly RaycastHit[] hits=new RaycastHit[12];
        Light spot;
        float quiet, hopper, seen, spun;
        // What has gone through the hose for the stroke in hand, and for those
        // that the owner of the ground has not answered yet.
        float moved;
        readonly List<(float volume,GroundChange change,double3 contact,uint request)> owed=new();
        readonly List<(GroundChange change,float since)> asked=new();
        readonly List<GroundChange> shown=new();
        readonly Track dig=new(), fill=new();
        int world=-1;

        internal float Hopper => hopper;
        internal void PackSoil(Inventory pack,float dt) =>
            pack.PackSoil(ref hopper,dt,GroundLog.Guest?GroundLog.Network:null);
        // The canister, as it looks right now.
        internal float Level => Mathf.Clamp01(seen/Full);
        internal double2 Place => new(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius);
        internal bool LooseLevel { get; private set; }
        internal bool Levels
        {
            get => game.Pack.Held==Inventory.Tool.Grip ? game.Pack.At(game.Pack.GripIndex).Level : LooseLevel;
            private set
            {
                int i=game.Pack.Held==Inventory.Tool.Grip?game.Pack.GripIndex:-1;
                if(i>=0)
                {
                    game.Pack.Store.Slots[i].Level=value;
                    game.Pack.Store.Revision++;
                }
                else LooseLevel=value;
            }
        }
        internal float Brush { get; private set; }=.8f;
        internal Work Doing { get; private set; }
        internal bool Lit => spot && spot.enabled;
        // Out in the hand, on open ground or at the earth in an open hatch.
        internal bool Ready => game.Pack.Function==Inventory.Tool.Mover && (game.Outside || game.AtEarth || ThroughSideDoor()) && Inventory.OnFoot(game) && !game.Pack.Open && !game.InOrbit;
        internal bool Free => Ready && !game.Paused && game.Walk?.Floating!=true;

        // The pilot can still be inside while the tool points out. ToolRay
        // checks the actual stroke against the steps, the hull and the ground.
        bool ThroughSideDoor()
        {
            if(game.ObservedHull!=ShipType.Swift || game.Hovering || game.HatchAperture<.98f) return false;
            var eye=game.eyes.transform;
            return eye.forward.x>0 && game.steps.HatchBounds.IntersectRay(new Ray(eye.position,eye.forward),out float d)
                && d<=Range;
        }

        internal static uint Clock(Expedition game) => (uint)Math.Max(0,game.EcologyTime);

        internal GroundTool(Expedition game)
        {
            this.game=game;
            GroundJudge.Veto=Veto;
            Layers=Profile.Deep;
            stream=new GroundStream(game);
            can=new CanSound(game);
            landing=new StoneLanding(game);
        }

        internal void DrawOil() => can.Draw();

        public void Dispose()
        {
            pumpView?.Dispose();
            Tripod?.Dispose();
            stream.Dispose();
            can.Dispose();
            landing.Dispose();
            if(spot) UnityEngine.Object.Destroy(spot.gameObject);
            Shader.SetGlobalVector(MarkTint,Vector4.zero);
            GroundJudge.Veto=null;
            GroundJudge.Reset();
        }

        // What a tool in one pair of hands can do. A guest's client can send
        // anything, so the owner of the ground holds every wish against this.
        // Lag has moved the pilot on by a step or two since he aimed.
        internal static bool Allowed(in GroundChange wish,double3 eye,float hopper,int? world=null)
        {
            const float slack=2.5f;
            double turn=2*Math.PI*RadiusOf(world??World), far=wish.X+wish.Run.x-eye.x, away=Math.IEEERemainder(wish.Z+wish.Run.z-eye.z,turn);
            double near=wish.X-eye.x, beside=Math.IEEERemainder(wish.Z-eye.z,turn);
            double Length(double x,double y,double z) => Math.Sqrt(x*x+y*y+z*z);
            if(Length(near,wish.Y-eye.y,beside)>Range+Stretch+slack || Length(far,wish.Y+wish.Run.y-eye.y,away)>Range+Stretch+slack ||
                math.length(wish.Run)>2*Stretch) return false;
            if(wish.Filter>=Matter.Quartz) return Mathf.Abs(wish.Radius-ChipRadius)<.001f && math.lengthsq(wish.Run)==0;
            if(wish.Kind==GroundKind.Dig) return !wish.Level && wish.Radius<=Most+.01f;
            return hopper>.01f && (!wish.Fine ? GroundJudge.Volume(wish.Radius,wish.Run)<=hopper*1.05f :
                wish.Form==GroundForm.Lump ? wish.Radius<=Most+.01f : wish.Crest<=Most+.06f && wish.Radius<=Skirt/math.tan(GroundField.Heap)+.01f);
        }

        string Veto(int world,GroundChange change)
        {
            if(change.Kind==GroundKind.Dig)
                return IntactHeight(change.X,change.Z)-change.Y-Mathf.Min(0,change.Run.y)>Deepest?"The tool goes no deeper than 100 m":null;
            float tan=math.tan(GroundField.Heap);
            float Rise(double x,double y,double z)
            {
                var q=new float2((float)(x-change.X),(float)Math.IEEERemainder(z-change.Z,2*Math.PI*Radius));
                float run=math.lengthsq(change.Run.xz), t=run>0?math.saturate(math.dot(q,change.Run.xz)/run):0;
                float down=math.length(q-change.Run.xz*t), top=change.Y+(change.Fine?t*change.Run.y:0);
                if(change.Fine && change.Form==GroundForm.Lump)
                    return down>change.Radius?float.MinValue:top+math.sqrt(change.Radius*change.Radius-down*down)-(float)y;
                // The crest of a mound from the tool is round or flat.
                float fall=!change.Fine?down*tan:tan*(change.Form==GroundForm.Pad?math.max(0,down-change.Crest):
                    math.sqrt(down*down+change.Crest*change.Crest)-change.Crest);
                return fall>change.Radius*tan?float.MinValue:top-fall-(float)y;
            }
            bool Near(double x,double z) => Math.Abs(x-change.X)<40 && Math.Abs(Math.IEEERemainder(z-change.Z,2*Math.PI*Radius))<40;
            string Around(double x,double y,double z,Quaternion pose,Vector3 feet,bool outside,ShipType ship,float ramp,float slope)
            {
                if(!Near(x,z)) return null;
                var p=pose*feet;
                // A heap that starts over his head lies on a roof. The tool lifts him.
                if(outside && !change.Fine && Rise(x+p.x,y+p.y,z+p.z)>.35f && change.Y-change.Radius*tan<y+p.y+1.8) return BootsRefusal;
                foreach(var station in Kestrel.Active ? ship.Form.Stations : LandingSupport.Stations)
                {
                    p=pose*station;
                    if(Rise(x+p.x,y+p.y,z+p.z)>-.15f) return "Too close to a ship";
                }
                foreach(var foot in ship.Gear?.Feet ?? LandingGear.Feet)
                {
                    p=pose*foot;
                    if(Rise(x+p.x,y+p.y,z+p.z)>.25f) return "Too close to a ship";
                }
                // Nor on a stern ramp that is down, where a heap from one pair of
                // hands is hardly a metre wide.
                var (sill,tip)=ramp>.5f ? SternGate.Line(ship,slope) : default;
                for(int i=1;i<=20 && ramp>.5f;i++)
                for(int side=-3;side<=3;side++)
                {
                    p=pose*(Vector3.Lerp(sill,tip,.05f*i)+Vector3.right*(.63f*side));
                    if(Rise(x+p.x,y+p.y,z+p.z)>.02f) return "Too close to a ship";
                }
                return null;
            }
            if(!game.InOrbit && Around(game.Latitude*Radius,game.Local.Position.y,game.SurfaceAngle*Radius,game.Rotation,
                game.transform.position,game.Outside,game.Hull,game.CargoRamp?.Progress??0,game.CargoRamp?.SlopeDegrees??0) is string own) return own;
            if(game.Crew?.Active!=true) return null;
            foreach(var pilot in game.Crew.Pilots)
            {
                if(pilot.Peer==game.Crew.LocalPeer || game.Crew.Pilot(pilot.Aboard) is not CrewPilot deck) continue;
                var f=deck.Frame;
                if(f.World==world && !f.Orbit && !f.InTransfer && Around(f.Latitude*Radius,f.Altitude,f.Longitude*Radius,f.Rotation,
                    pilot.Frame.Feet,pilot.Frame.Outside,deck.Hull,f.RampProgress,f.RampSlope) is string reason) return reason;
            }
            return null;
        }

        // Firm ground takes up more room once it is broken. Spoil already does.
        internal static float Bank(ref float hopper,in GroundJudge.Yield got) =>
            hopper=Mathf.Clamp(hopper+(got.soil+got.rock)*GroundJudge.Bulk+got.spoil-got.poured,0,Full);

        // The host has judged a stroke of this pilot and says what it gave.
        internal void Receipt(in GroundJudge.Yield got,float held,GroundKind kind,uint request=0)
        {
            hopper=held;
            Answer(got,kind,request);
        }

        // Fallen crumbs follow their parent judgment before the next stroke.
        double3? receiptContact;
        void Answer(in GroundJudge.Yield got,GroundKind kind,uint request=0)
        {
            bool block=false;
            if(!got.crumb)
            {
                // Answers come in the order of the questions. When nothing came of
                // one, nobody else will ever hear of it.
                receiptContact=null;
                int index=owed.FindIndex(stroke=>stroke.request==request);
                if(index>=0)
                {
                    var one=owed[index];
                    owed.RemoveAt(index);
                    receiptContact=one.contact;
                    block=one.change.Block;
                    // A guest may hear about a new floor before seeing it.
                    if(got.refusal==GroundJudge.FloorRefusal && one.change.Filter==Matter.Soil)
                        refusedDig=one.change;
                    Piece(one.change,one.contact,got);
                    bool nothing=got.Volume+got.poured<=0;
                    if(nothing) GroundLedger.Drop(World,one.change);
                    // Strokes in one place can be alike to the centimetre. Each answer settles
                    // one of them, or a refused one would stay in the ground behind its twin.
                    // A guest's record can come after the answer, so his good ones wait for it.
                    if(nothing || !GroundLog.Guest)
                    {
                        int at=asked.FindIndex(a => a.change.Same(one.change));
                        if(at>=0) asked.RemoveAt(at);
                    }
                }
            }
            // A completed cut must be heard even after a recent aiming hint.
            // An empty refusal is a cancelled stroke during reset.
            if(block && got.ore<=0)
                Hint(got.refusal??"Cut failed. Try again",true);
            else if(!string.IsNullOrEmpty(got.refusal))
            {
                if(kind==GroundKind.Fill) fillRefused=true;
                Hint(got.refusal);
            }
            else if(block && got.ore>0)
            {
                // A whole stone never goes into the fractional seam tally,
                // even for poor gold that would count as dust in a soil cut.
                var lump=Heliopause.Stuff.Lump(got.best,got.grade);
                game.Goods.Flight.CatchBlock(lump,receiptContact.Value);
                if(got.ore>1.5f*IslandStream.OreBlock.Lump) game.Goods.Flight.CatchBlock(lump,receiptContact.Value);
            }
            else if(got.ore>.01f && !game.Goods.Found(got,receiptContact) && !GroundJudge.Dusty(got)) Said?.Invoke(FormattableString.Invariant($"{Crafting.Plain(got.best)} {got.ore:0.00} m³ · {100*got.grade:0}%"));
            if(kind==GroundKind.Dig && got.soil+got.rock+got.spoil>0 && hopper>=Full) Hint("Canister full. Extra earth is lost");
        }

        void Hint(string text,bool priority=false)
        {
            if(text.Length==0 || !priority && Time.time<quiet) return;
            quiet=Time.time+3;
            Said?.Invoke(text);
        }

        internal event Action<string> Said;
    }
}
