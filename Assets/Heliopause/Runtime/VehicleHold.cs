using UnityEngine;

namespace Heliopause
{
    // The part of a ship that vehicles drive into: its floor from the front wall
    // to the hinge of the ramp. A vehicle stands wherever it is left on it. Only a
    // new one, or one that was fetched, starts out from a place of its own.
    // Ship axes, metres.
    internal sealed class VehicleHold
    {
        internal float Deck {get;private set;}
        // Half the width between the walls, and the floor fore and aft.
        internal float Wall {get;private set;}
        const float Give=.35f;
        internal Vector2 Ends {get;private set;}
        // Any wheel aft of here and inside this half width rolls on metal.
        internal float Fore {get;private set;}
        internal float Track {get;private set;}
        internal Vector3 Hinge {get;private set;}
        // Everything between its walls, for a vehicle that rolls over in it. Empty where none does.
        internal Bounds Room {get;private set;}
        // Rack for spare fuel cells on the port wall.
        internal Vector3 Cells {get;private set;}
        readonly Pose[] starts;
        readonly Vector3[] outlets;
        readonly bool hauler;

        VehicleHold(Pose trike,Pose drover,Vector3 trikeLine,Vector3 droverLine,bool hauler)
        {
            starts=new[]{trike,drover};
            outlets=new[]{trikeLine,droverLine};
            this.hauler=hauler;
        }

        // Whether the reels hang on the ribs or on a strip along the wall.
        internal bool Posts => hauler;
        internal Pose Start(VehicleSpec spec) => starts[(int)spec.Kind];
        // The reel that hangs for this kind, and the one whose hose reaches it where it
        // stands. Either reel serves either vehicle.
        internal Vector3 Outlet(VehicleSpec spec) => outlets[(int)spec.Kind];
        internal Vector3 Outlet(VehicleSpec spec,Vector3 socket) =>
            TrikeService.Route(Outlet(spec),socket,null)<=TrikeService.Reach ? Outlet(spec) : outlets[1-(int)spec.Kind];
        // The end of a hose, for a hand.
        internal bool AtReel(Ray ray,out Vector3 reel,float reach)
        {
            reel=default;
            foreach(var at in outlets)
            {
                float along=Vector3.Dot(at-ray.origin,ray.direction);
                if(along>.1f && along<=reach && (ray.GetPoint(along)-at).sqrMagnitude<.26f*.26f) { reel=at; return true; }
            }
            return false;
        }

        // The far edge of the lowered ramp. An observer knows only the stroke and
        // the slope that its owner sent.
        internal Vector3 Tip(float progress,float slope)
        {
            return progress<DrayRamp.Flat ? Hinge : Hinge+Quaternion.Euler(-slope,0,0)*new Vector3(0,.16f,-5.74f);
        }

        // Height of the metal under a wheel. The hauler's ramp hangs a hand below her
        // floor, and a plate bridges the step.
        internal float Plate(float z,Vector3 tip) => hauler && z>Hinge.z ? Deck : Mathf.Lerp(Hinge.y,tip.y,Mathf.InverseLerp(Hinge.z,tip.z,z));

        internal bool Holds(Vector3 p) => Mathf.Abs(p.y-Deck)<.12f && Mathf.Abs(p.x)<Wall && p.z>=Ends.x && p.z<Ends.y;

        internal bool Holds(VehicleSpec spec,Vector3 p,Quaternion r)
        {
            if(!Holds(p) || (r*Vector3.up).y<.996f) return false;
            Vector3 f=r*Vector3.forward,s=r*Vector3.right;
            float x=Mathf.Abs(f.x)*spec.Shape.BayEnd+Mathf.Abs(s.x)*spec.Shape.Bay;
            float z=Mathf.Abs(f.z)*spec.Shape.BayEnd+Mathf.Abs(s.z)*spec.Shape.Bay;
            // Solid walls keep it in, at any angle. Only the ramp needs its room to shut.
            return Mathf.Abs(p.x)+x<Wall+Give && p.z-z>=Ends.x && p.z+z<Ends.y+Give;
        }

        internal bool Serves(VehicleSpec spec,Vector3 p,Quaternion r) => Holds(spec,p,r) &&
            TrikeService.Route(Outlet(spec,p+r*spec.Hold.Socket),p+r*spec.Hold.Socket,null)<=TrikeService.Reach;

        // Only the old save transfer validates parking against this deck.
        internal static readonly VehicleHold Freighter=new(VehicleSpec.Trike.Hold.Start,VehicleSpec.Drover.Hold.Start,
            VehicleSpec.Trike.Hold.Outlet,VehicleSpec.Drover.Hold.Outlet,false)
        {
            Deck=TrikeModel.Deck, Wall=2.19f, Ends=new(-17.58f,-9.69f), Fore=-9.2f, Track=2.32f,
            Hinge=new(0,.02f,-17.60f), Cells=CellDock.Center
        };

        // The trike goes in first, to the front wall, and the Drover last. Either
        // can leave past the other, and both leave the floor to starboard free.
        internal static readonly VehicleHold Hauler=new(new(new(-.95f,0,2.75f),Quaternion.identity),new(new(-1.2f,0,-3.9f),Quaternion.identity),
            new(-1.92f,1.87f,3.243f),new(-1.92f,1.87f,-3.743f),true)
        {
            Deck=0, Wall=2.12f, Ends=new(-8.35f,4.35f), Fore=4.6f, Track=2.2f,
            Hinge=new(0,-.17f,-8.64f), Cells=new(-1.98f,1.24f,-.55f), Room=new(new(0,1.4f,-1.9f),new(4.4f,2.8f,13))
        };
    }
}
