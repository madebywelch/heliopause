using UnityEngine;

namespace Heliopause
{
    // The door of a hull with a plan and the ladder under it. The door is a plug: it
    // comes out of its seal and then runs along the hull. The ladder follows the door
    // and the ground, so nobody has to think of it: down while the door is open and
    // there is room for it, shorter while the ship sinks, away when the door shuts.
    public sealed partial class BoardingSteps
    {
        const float PlugOut=.135f, PlugAft=1.24f;
        // Seconds for the rails, the ladder, and for a ladder that something has hit.
        const float RailTime=.45f, DropTime=1.1f, Spring=.35f, Shy=1.5f;
        // How deep the ground may lie under the hinge, beyond the last rung.
        const float Hang=1.1f;
        ShipRig hoist;
        BoardingLadder ladder;
        BoxCollider plugLeaf;
        TouchPlate panel;
        float depth, struck;
        int sensed=-1;
        string Door => game.Hull.Air.Leaf(ShipAir.Control.Hatch);

        internal bool Laddered => ladder!=null;
        internal BoardingLadder Ladder => ladder;
        // The one thing that everybody else asks: whether the way through the open door is
        // free. A stair has to be down for it. A ladder is never in it.
        internal bool Clear => Laddered || Deployment==1;

        void InitializeHoist(ShipRig rig)
        {
            hoist=rig;
            var door=rig.Leaf(Door);
            game.hatch=rig.Body(Door);
            game.seal=door;
            // Once it has slid away the plug is a plate beside the opening. The
            // seal is off then, as on every ship.
            plugLeaf=new GameObject("Crew door leaf").AddComponent<BoxCollider>();
            plugLeaf.transform.SetParent(game.hatch,false);
            plugLeaf.transform.localPosition=door.transform.localPosition;
            plugLeaf.size=door.size;
            panel=rig.Control(Door);
            ladder=new BoardingLadder(rig.Root,game.Hull);
            pitch=extension=0;
            Deployment=0;
            RampTip=ladder.Tip;
            Slide(0);
        }

        void OnDestroy() => ladder?.Dispose();

        // The ladder cannot bring anyone in or out. The line from the door does, as from
        // a wreck.
        internal bool Stranded => Laddered && Grounded && sampled && (Parked || Fallback);

        // The control beside the door, on either face of the wall, or its open leaf.
        internal bool IsSwitch(Collider hit) => panel?.Owns(hit)==true || hoist!=null && hit==plugLeaf;

        // Out of the seal first, then aft, in one stroke of the visible aperture.
        internal static Vector3 Plug(float stroke)
        {
            float aft=Mathf.Clamp01((stroke-.18f)/.82f);
            return new(-PlugOut*Mathf.Min(1,stroke/.18f),0,-PlugAft*aft*aft*(3-2*aft));
        }

        void SlidePlug(float t)
        {
            if(hoist.Works!=null) hoist.Open(Door,Mathf.SmoothStep(0,1,t));
            else game.hatch.localPosition=Plug(Mathf.SmoothStep(0,1,t));
            game.seal.enabled=t<.98f;
            plugLeaf.enabled=!game.seal.enabled;
            panel.Show(t,false);
        }

        // Rungs that somebody can take hold of now.
        internal bool LadderReady => Laddered && !Parked && !game.Lost && ladder.Rails==1 && game.HatchAperture>.9f;
        internal Rungway Rungs()
        {
            Feel();
            return ladder.Refresh(depth);
        }

        // Somebody stands in the open door or on the ladder.
        internal bool OnSill(Vector3 feet) => Laddered && game.HatchAperture>.9f && ladder.Holds(feet) && feet.y>-.3f;
        internal bool OnLadder(Vector3 feet) => Laddered && ladder.Holds(feet);

        // A vehicle that runs into it pushes it up. It comes down when the way is free.
        internal bool Gives(Collider hit)
        {
            if(hit.name!=BoardingLadder.Name) return false;
            if(ladder?.Owns(hit)==true) struck=Shy;
            return true;
        }

        void Feel()
        {
            if(sensed==Time.frameCount) return;
            sensed=Time.frameCount;
            depth=game.InOrbit ? float.PositiveInfinity : ladder.Depth(8);
        }

        bool VehicleNear()
        {
            foreach(var vehicle in game.Vehicles)
                if(vehicle.Root && (vehicle.Root.position-ladder.Hinge+Vector3.up).sqrMagnitude<2.1f*2.1f) return true;
            return false;
        }

        void TickLadder(float dt)
        {
            if(dt<=0 || game.Lost) return;
            parked=Grounded && !Overturned && game.Local.Embedded && ((game.Rotation*Vector3.up).y<.8f || game.HatchCover>.25f);
            struck=Mathf.Max(0,struck-dt);
            if(struck>0 && VehicleNear()) struck=Mathf.Max(struck,.2f);
            bool open=game.HatchRequested && game.HatchAperture>.35f && !game.InOrbit && !Overturned && !Parked && game.Airspeed<Expedition.Brisk;
            // Nothing below it can have changed while it is away and the door is shut.
            if(open || ladder.Out>0 || !sampled || Time.time>=retry) { Feel(); retry=Time.time+.5f; }
            sampled=true;
            Fallback=Grounded && depth>BoardingLadder.Length+BoardingLadder.Full+Hang;
            bool room=struck<=0 && ladder.Room(depth);
            float rails=Mathf.MoveTowards(ladder.Rails,open || ladder.Out>0 ? 1 : 0,dt/RailTime);
            float way=Mathf.MoveTowards(ladder.Out,open && room && ladder.Rails>.6f ? 1 : 0,dt/(open && !room ? Spring : DropTime));
            // It gives way to the ground at once and follows it down at its own pace.
            float most=Mathf.Clamp(depth-BoardingLadder.Length,0,BoardingLadder.Full);
            float reach=way<1 || most<ladder.Reach ? most : Mathf.MoveTowards(ladder.Reach,most,1.3f*dt);
            if(way<1 && ladder.Out==1) reach=ladder.Reach;
            else if(way<ladder.Out) reach=Mathf.Min(ladder.Reach,most);
            Set(rails,way,reach);
        }

        // Three numbers that friends get as well: the rails, the ladder and its length.
        void Set(float rails,float way,float reach)
        {
            (pitch,Deployment,extension)=(rails,way,reach);
            ladder.Pose(rails,way,reach);
            RampTip=ladder.Tip;
        }

        // Centre, direction and half length of the rungs, for the plants below.
        internal (Vector3 center,Vector3 run,float half) HoistFlight
        {
            get
            {
                float half=.5f*Mathf.Max(.2f,ladder.Hinge.y-ladder.Tip.y);
                var run=new Vector3(.02f*game.Hull.Entry.Out,-1,0).normalized;
                return (ladder.Hinge+run*half,run,half);
            }
        }
    }
}
