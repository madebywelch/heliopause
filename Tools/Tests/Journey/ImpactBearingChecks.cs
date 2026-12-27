#if UNITY_EDITOR
using UnityEngine;

namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        static void CheckImpactBearing(Expedition game)
        {
            // Both drive bells touch together in a vertical tail-first crash.
            // Their pressure centre lies in the gap between the engines.
            var support=new LandingSupport();
            var normal=Vector3.forward;
            float floor=support.Height(normal,0,out _);
            var center=support.Contact(normal,0,floor,out int section,out var bearing);
            Require(section==0 && Mathf.Abs(center.x)<.001f && Mathf.Abs(bearing.x)>3 &&
                Mathf.Abs(bearing.z-center.z)<.001f,"tied stern bearings straddle the load centre");

            var flight=new ProximityFlight();
            var velocity=Vector3.down*52;
            flight.Hit(game,bearing,Vector3.up,section,1,ref velocity,1f/60,
                contactPose:Quaternion.FromToRotation(normal,Vector3.up),loadCenter:center);
            var state=new JourneyRecord();
            game.damage.Capture(state);
            Require(state.Strikes.Length==1 && state.Strikes[0].Point==bearing &&
                Mathf.Abs(state.FrameAnchor.x)>1.5f && game.damage.FrameFailed,
                "failed frame and saved strike are on a struck engine");
            Require(Mathf.Abs(flight.AngularVelocity.z)<.001f && Mathf.Abs(velocity.x)<.001f,
                "symmetric stern impact retains balanced angular response");
            game.damage.Service();
            CheckBuriedMooring(game);
            CheckWorkedGround();
            CheckDryPit(game);
        }

        // Work one place over and over. A save and a late join have to give the very
        // same ground, and growing one stroke must not move it under anybody's feet.
        static void CheckWorkedGround()
        {
            const int span=60;
            float[] Field()
            {
                var field=new float[span*span];
                for(int i=0;i<field.Length;i++) field[i]=ImpactField.Sample(1985+i%span,2985+i/span);
                return field;
            }
            foreach(int seed in new[]{5,6,7})
            foreach(bool tool in new[]{false,true})
            {
                var random=new System.Random(seed);
                float U() => (float)random.NextDouble();
                ImpactField.Reset();
                var before=Field();
                float jump=0;
                for(int i=0;i<400;i++)
                {
                    // Either whatever happens there, or one tool on a few spots.
                    float a=U()*2*Mathf.PI;
                    var stroke=tool ? new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,2000+i%5*2+.1f*U(),3000+i%4*2,.25f,1.4f,Vector2.right,0,1,.05f,1.5f) :
                        new GroundStroke(i%3==0?GroundStroke.Op.Furrow:GroundStroke.Op.Pit,OceanWorld.World,2000+i%10*3+U(),3000+i%7*4+U(),.3f+U(),1.5f+3*U(),
                            new Vector2(Mathf.Cos(a),Mathf.Sin(a)),i%2==0?0:6*U(),.5f+.5f*U(),.1f*U(),2+2*U());
                    int count=ImpactField.Count;
                    Require(ImpactField.Lay(OceanWorld.World,stroke)==ImpactField.Laid.Done,"a stroke is accepted");
                    if(ImpactField.Count>count) { before=null; continue; }
                    before??=Field();
                    ImpactField.Lay(OceanWorld.World,stroke);
                    var after=Field();
                    for(int k=0;k<after.Length && ImpactField.Count==count;k++)
                    {
                        float own=0,ignored=0;
                        stroke.Sample(1985+k%span,2985+k/span,ref own,ref ignored);
                        jump=Mathf.Max(jump,Mathf.Abs(after[k]-before[k]-own));
                    }
                    before=null;
                }
                var live=Field();
                int kept=ImpactField.Count;
                string saved=ImpactField.Capture();
                ImpactField.Restore(saved);
                Require(ImpactField.Count==kept && ImpactField.Capture()==saved && System.MemoryExtensions.SequenceEqual<float>(live,Field()),
                    $"{kept} strokes on worked ground come back exactly");
                Require(jump<=.031f && (!tool || kept<80),$"one growing stroke moves the ground by {jump*100:F1} cm at most, {kept} strokes kept");
            }
            ImpactField.Reset();
        }

        // A hole on dry land stays dry, however far below the sea it reaches.
        static void CheckDryPit(Expedition game)
        {
            var site=LandingSite.Current;
            ImpactField.Reset();
            ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,site.East,site.North,site.Deck+30,14,Vector2.right,0,1,2,12));
            Require(OceanWorld.TryLand(site.East,site.North,out float deck,out _) && deck+LandingGear.Feet[0].y<-20 &&
                OceanWorld.DryPit(site.East,site.North),"a hole below the level of the sea is still land");
            ImpactField.Reset();
        }

        // Dive into the ground, save, forget the ground, and come back to the
        // same wreck in the same hole. Then dig to the hatch and pull free.
        static void CheckBuriedMooring(Expedition game)
        {
            var flight=game.Local;
            var site=LandingSite.Current;
            ImpactField.Reset();
            var pose=Quaternion.Euler(72,0,0);
            game.StopTurn(pose);
            flight.ManualEntry(site.Latitude,site.Longitude,site.Deck+24,new Vector3(0,-140,40));
            for(int i=0;i<600 && !flight.Embedded;i++) flight.Tick(game,Vector3.zero,1f/60,game.Rotation);
            Require(flight.Embedded && flight.Buried is >.25f and <.95f && !game.Lost && !game.damage.Debris,
                $"dive leaves {flight.Buried:P0} of the ship in the ground and its pilot alive");
            pose=game.Rotation;
            float share=flight.Buried, deck=flight.Position.y;
            var port=new Mooring { World=OceanWorld.World, East=flight.Latitude*OceanWorld.Radius,
                North=flight.Longitude*OceanWorld.Radius, Deck=deck, Pose=pose, Buried=flight.Embedded };
            string ground=ImpactField.Capture();
            Require(port.Valid && ImpactField.Parse(ground,null) && ground.Length>0,"a buried mooring and its ground are valid in a save");
            Require(ImpactField.Parse(null,null) && !ImpactField.Parse("AAAA",null),"older journeys load and a damaged ground is refused");
            ImpactField.Reset();
            flight.ManualEntry(site.Latitude,site.Longitude,site.Deck,Vector3.zero);
            Require(!flight.Embedded && ImpactField.Count==0,"a new flight has neither wreck nor hole");
            ImpactField.Restore(ground);
            flight.Park(LandingSite.Recover(port));
            game.StopTurn(port.Pose);
            flight.Restore(port.Pose);
            Require(flight.Embedded && flight.HullRest && !flight.Active && Mathf.Abs(flight.Position.y-deck)<.01f &&
                Quaternion.Angle(game.Rotation,pose)<.1f && Mathf.Abs(flight.Buried-share)<.12f,
                $"the saved wreck lies in its hole again, {flight.Buried:P0} in the ground");
            Require(ImpactField.TryPress(port.World,port.East,port.North,20,out var press) && press.depth>4,
                "the restored ground still holds the hull");
            var sill=new Vector3(4.5f,.05f,KestrelWalk.Entrance);
            float over=flight.SoilOver(pose,sill);
            if(over>0) Require(flight.DigOut(pose,sill,Vector3.right) && flight.SoilOver(pose,sill)<over-.2f*over,
                $"digging lowers {over:F1} m of ground over the hatch to {flight.SoilOver(pose,sill):F1} m");
            ImpactField.Lay(port.World,press.Vacate(port.World));
            Require(!ImpactField.TryPress(port.World,port.East,port.North,20,out _) &&
                ImpactField.Sample(press.east,press.north)<-2,"the hole a hull leaves takes the place of the stroke that held it");
            ImpactField.Reset();
            game.damage.Service();
            LandingSite.Recover(new Mooring { World=site.World,East=site.East,North=site.North,Deck=site.Deck,Pose=site.Pose });
            flight.Park(LandingSite.Current);
            game.StopTurn(site.Pose);
        }
    }
}
#endif
