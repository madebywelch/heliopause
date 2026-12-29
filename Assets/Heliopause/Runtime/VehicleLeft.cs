using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A vehicle that the ship has flown away from. It stands on its planet, not
    // in the ship's frame, until somebody mounts it or it is winched home.
    public abstract partial class Vehicle
    {
        const float Seen=450;
        internal Perch? Left { get; private set; }
        bool near,overflown;
        // In view. Any farther away it is a line in the save and nothing else.
        internal bool InView { get; private set; }=true;
        // On ground that is laid out and solid, or with the ship.
        internal bool Here => !Gone && (Left==null || near);
        // The deck has its own gravity in flight, and the ground is out of reach.
        bool Aloft => Left==null && (game.InOrbit || game.Hovering);

        // Any wheel on the deck or the ramp.
        internal bool OnShip
        {
            get
            {
                if(Left!=null) return false;
                return Loose ? Caged || OnDeck(Root.position) : Carried;
            }
        }

        bool Carried
        {
            get
            {
                Physics.SyncTransforms();
                var up=OnDeck(Root.position)?Vector3.up:GravityUp;
                foreach(var wheel in Spec.Wheels)
                    if(Support(Root.TransformPoint(wheel.X,0,wheel.Z),up,.38f,out _,true) && !Earth(footing)) return true;
                return false;
            }
        }

        // Its place on the planet, for a save. None on the deck, on the ramp or in flight.
        internal Perch? Outside => Left ?? (Gone || Aloft || Inside || OnShip ? null : Perch.Capture(game,Root.position,Root.rotation));

        // The ship is lifting off. One in the way of the ramp goes to its berth,
        // and if there is no room, to the ground beside it.
        internal void Leave()
        {
            if(Left!=null || Riding || Gone || Hung) return;
            bool aboard=OnShip;
            if(aboard && ToBerth()) return;
            DisconnectService();
            Moor(Perch.Capture(game,Root.position,Root.rotation));
            near=overflown=true;
            if(!aboard) return;
            var from=new Vector3(0,Ramp.Tip.y,Mathf.Min(Ramp.Tip.z,Hold.Hinge.z)-Spec.HalfBase-1.5f);
            var yaw=Quaternion.FromToRotation(Vector3.up,GravityUp)*Quaternion.Euler(0,Root.eulerAngles.y,0);
            for(int ring=0;ring<=40;ring++)
                for(int k=0,n=Mathf.Max(1,4*ring);k<n;k++)
                    if(Park(from+Quaternion.Euler(0,360f*k/n,0)*new Vector3(0,0,-.5f*ring),yaw,GravityUp,12,.86f) && !Carried) return;
            var spot=Left.Value;
            spot.Ground(0);
            Left=spot;
        }

        // Its own berth, or the free floor nearest to it.
        internal bool ToBerth()
        {
            foreach(var berth in Berths()) if(RestorePark(berth.position,berth.rotation)) return true;
            return false;
        }

        IEnumerable<Pose> Berths()
        {
            var berth=Hold.Start(Spec);
            for(int i=0;i<=24;i++)
                foreach(int side in new[]{-1,1})
                    yield return new Pose(berth.position+Vector3.forward*(side*.25f*i),berth.rotation);
        }

        void Moor(in Perch spot)
        {
            Left=spot;
            Lashed=false;
            Frame.Springs.Forget();
        }

        // Back in the frame of the ship, wherever it is put or driven next.
        void Fetch()
        {
            if(Gone) (Gone,chassis.enabled)=(false,!Riding);
            if(Left is not Perch spot) return;
            game.Map.Collected(spot,Spec.Callsign);
            Left=null;
            near=false;
            InView=true;
            Root.gameObject.SetActive(true);
            chassis.enabled=!Riding;
            Frame.Springs.Forget();
        }

        // Where a save had it. The ground there may not be laid out for a long time.
        internal bool RestoreLeft(in Perch saved,bool lying)
        {
            var spot=saved.Now(0);
            if(Riding || !spot.Valid) return false;
            DisconnectService();
            Rest(Root.position,Root.rotation);
            Moor(spot);
            Loose=lying && Spec.Slides;
            still=1;
            near=InView=false;
            chassis.enabled=false;
            Root.gameObject.SetActive(false);
            return true;
        }

        // Once a frame, after the ship and the ground have moved.
        internal void Track()
        {
            if(Left is not Perch spot) return;
            InView=spot.Locate(game,out var at) && (at.position-game.eyes.transform.position).sqrMagnitude<Seen*Seen;
            if(Root.gameObject.activeSelf!=InView) Root.gameObject.SetActive(InView);
            bool ground=OceanWorld.TryFloor(spot.East,spot.North,out float floor) && InView;
            if(InView) Root.SetPositionAndRotation(at.position,at.rotation);
            // Where somebody has dug, the floor is solid only once the volume is laid.
            ground&=near || !GroundLedger.Opened(spot.World,spot.East,spot.North,4) || DugGround.Laid;
            bool arriving=ground && !near;
            near=chassis.enabled=ground;
            if(arriving) Arrive(floor);
        }

        // It stands where it stood. Only ground that has changed since moves it.
        void Arrive(float floor)
        {
            Physics.SyncTransforms();
            contact.Reset();
            Frame.Springs.Forget();
            var spot=Left.Value;
            if(Mathf.Abs(GroundLedger.Floor(spot.East,spot.Level+.5f,spot.North,floor)-spot.Level)>6)
            {
                spot.Ground(0);
                Left=spot;
                if(!spot.Locate(game,out var at)) return;
                Root.SetPositionAndRotation(at.position,at.rotation);
            }
            // The bed of the sea is laid out only around somebody who is in it.
            if(Loose || Above(Root.position)<0) return;
            if(SeatWheels(Root.position,Root.rotation,1,out var seat,out _) && (seat-Root.position).sqrMagnitude<.015f*.015f)
            {
                contact.Commit();
                return;
            }
            unsettled=3;
            Follow(60);
            Left=Perch.Capture(game,Root.position,Root.rotation);
        }

        // The ship has come down on top of it.
        void MakeWay()
        {
            bool flying=game.InOrbit || game.Hovering;
            if(Left!=null && overflown && !flying)
            {
                Physics.SyncTransforms();
                if(Obstructed(Root.position,Root.rotation,out _))
                {
                    lay=GravityUp;
                    Stand(GravityUp);
                }
            }
            overflown=flying;
        }

        // The springs follow the planet and not the ship that flies over it.
        void Suspend(float gravity,Vector3 vertical,float dt)
        {
            if(Left is Perch spot)
                Frame.Springs.Track(new Vector3(0,spot.Level,0),spot.Pose,Vector3.up,gravity,new Vector4(1,1,1,Spec.Wheels.Length>3?1:0),contact.Bed,dt);
            else Frame.Suspend(vertical,gravity,Toe,contact.Bed,dt,Ramp);
        }
    }
}
