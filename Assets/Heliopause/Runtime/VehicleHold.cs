using UnityEngine;

namespace Heliopause
{
    // The part of a ship that vehicles drive into: its floor from the front wall
    // to the hinge of the ramp, where each kind stands and what serves it there.
    // Ship axes, metres.
    internal sealed class VehicleHold
    {
        internal float Deck {get;private set;}
        // Half the width a chassis may stand in, and that of the walls.
        internal float Lane {get;private set;}
        internal float Wall {get;private set;}
        // How far fore and aft the middle and the ends of a parked chassis may be.
        internal Vector2 Middle {get;private set;}
        internal Vector2 Ends {get;private set;}
        // Any wheel aft of here and inside this half width rolls on metal.
        internal float Fore {get;private set;}
        internal float Track {get;private set;}
        internal Vector3 Hinge {get;private set;}
        // Rack for spare fuel cells on the port wall.
        internal Vector3 Cells {get;private set;}
        readonly Pose[] berths;
        readonly Vector3[] outlets;
        readonly bool hauler;

        VehicleHold(Pose trike,Pose drover,Vector3 trikeLine,Vector3 droverLine,bool hauler)
        {
            berths=new[]{trike,drover};
            outlets=new[]{trikeLine,droverLine};
            this.hauler=hauler;
        }

        internal Pose Berth(VehicleSpec spec) => berths[(int)spec.Kind];
        // Whether the reels hang on the ribs or on a strip along the wall.
        internal bool Posts => hauler;
        internal Vector3 Outlet(VehicleSpec spec) => outlets[(int)spec.Kind];

        // The far edge of the lowered ramp. An observer knows only the stroke and
        // the slope that its owner sent.
        internal Vector3 Tip(float progress,float slope)
        {
            if(!hauler) return CargoRamp.TipAt(progress,slope,out _,out _);
            return progress<DrayRamp.Flat ? Hinge : Hinge+Quaternion.Euler(-slope,0,0)*new Vector3(0,.16f,-5.74f);
        }

        // Height of the metal under a wheel. The hauler's ramp hangs a hand below her
        // floor, and a plate bridges the step.
        internal float Plate(float z,Vector3 tip) => hauler && z>Hinge.z ? Deck : Mathf.Lerp(Hinge.y,tip.y,Mathf.InverseLerp(Hinge.z,tip.z,z));

        internal bool Holds(Vector3 p) => Mathf.Abs(p.y-Deck)<.12f && Mathf.Abs(p.x)<Lane && p.z>=Middle.x && p.z<Middle.y;

        internal bool Holds(VehicleSpec spec,Vector3 p,Quaternion r)
        {
            if(!Holds(p) || (r*Vector3.up).y<.996f) return false;
            Vector3 f=r*Vector3.forward,s=r*Vector3.right;
            float x=Mathf.Abs(f.x)*spec.Shape.BayEnd+Mathf.Abs(s.x)*spec.Shape.Bay;
            float z=Mathf.Abs(f.z)*spec.Shape.BayEnd+Mathf.Abs(s.z)*spec.Shape.Bay;
            return Mathf.Abs(p.x)+x<Wall && p.z-z>=Ends.x && p.z+z<Ends.y;
        }

        internal bool Serves(VehicleSpec spec,Vector3 p,Quaternion r) => Holds(spec,p,r) &&
            TrikeService.Route(Outlet(spec),p+r*spec.Hold.Socket,null)<=TrikeService.Reach;

        internal static readonly VehicleHold Freighter=new(VehicleSpec.Trike.Hold.Berth,VehicleSpec.Drover.Hold.Berth,
            VehicleSpec.Trike.Hold.Outlet,VehicleSpec.Drover.Hold.Outlet,false)
        {
            Deck=TrikeModel.Deck, Lane=1.72f, Wall=2.19f, Middle=new(-17.08f,-10.16f), Ends=new(-17.58f,-9.69f), Fore=-9.2f, Track=2.32f,
            Hinge=CargoRamp.Hinge, Cells=CellDock.Center
        };

        // The trike goes in first, to the front wall, and the Drover last. Either
        // can leave past the other, and both leave the floor to starboard free.
        internal static readonly VehicleHold Hauler=new(new(new(-.95f,0,2.75f),Quaternion.identity),new(new(-1.2f,0,-3.9f),Quaternion.identity),
            new(-1.92f,1.87f,3.243f),new(-1.92f,1.87f,-3.743f),true)
        {
            Deck=0, Lane=1.6f, Wall=2.12f, Middle=new(-7.2f,3.4f), Ends=new(-8.35f,4.35f), Fore=4.6f, Track=2.2f,
            Hinge=new(0,-.17f,-8.64f), Cells=new(-1.98f,1.24f,-.55f)
        };
    }
}
