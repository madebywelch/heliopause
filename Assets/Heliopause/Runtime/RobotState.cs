using UnityEngine;

namespace Heliopause
{
    // What the arm is busy with. Every job runs from share 0 to 1.
    internal enum RobotJob : byte
    {
        Rest,  // Folded over the nose. Also while driving, laden or not.
        Watch, // Raised, the head turned to Target. Waiting for the other one, or looking at finished work.
        Take,  // Lifts the plate that lies at Target and sets it on its own rack.
        Lay,   // Lifts the plate off the rack and sets it down at Target.
        Weld,  // Draws a bead from Target to End.
        Rise,  // Lying on its side: pushes itself up with the arm.
        Shake  // Shakes off dust or snow.
    }

    // The ring of light under the arm.
    internal enum RobotRing : byte { Resting, Working, Charging, Help, Dark }

    // Everything the picture of one robot follows from. All points are in the
    // frame of the transform that was handed to RobotModel.Build, y up.
    internal struct RobotState
    {
        internal Vector3 Position; // On the ground, under the middle of the tracks.
        internal float Heading;    // Degrees about y. The blade is ahead.
        internal float Fallen;     // Degrees rolled to starboard. 0 stands, 90 and -90 lie on a side, 180 on the rack.
        internal RobotJob Job;
        internal float Share;      // How much of the job is done, 0 to 1.
        internal Vector3 Target;   // Take and Lay: middle of the plate's upper face. Weld: start of the bead. Watch: what it looks at.
        internal Vector3 End;      // Weld: end of the bead.
        internal float Turn;       // Take and Lay: heading of the plate at Target.
        internal float Litres;     // Visible spoil against the blade.
        internal bool Panel;        // The weld leaves the ground with the skin.
        internal bool Blade;       // The share touches the ground during a push.
        internal bool Laden;       // A plate lies on the rack. Take and Lay see to it by themselves.
        internal RobotRing Ring;
        internal bool Lamp;        // Headlamp, at night.
    }
}
