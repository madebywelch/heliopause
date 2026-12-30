using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Only the address and the door travel in the save. The crane supplies the pose.
    [System.Serializable]
    internal struct RoofLoad
    {
        public HomeAnchor Anchor;
        public byte Site, State, Yaw;
        public short X,Y,Z;
        internal readonly bool Valid => Site!=0 && Anchor.Valid && State is Greenhouse.Closed or Greenhouse.Open && Yaw<24;
        internal readonly HomeFitting Fitting => new() { Kind=HomeKind.Greenhouse, Mount=HomeMount.Ground,
            X=X,Y=Y,Z=Z,Yaw=Yaw,State=State };
    }

    public sealed partial class Expedition
    {
        bool RoofTarget(HeronCrane frame,out HomeSite site,out HomeFitting room,out Matrix4x4 pose)
        {
            var load=Cargo.House;
            foreach(var view in Home.Near)
            {
                if(!view.Awake || !view.Root || view.Site.Owner!=FreightPeer) continue;
                var source=view.Site;
                if(load.State!=0)
                {
                    if(source.Id!=load.Site || !source.Anchor.Equals(load.Anchor) || !source.Paved(load.Fitting,1,2)) continue;
                    room=load.Fitting;
                    pose=view.Root.localToWorldMatrix*source.DrayPose(room);
                    site=source;
                    return true;
                }
                foreach(var f in source.Fittings.Values)
                {
                    if(f.Kind!=HomeKind.Greenhouse || !Greenhouse.Pickup(source,f.Id,out var local)) continue;
                    pose=view.Root.localToWorldMatrix*local;
                    var delta=pose.MultiplyPoint3x4(Vector3.up*Greenhouse.Height)-frame.RoofCentre;
                    if(new Vector2(delta.x,delta.z).magnitude>CraneReach || Abs(delta.y)>3) continue;
                    site=source;
                    room=f;
                    return true;
                }
            }
            site=null;
            room=default;
            pose=default;
            return false;
        }

        bool RoofClear(HomeSite site,HomeFitting room,Matrix4x4 pose,bool returning,HeronCrane frame)
        {
            if(Home.Trodden(site,room)) return false;
            var inverse=pose.inverse;
            for(int i=0;i<Manifest.Capacity;i++)
                if(Manifest[i] is { OnGround:true } job && job.Spot.Locate(this,out var spot))
                {
                    var p=inverse.MultiplyPoint3x4(spot.position);
                    if(Abs(p.x)<1.75f && Abs(p.z)<3.25f && p.y>-.2f && p.y<Greenhouse.Height+.2f) return false;
                }
            if(!returning) return true;
            if(site.Fittings.Count>=HomeShape.Fittings) return false;
            foreach(var f in site.Fittings.Values)
                if(HomeShape.Meets(room,f) || site.Ships.ContainsKey(f.Id) && Greenhouse.InBerth(room,f)) return false;
            foreach(var key in site.Parts.Keys)
                if(HomeShape.Slot(key)==HomeShape.Floor && Greenhouse.AcrossCell(room,HomeShape.Centre(key))) return false;
            return !frame.RoomBlocked(pose.MultiplyPoint3x4(Vector3.up*Greenhouse.Height),pose.rotation);
        }

        bool DriveRoof(HeronCrane frame,Hands k,float dt,bool listening,HomeSite site,HomeFitting room,Matrix4x4 pose)
        {
            bool loaded=Cargo.House.State!=0;
            var roof=pose.MultiplyPoint3x4(Vector3.up*Greenhouse.Height);
            var delta=roof-frame.RoofCentre;
            var side=new Vector3(delta.x,0,delta.z);
            bool fits=site!=null && frame.InReach(roof) && Abs(delta.y)<=3 && side.magnitude<=CraneReach;
            // The jaws cannot slew in the last metre. Require all four corners
            // to line up after translation, including the lean of the paving.
            for(int i=0;fits && i<4;i++)
                fits=Vector3.Distance(frame.Pin(i)+delta,Greenhouse.RoofCorner(pose,i))<FrameGrip-.012f;
            string blocked=FrameBlocked();
            string reason=!fits ? loaded?"Line up over source pad":"Align all four pins" :
                !loaded && !FrameRated(Greenhouse.LoadKg,frame.RatedKg,Mass.LoadKg,Hull.LoadKg) ? "Load too heavy" :
                !RoofClear(site,room,pose,loaded,frame) ? "Keep greenhouse clear" : null;
            craneMarks=new CraneMarks { Loaded=loaded,Powered=Power.Live,Fits=reason==null,
                Roof=true,Target=fits?new Pose(roof,pose.rotation):null,
                Ground=fits?roof.y-(loaded?Greenhouse.Height:0):Cargo.Ground(frame.Hook) };
            if(!AtControl(dt)) return false;
            if(listening && k.Down(Act.Use)) { LeaveCrane(); return true; }
            bool pressed=listening && k.Held(Act.Grab);
            if(!pressed || !Power.Live)
            {
                craneTo=-1;
                if(listening && !pressed) craneSpent=false;
            }
            bool ready=listening && k.Context==Ctx.Crane && !Paused && !Lost && blocked==null;
            var go=ready ? k.Haul : Vector3.zero;
            bool lift=ready && pressed && craneSpent && craneTo==0;
            if(lift) go=Vector3.up;
            else if(ready && pressed && !craneSpent)
            {
                go=Vector3.zero;
                if(reason!=null) { craneSpent=true; Refused(); }
                else if(side.magnitude>.005f) go=Vector3.ClampMagnitude(side*22,1);
                else if(delta.y<-.006f) go.y=-Min(1,-delta.y*30);
                else if(delta.y>.006f) go.y=.25f;
                else
                {
                    craneSpent=true;
                    if(frame.Attach(false,loaded?(byte)0:room.State))
                    {
                        Cargo.House=loaded ? default : new RoofLoad { Anchor=site.Anchor,Site=site.Id,
                            X=room.X,Y=room.Y,Z=room.Z,Yaw=room.Yaw,State=room.State };
                        Home.Ledger.TransferGreenhouse(site,room,!loaded);
                        if(sounds) sounds.Cargo(!loaded);
                        craneTo=0;
                    }
                    else Refused();
                }
            }
            craneGo=go;
            frame.Drive(go,0,dt);
            string action=blocked??frame.Refusal??(lift?"Lifting":reason??(loaded?"Hold F   Return greenhouse":"Hold F   Grab greenhouse"));
            craneMarks.Does=blocked??frame.Refusal??(lift?"LIFTING":reason??(loaded?"F  RETURN":"F  GRAB"));
            Prompt=action+"     W A S D   Move     Ctrl   Lower     Space   Stow     V   Walk     E   Put back";
            return true;
        }
    }
}
