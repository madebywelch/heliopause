using UnityEngine;

namespace Heliopause
{
    // Ways out of a ship that lies in the ground, and back into it. The hatch is
    // always one of them: soil against it can be dug away, and a line covers a
    // drop or a wall that no staircase fits.
    public sealed partial class Expedition
    {
        // The line from the hatch ends where a climber finds footing. That is
        // further out over a deep hole. Zero until it has been measured.
        const float ShortLine=9;
        float line;
        int lineCrash, lineStrokes;
        Vector3 HatchSill => Model ? Hull.Side.Sill : new(2.45f,.05f,-3.32f);
        Vector3 HatchHead => HatchSill+Vector3.up*1.9f;

        // The soil covers the opening when it stands above its lower edge, which
        // depends on how the ship lies.
        internal float HatchCover
        {
            get
            {
                if(!Local.Embedded) return 0;
                float sill=Local.SoilOver(Rotation,HatchSill), head=Local.SoilOver(Rotation,HatchHead);
                return Mathf.Min(sill,head)>-.9f ? Mathf.Max(sill,head) : 0;
            }
        }

        bool AimWreck(Ray ray)
        {
            if(!(Local.Embedded || steps.Stranded) || Hovering || Crew.Visiting) return false;
            if(Outside)
            {
                if(steps.Ready && !steps.Fallback || !NearHatch()) return false;
                focus=Use.ClimbIn;
                Prompt="E   Climb aboard";
                return true;
            }
            if(!Physics.Raycast(ray,out var hit,2.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.collider!=seal) return false;
            if(steps.Ready && !steps.Fallback && HatchCover<=.25f) return false;
            bool blocked=HatchCover>.25f;
            focus=blocked ? Use.Dig : Use.ClimbOut;
            Prompt=blocked ? $"E   Dig out     {HatchCover:0.0} m of ground over the hatch" : "E   Climb out";
            if(NeedsService) Prompt+="      F   "+damage.PatchAction;
            return true;
        }

        // The steps and the ramp are ladders while they are out. Beside a shut
        // hatch a swimmer climbs in by hand.
        bool AimLadder()
        {
            if(!Afloat || !Outside) return false;
            if(Fall.AtDoor(out _))
            {
                focus=Use.Return;
                Prompt="E   Climb aboard";
                return true;
            }
            if(HatchRequested && Feet.Water<=.05f) return false;
            var gap=transform.position-HatchSill;
            if((Model ? gap.x*Hull.Entry.Out : gap.x)<-2 || new Vector2(gap.x,gap.z).sqrMagnitude>4.5f*4.5f) return false;
            focus=Use.ClimbIn;
            Prompt="E   Climb aboard";
            return true;
        }

        // Anyone standing on the ground beside the wreck can reach the line.
        bool NearHatch()
        {
            var gap=Rotation*(transform.position-HatchSill);
            float away=new Vector2(gap.x,gap.z).magnitude;
            // Beside a ship that lies free, only from where the line hangs.
            if(!Local.Embedded) return away<4.5f;
            if(away<ShortLine || away>40) return away<ShortLine;
            if(line==0 || lineStrokes!=ImpactField.Count || lineCrash!=Local.Crashes) Measure(FindFooting(out var feet)?feet:HatchSill);
            return away<line;
        }

        void Measure(Vector3 feet)
        {
            var run=Rotation*(feet-HatchSill);
            line=Mathf.Max(ShortLine,new Vector2(run.x,run.z).magnitude+4);
            lineStrokes=ImpactField.Count;
            lineCrash=Local.Crashes;
        }

        void DigOut()
        {
            if(!Local.DigOut(Rotation,HatchSill,Hull.Side.Out)) { ClimbOut(); return; }
            sounds.Hatch(true);
            Notify("Hatch forced. Ground cleared.");
        }

        // First dry, level ground away from the hatch, clear of the hull.
        bool FindFooting(out Vector3 feet)
        {
            var sill=Rotation*HatchSill;
            var way=Vector3.ProjectOnPlane(Rotation*Hull.Side.Out,Vector3.up);
            if(way.sqrMagnitude<.01f) way=Hull.Side.Out;
            way.Normalize();
            double east=Latitude*OceanWorld.Radius,north=SurfaceAngle*OceanWorld.Radius;
            var inverse=Quaternion.Inverse(Rotation);
            for(float steep=.72f;steep>.2f;steep-=.24f)
            for(float reach=2.5f;reach<=34;reach+=1)
            for(int i=0;i<9;i++)
            {
                var turn=Quaternion.AngleAxis((i+1)/2*(i%2==0?22:-22),Vector3.up)*way;
                var p=sill+turn*reach;
                if(!OceanWorld.TryGround(east+p.x,north+p.z,out float top) ||
                    !OceanWorld.TryLand(east+p.x,north+p.z,out _,out var normal) || normal.y<steep) continue;
                feet=inverse*new Vector3(p.x,top-Local.Position.y+.06f,p.z);
                var up=inverse*Vector3.up;
                if(!Beyond(feet) || Physics.CheckCapsule(feet+up*(motor.radius+.12f),feet+up*(Feet.StandingHeight-motor.radius),
                    motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            feet=default;
            return false;
        }

        bool Beyond(Vector3 feet) => Hull.Walls?.Outside(feet) ?? Engineering.Outside(feet);

        void ClimbOut()
        {
            if(!FindFooting(out var feet)) { Notify("No footing outside the hatch"); return; }
            Measure(feet);
            // The door opens for the climb and shuts once the pilot is through.
            doorsLocked=false;
            RequestHatch(true);
            Feet.Reset();
            motor.enabled=false;
            transform.position=feet;
            var look=Quaternion.Inverse(Rotation)*Vector3.up;
            yaw=(Quaternion.Inverse(GravityMotor.Level(look))*Quaternion.LookRotation(
                Vector3.ProjectOnPlane(feet-HatchSill,look))).eulerAngles.y;
            transform.rotation=Feet.Facing(yaw);
            pitch=-6;
            motor.enabled=!Feet.GravityWalk;
            Recovery=.8f;
        }

        void ClimbIn()
        {
            sounds.Hatch(true);
            EnterAisle(default,Crew.Visiting);
            Recovery=.8f;
        }
    }
}
