#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using static System.FormattableString;

namespace Heliopause
{
    // Writes down what the game believes about a ship. Moving a number to a new
    // home must not change a line. A deliberate change shows up as a short diff.
    public static partial class SounderChecks
    {
        static string At(Vector3 p) => Invariant($"{p.x:0.####} {p.y:0.####} {p.z:0.####}");

        static partial void Record(string label,KestrelModel ship,Transform rig,string folder)
        {
            var type=ship.Type;
            var text=new StringBuilder();
            void Line(FormattableString s) => text.Append(Invariant(s)).Append('\n');

            Line($"ship {ship.name}, {ship.Parts.Count} parts");
            foreach(var (trike,cargo,cells) in new[]{(0f,0f,0f),(287f,0f,48f),(287f,111f,96f),(0f,2500f,0f)})
            {
                var m=new ShipMass(type,WaterState.Full,trike,cargo,cells);
                Line($"mass {m.Kilograms:R} accelerate {m.AccelerationScale:R} drag {m.DragScale:R} turn {m.TurnScale:R} struts {m.StrutLoad:R} trim {m.Trim:R}");
            }
            Line($"seats spawn {At(Kestrel.Spawn)}, helm {At(KestrelHelm.Seat)}, eye {At(KestrelHelm.Eye)}, exit {At(KestrelWalk.HelmExit)}");
            Line($"seats lounge {At(KestrelLounge.Aft)}, {At(KestrelLounge.Fore)}, berth {At(KestrelWalk.BerthApproach)}");
            for(int i=0;i<4;i++) Line($"leg {i} foot {At(KestrelGear.Feet[i])} socket {At(KestrelGear.Socket(i))}");
            // Cases stand freely. Guidance and recovery share this starting point.
            if(type.Carries) Line($"cargo guide {At(type.Floor)} case {At(FreightCase.Size)}");
            var air=type.Air;
            foreach(ShipAir.Room room in Enum.GetValues(typeof(ShipAir.Room))) Line($"room {room} {air.Volume(room):0.##} m3");
            foreach(var door in air.Doors) Line($"door {door.Control} {door.A} {door.B}");
            foreach(DriveLayout.Circuit circuit in Enum.GetValues(typeof(DriveLayout.Circuit)))
            {
                var (point,normal,mouth,_,radius)=KestrelDrives.Socket(circuit,1,type);
                Line($"port {circuit} {At(point)}, normal {At(normal)}, mouth {At(mouth)}, radius {radius:0.####}");
            }
            foreach(var lamp in ship.Parts.Where(p=>p.Name.StartsWith("Refractor")).OrderBy(p=>p.Name,StringComparer.Ordinal))
                Line($"lamp {lamp.Name} {At(lamp.Bounds.center)}");

            void Boxes(string name,Bounds[] list) { foreach(var b in list) Line($"{name} {At(b.min)} to {At(b.max)}"); }
            Boxes("hull",KestrelHull.Hull);
            Boxes("underside",KestrelHull.Underside);
            foreach(var p in KestrelHull.Stations) Line($"bearing {At(p)}");
            foreach(var shape in rig.Find(KestrelWalk.StructureName).GetComponentsInChildren<Collider>(true))
            {
                var t=shape.transform;
                string size=shape switch
                {
                    BoxCollider b=>$"box {At(b.center)} size {At(b.size)}",
                    CapsuleCollider c=>Invariant($"capsule {At(c.center)} {c.radius:0.####} by {c.height:0.####} axis {c.direction}"),
                    _=>shape.GetType().Name
                };
                Line($"walk {shape.name} {size} at {At(t.position)} turned {At(t.eulerAngles)}");
            }

            // One character per quarter metre from port to starboard, aft to
            // forward. Equal rows are counted instead of repeated.
            string last=null;
            int repeat=0;
            void Flush() { if(last!=null) Line($"{last}{(repeat>1?" x"+repeat:"")}"); }
            for(int y=-1;y<=13;y++)
            for(int z=-73;z<=57;z++)
            {
                var row=new StringBuilder(Invariant($"deck {y*.25f:0.00} "));
                for(int x=-16;x<=16;x++)
                {
                    var p=new Vector3(x*.25f,y*.25f,z*.25f);
                    row.Append(type.Walls.Outside(p)?'.':air.At(p).ToString()[0]);
                }
                string next=row.ToString();
                if(next==last) { repeat++; continue; }
                Flush();
                last=next;
                repeat=1;
            }
            Flush();
            File.WriteAllText(Path.Combine(folder,label+".txt"),text.ToString());
            Debug.Log($"PASS {label} record");
        }
    }
}
#endif
