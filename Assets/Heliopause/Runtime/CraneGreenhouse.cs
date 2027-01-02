using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Only the address and the door travel in the save. The crane supplies the pose.
    [System.Serializable]
    internal struct RoofLoad
    {
        public HomeAnchor Anchor;
        public ushort Site;
        public byte State, Yaw;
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

        readonly HomePart[] greenhouseFaces=new HomePart[9];

        // The frame heading chooses the aft cell. Never line up just the end
        // nearest the door: the opposite two pins must also meet their corners.
        bool JoinTarget(HeronCrane frame,ref HomeSite site,ref HomeFitting room,ref Matrix4x4 pose,out string reason)
        {
            reason=null;
            foreach(var view in Home.Near)
            {
                if(!view.Awake || !view.Root || view.Site.Owner!=FreightPeer || !view.Site.Standing) continue;
                var home=view.Site;
                var local=view.Root.InverseTransformPoint(frame.RoofCentre);
                var way=view.Root.InverseTransformDirection(frame.Case().rotation*Vector3.forward);
                int forward=RoundToInt(Atan2(way.x,way.z)*Rad2Deg/90)&3;
                var turn=Quaternion.Euler(0,forward*90,0);
                var end=local-turn*Vector3.forward*1.5f;
                end.y=0;
                if(!HomeShape.CellAt(end,out var ground)) continue;
                for(int level=0;level<HomeShape.Storeys-1;level++)
                {
                    ushort aft=HomeShape.Key(HomeShape.X(ground),HomeShape.Z(ground),level,HomeShape.Floor);
                    if(!HomeShape.Next(aft,forward,out var fore)) continue;
                    var centre=(HomeShape.Centre(aft)+HomeShape.Centre(fore))*.5f;
                    var target=view.Root.localToWorldMatrix*Matrix4x4.TRS(centre-Vector3.up*.25f,turn,Vector3.one);
                    var roof=target.MultiplyPoint3x4(Vector3.up*Greenhouse.Height);
                    if(!frame.InReach(roof) || roof.y>frame.RoofCentre.y+frame.Pose.Drop+.01f ||
                        frame.RoofCentre.y+frame.Pose.Drop-roof.y>3) continue;
                    for(int side=1;side<=3;side+=2)
                    {
                        int across=(forward+side)&3;
                        if(!HomeShape.Next(aft,across,out var a) || !HomeShape.Next(fore,across,out var b) ||
                            !home.Cells.ContainsKey(a) || !home.Cells.ContainsKey(b)) continue;
                        site=home;
                        pose=target;
                        room=Cargo.House.Fitting;
                        room.Set(centre-Vector3.up*.25f,forward*90);
                        var no=Home.Ledger.GreenhouseEdge(home,aft,forward,across,Cargo.House.State,Home,greenhouseFaces);
                        reason=no switch
                        {
                            HomeRefusal.None=>null, HomeRefusal.Loose=>"Need a plain wall at the door",
                            HomeRefusal.Steep=>"Legs need firm ground", _=>HomeLedger.Explain(no)
                        };
                        return true;
                    }
                }
            }
            return false;
        }

        bool DriveRoof(HeronCrane frame,Hands k,float dt,bool listening,HomeSite site,HomeFitting room,Matrix4x4 pose)
        {
            bool loaded=Cargo.House.State!=0;
            string fault=null;
            bool join=loaded && JoinTarget(frame,ref site,ref room,ref pose,out fault);
            var roof=pose.MultiplyPoint3x4(Vector3.up*Greenhouse.Height);
            var delta=roof-frame.RoofCentre;
            var side=new Vector3(delta.x,0,delta.z);
            bool fits=site!=null && frame.InReach(roof) && Abs(delta.y)<=3 && side.magnitude<=CraneReach;
            // At a home the trigger only lowers. Unlike the source pad, both
            // ends must already line up before any vertical travel.
            float lower=delta.y;
            for(int i=0;fits && i<4;i++)
            {
                var error=Greenhouse.RoofCorner(pose,i)-frame.Pin(i);
                if(!join) fits=(error-delta).magnitude<FrameGrip-.012f;
                else
                {
                    fits=new Vector2(error.x,error.z).magnitude<FrameGrip-.012f && Abs(error.y-delta.y)<FrameGrip;
                    // Stop at the lowest pin. The landing legs take up the lean.
                    lower=Max(lower,error.y);
                }
            }
            string blocked=FrameBlocked();
            string reason=join ? fault??(!fits?"Align both ends":
                !RoofClear(site,room,pose,false,frame) || frame.RoomBlocked(roof,pose.rotation,0,Home.Of(site).Shell)
                    ?"Clear the footprint":null) :
                !fits ? loaded?"Find a home edge or source pad":"Align all four pins" :
                !loaded && !FrameRated(Greenhouse.LoadKg,frame.RatedKg,Mass.LoadKg,Hull.LoadKg) ? "Load too heavy" :
                !RoofClear(site,room,pose,loaded,frame) ? "Keep greenhouse clear" : null;
            craneMarks=new CraneMarks { Loaded=loaded,Powered=Power.Live,Fits=reason==null,
                Roof=true,Join=join ? pose : null,Target=fits || join?new Pose(roof,pose.rotation):null,
                Ground=fits || join?roof.y-(loaded?Greenhouse.Height:0):Cargo.Ground(frame.Hook) };
            if(!AtControl(dt)) return false;
            if(listening && k.Down(Act.Use)) { LeaveCrane(); return true; }
            if(join)
            {
                var grid=Home.Of(site).Root.localToWorldMatrix;
                foreach(var part in greenhouseFaces)
                    Home.Preview(HomeParts.Of(part.Kind),grid*Matrix4x4.TRS(HomeShape.Centre(part.Key),
                        Quaternion.Euler(0,HomeShape.Yaw(part),0),Vector3.one),reason!=null);
            }
            bool pressed=listening && k.Held(Act.Grab);
            if(!pressed || !Power.Live)
            {
                craneTo=-1;
                if(listening && !pressed) craneSpent=false;
            }
            bool ready=listening && k.Context==Ctx.Crane && !Paused && !Lost && blocked==null;
            var go=ready ? k.Haul : Vector3.zero;
            float turn=ready && loaded && !pressed ? (k.Held(Act.CaretRight)||k.Held(Act.TurnRight)?1:0)
                -(k.Held(Act.CaretLeft)||k.Held(Act.TurnLeft)?1:0) : 0;
            if(join && go.y==0) go*=.3f;
            bool lift=ready && pressed && craneSpent && craneTo==0;
            if(lift) go=Vector3.up;
            else if(ready && pressed && !craneSpent)
            {
                go=Vector3.zero;
                if(reason!=null) { craneSpent=true; Refused(); }
                else if(!join && side.magnitude>.005f) go=Vector3.ClampMagnitude(side*22,1);
                else if(lower<(join?-.04f:-.006f)) go.y=-Min(1,-lower*30);
                else if(lower>.006f) go.y=.25f;
                else
                {
                    craneSpent=true;
                    if(frame.Attach(false,loaded?(byte)0:room.State))
                    {
                        Cargo.House=loaded ? default : new RoofLoad { Anchor=site.Anchor,Site=site.Id,
                            X=room.X,Y=room.Y,Z=room.Z,Yaw=room.Yaw,State=room.State };
                        if(join) Home.Ledger.JoinGreenhouse(site,greenhouseFaces,Home);
                        else Home.Ledger.TransferGreenhouse(site,room,!loaded);
                        if(sounds) sounds.Cargo(!loaded);
                        craneTo=0;
                    }
                    else Refused();
                }
            }
            craneGo=go;
            frame.Drive(go,turn,dt,join && fault==null?Home.Of(site).Shell:null);
            string action=blocked??frame.Refusal??(lift?"Lifting":reason??(join?"Hold F   Set down":loaded?"Hold F   Return greenhouse":"Hold F   Grab greenhouse"));
            craneMarks.Does=blocked??frame.Refusal??(lift?"LIFTING":reason??(join?"F  SET DOWN":loaded?"F  RETURN":"F  GRAB"));
            Prompt=action+"     W A S D   Move"+(loaded?"     Arrows   Turn":"")+"     Ctrl   Lower     Space   Stow     V   Walk     E   Put back";
            return true;
        }
    }
}
