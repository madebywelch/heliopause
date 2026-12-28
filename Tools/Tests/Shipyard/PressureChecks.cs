#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Control=Heliopause.ShipAir.Control;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    public static partial class SounderChecks
    {
        static partial void CheckPressure(KestrelModel ship)
        {
            var layout=ship.Type.Air;
            var tested=new HashSet<Control>();
            var doors=layout.Doors.ToArray();
            Room? At(Vector3 p) => ship.Type.Walls.Outside(p)?null:layout.At(p);

            // Use the exported rest geometry to catch doors moved in Blender
            // without a corresponding change to the room boundary.
            Vector3 Centre(string leaf)
            {
                var parts=ship.Parts.Where(p=>p.Name=="Kestrel moving "+leaf).ToArray();
                Require(parts.Length>0,$"{ship.name} missing pressure leaf {leaf}");
                var bounds=parts[0].Bounds;
                foreach(var part in parts) bounds.Encapsulate(part.Bounds);
                return bounds.center;
            }

            void Probe(Control control,Vector3 centre,Vector3 normal)
            {
                Require(tested.Add(control) && doors.Count(d=>d.Control==control)==1,
                    $"{ship.name} missing or duplicate {control} pressure boundary");
                var door=doors.Single(d=>d.Control==control);
                var left=centre-normal*.20f;
                var right=centre+normal*.20f;
                var a=At(left);
                var b=At(right);
                Require(a!=b && ((a==door.A && b==door.B) || (b==door.A && a==door.B)),
                    $"{ship.name} {control} at {centre} separates {a?.ToString()??"outside"} and {b?.ToString()??"outside"}");
                foreach(var point in new[]{left,right})
                {
                    if(At(point) is not Room room) continue;
                    Require(layout.Volume(room)>0,$"{ship.name} missing free volume in {room}");
                    var air=new ShipAir();
                    var breach=new HullDamage.Opening(point,normal,"Shipyard",20,HullDamage.Pane.None,false);
                    air.Step(1,0,false,layout,holes:new[]{breach});
                    Require(air.Leaking(room) && air.Pressure(room)<100,$"{control} breach assigned to {room}");
                    if(door.B==null) continue;
                    var other=room==door.A?door.B.Value:door.A;
                    Require(!air.Leaking(other) && air.Pressure(other)>101,$"closed {control} preserves {other}");
                    float low=air.Pressure(room);
                    air.Step(1,0,false,layout,engineering:control==Control.Engineering?1:0,
                        cargo:control==Control.Cargo?1:0,wet:control==Control.WetRoom?1:0);
                    Require(air.Pressure(room)>low && air.Pressure(other)<101,
                        $"open {control} admits air from {other} into {room}");
                }
            }

            // Positions reached by walking from the centre aisle to the glazing.
            foreach(float side in new[]{-1f,1f})
            {
                Require(At(new(side*3.11f,.018f,7.51f))==Room.Cabin &&
                    At(new(side*3.02f,.019f,7.68f))==Room.Cabin,$"{ship.name} deck beside glass {side}");
                Require(!At(new(side*3.6f,.018f,7.68f)).HasValue,$"{ship.name} outside the coaming {side}");
            }
            foreach(var pane in KestrelHull.Glass)
            {
                if(pane.center.z<5.2f) continue;
                var across=pane.rotation*Vector3.forward*.20f;
                Require(At(pane.center-across)==Room.Cabin && !At(pane.center+across).HasValue,
                    $"{ship.name} pressure across the windscreen at {pane.center}");
            }
            Require(At(new(0,2.32f,7.75f))==Room.Cabin && !At(new(0,2.71f,7.75f)).HasValue,
                $"{ship.name} inverted feet and roof");

            Probe(Control.Hatch,new(KestrelWalk.Seal,1,KestrelWalk.Entrance),Vector3.right);
            Probe(Control.WetRoom,Centre("Privacy0"),Vector3.right);
            Probe(Control.Engineering,Centre("Bay0"),Vector3.forward);
            if(ship.Type==ShipType.Sounder)
            {
                Probe(Control.Cargo,new(0,1,CargoDoor.Plane),Vector3.forward);
                Probe(Control.Ramp,CargoRamp.Hinge+Vector3.up,Vector3.forward);
            }
            Require(tested.Count==doors.Length,$"{ship.name} has an untested pressure door");
            Debug.Log($"PASS {ship.name} pressure boundaries");
        }
    }
}
#endif
