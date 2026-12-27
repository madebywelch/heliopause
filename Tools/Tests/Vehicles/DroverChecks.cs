#if UNITY_EDITOR
using System;
using UnityEngine;
using static Heliopause.DroverKit;

namespace Heliopause
{
    // The drawn Drover against its own drawing. The clearances themselves are
    // proven on the full meshes whenever Tools/Blender/drover.py is run.
    public static partial class VehicleChecks
    {
        static void Drawn()
        {
            var spec=rover.Spec;
            var body=rover.Frame.Body;
            float off=0,twist=0;
            foreach(var proof in Proofs)
            {
                var at=Solve(proof.Rise,proof.Steer);
                off=Mathf.Max(off,Vector3.Distance(at.Hub,proof.Hub),Vector3.Distance(at.Tie,proof.Tie));
                off=Mathf.Max(off,Vector3.Distance(at.Rack,proof.Rack),Vector3.Distance(at.Foot,proof.Foot));
                twist=Mathf.Max(twist,Vector3.Angle(at.Knuckle*Vector3.up,proof.Up),Vector3.Angle(at.Knuckle*Vector3.forward,proof.Ahead));
            }
            Note(Proofs.Length>8 && off<.0001f && twist<.05f,$"{Proofs.Length} poses of a corner match the drawing's own solver within {1000*off:F3} mm and {twist:F3} degrees");
            foreach(var w in spec.Wheels)
                Note(Mathf.Abs(Mathf.Abs(w.X)-At.Hub.x)<1e-5f && Mathf.Abs(Mathf.Abs(w.Z)-At.Hub.z)<1e-5f && Mathf.Abs(w.Radius-At.Hub.y)<1e-5f &&
                    Mathf.Abs(w.Rest-At.Travel.x)<1e-5f && Mathf.Abs(w.Travel-At.Travel.x-At.Travel.y)<1e-5f && Mathf.Abs(w.Steer-(w.Z>0?1:-Rear))<1e-5f,
                    $"the sheet's wheel at {w.X:F2}, {w.Z:F2} is where it is drawn");
            Note(Vector3.Distance(spec.Seat.Ankle,At.Ankle)<.0005f && spec.Drive.Bar==Lock && Mathf.Abs(spec.Cargo[0].Z- -.79f)<1e-4f,$"so are the boots and the steering stops");

            // The driver's hands and feet, with the wheel over and the drive pedal down.
            Begin(Flat,0,0);
            Go(.6f,WD);
            var fork=rover.Frame.Fork;
            var rider=body.Find("Drover rider");
            float slip=0;
            foreach(var hand in new[]{"Left grip","Right grip"})
            {
                var p=fork.InverseTransformPoint(rider.Find(hand).position);
                slip=Mathf.Max(slip,Vector3.Distance(new(Mathf.Abs(p.x),p.y,p.z),spec.Seat.Grip));
            }
            var sole=rover.Frame.Pedal(1);
            var boot=rider.Find("Suit/RightLeg pivot/RightShin pivot/RightBoot pivot");
            Note(rover.Steer>20 && slip<.002f && Vector3.Distance(boot.position,sole.position)<.002f && Quaternion.Angle(boot.rotation,sole.rotation)<.2f &&
                Quaternion.Angle(sole.parent.localRotation,Quaternion.identity)>.8f*Stroke,
                $"at {rover.Steer:F0} degrees of lock the gloves are {1000*slip:F1} mm from their grips and the boot rides its pedal {Quaternion.Angle(sole.parent.localRotation,Quaternion.identity):F0} degrees down");
            float road=0;
            for(int i=0;i<4;i++)
            {
                var hub=body.Find((i<2?"Front ":"Rear ")+(i%2==0?"port":"starboard")+" hub");
                road=Mathf.Max(road,Mathf.Abs(field.transform.InverseTransformPoint(hub.position).y-At.Hub.y-Springs[i].lift));
            }
            Note(road<.012f,$"every hub stands where its spring has it, within {1000*road:F1} mm at full lock");
            Go(1,Halt);

            // A case is clamped and strapped, and let go again.
            var strap=body.Find("Straps 1").gameObject;
            var lever=body.Find("Clamps 1");
            rover.Stow(0,37);
            Go(1,None);
            bool down=strap.activeSelf && Quaternion.Angle(lever.localRotation,Quaternion.identity)<1;
            rover.Stow(0,0);
            Go(1,None);
            Note(down && !strap.activeSelf && Quaternion.Angle(lever.localRotation,Quaternion.identity)>95,$"a case is clamped and strapped, and both let go when it leaves");

            // What it costs from the seat and from afar, at the target's 1466 lines.
            var detail=rover.Root.GetComponent<VehicleDetail>();
            float grain=2000*Mathf.Tan(32*Mathf.Deg2Rad)/1466;
            int last=int.MaxValue;
            foreach(float far in new[]{0f,3,6,10,18,30,60})
            {
                var eye=far==0?body.TransformPoint(spec.Seat.Eye):body.TransformPoint(new(-.6f*(far+.8f),1.6f,.8f*(far+1.3f)));
                detail.Refresh(eye,grain);
                var (triangles,batches)=detail.Cost();
                Note(triangles<=last && (far<60 || triangles<12000),$"{(far==0?"from the seat":FormattableString.Invariant($"from {far:F0} m"))} it draws {triangles} triangles in {batches} batches");
                last=triangles;
            }
            detail.Refresh(body.position,grain);
            var twin=VehicleModel.Build(VehicleKind.Drover,game.weather.transform);
            Note(twin.Body.Find("Frame").GetComponent<MeshFilter>().sharedMesh==body.Find("Frame").GetComponent<MeshFilter>().sharedMesh,$"a second one shares its meshes");
            twin.Dispose();
        }
    }
}
#endif
