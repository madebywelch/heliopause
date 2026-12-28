using UnityEngine;

namespace Heliopause
{
    // Where the Kestrel has her touch plates, in deck metres. Every place is a
    // flat clean piece of wall in her model, see Tools/Blender/Kestrel/Game/aft.py.
    // The Sounder borrows these rooms and has them too.
    static class KestrelPlates
    {
        static ShipPlan.Plate At(string name,Vector3 center,Vector3 normal,params string[] fields) =>
            new(){ name=name,center=center,normal=normal,up=Mathf.Abs(normal.y)>.5f ? Vector3.left : Vector3.up,fields=fields };

        internal static readonly ShipPlan.Plate[] All={
            // Both sides of the arch between salon and entry, on the way through.
            At("Arch starboard",new(1.075f,1.2f,-1.1955f),Vector3.forward,"lamps","heat"),
            At("Arch port",new(-1.075f,1.2f,-1.1955f),Vector3.forward,"fan","lamps galley"),
            At("Entry",new(2.466f,1.2f,-5.125f),Vector3.left,"porch"),
            // The glass of the hob and the worktop beside the tap.
            At("Hob",new(-2.643f,.935f,1.773f),Vector3.up,"hob aft","hob fore"),
            At("Sink",new(-3.10f,.923f,3.90f),Vector3.up,"tap"),
            At("Berth",new(-2.05f,1.02f,7.823f),Vector3.back,"reading"),
            At("Washroom outside",new(-1.0465f,1.2f,-2.29f),Vector3.right,"lamps toilet"),
            At("Washroom inside",new(-1.3875f,1.2f,-4.22f),Vector3.left,"lamps toilet"),
        };

        // Beside the sliding doors, on both faces of their wall.
        internal static readonly ShipPlan.Panel[] Washroom={ new(){position=new(-1.0465f,1.2f,-2.40f),normal=Vector3.right}, new(){position=new(-1.3875f,1.2f,-4.10f),normal=Vector3.left} };
        internal static readonly ShipPlan.Panel[] Engineering={ new(){position=new(1.29f,1.2f,-5.2685f),normal=Vector3.forward}, new(){position=new(.97f,1.2f,-5.6465f),normal=Vector3.back} };
        // In the frame of the reactor, which stands elsewhere in the Sounder.
        internal static readonly ShipPlan.Panel[] Isolator={ new(){position=new(.239f,1.048f,-9.192f),normal=Vector3.forward} };
    }
}
