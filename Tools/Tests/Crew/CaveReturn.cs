using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        // Guests can be connected for several frames before Return wakes them.
        internal bool PilotRestored=>Active && coming==null;
    }

    public sealed partial class TwoPilots
    {
        static readonly string CavePhase=Environment.GetEnvironmentVariable("CREW_CAVE");
        static bool CaveRun=>CavePhase is "save" or "resume";

        static LavaTube Passage()
        {
            var home=LandingSite.Host;
            for(int r=0;r<12;r++)
            for(int i=-r;i<=r;i++)
            for(int j=-r;j<=r;j++)
                if(Math.Max(Math.Abs(i),Math.Abs(j))==r &&
                    LavaTubes.Of(0,home.East+i*LavaSeek.Side,home.North+j*LavaSeek.Side) is {} cave)
                    return cave.tube;
            throw new InvalidOperationException("No tube near the crew berths");
        }

        static Mooring Beside(LavaTube tube)
        {
            Mooring best=default;
            float slope=0;
            for(int i=36;i<=80;i+=4)
            for(int j=-60;j<=60;j+=4)
            {
                double x=tube.x+(IsHost?-i:i),z=tube.z+j;
                if(!OceanWorld.TryLand(x,z,out float deck,out var up) || up.y<=slope) continue;
                slope=up.y;
                best=new Mooring { World=0, East=x, North=z, Deck=deck, Pose=Quaternion.FromToRotation(Vector3.up,up) };
            }
            if(slope>0) return best;
            throw new InvalidOperationException("No landing beside the mouth");
        }

        JourneyRecord returningPilot;
        int restoredFrames;
        float worstGap;

        void LateUpdate()
        {
            if(returningPilot==null || !crew.PilotRestored) return;
            float gap=Vector3.Distance(returningPilot.Now.Pilot.Feet,game.transform.position);
            if(!(gap<=.35f)) Fail($"frame {restoredFrames} moved {gap:F3} m from saved boots");
            worstGap=Mathf.Max(worstGap,gap);
            restoredFrames++;
        }

        IEnumerator CaveReturn()
        {
            (host,guest)=(0,1);
            bool resume=CavePhase=="resume";
            JourneyRecord Saved()=>Journey.Shelf(Role+(IsHost?".Host":".Guest"))?.Latest;
            returningPilot=resume?Saved():null;
            if(resume) Verify(returningPilot?.Now.Pilot.Present==true,"pilot on disk");
            yield return Connect(continuing:IsHost && resume);
            yield return Wait("crew arrival",()=>!game.Boarding && (IsHost || Find(host)?.Heard==true),60);
            Verify(ReliefMap.Revision==2,"crew on Vesper terrain 2");
            var tube=Passage();
            var a=tube.rings[tube.rings.Length-6].at;
            var b=Unity.Mathematics.math.lerp(a,tube.rings[tube.rings.Length-5].at,.5f);
            var spot=IsHost?a:b;
            double x=tube.x+spot.x,z=tube.z+spot.z;
            float y=tube.floor+spot.y;
            if(!resume)
            {
                var site=Beside(tube);
                game.SetDown(site);
                yield return Wait("on foot",()=>
                {
                    if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact");
                    return game.Seat==Expedition.Station.Walking && !game.ChangingSeat;
                });
                yield return Wait("tube streamed",()=>game.Local.Settled && !game.Hovering && GroundLedger.TryField(x,z,out _) && GroundDigest.Ready,90);
                float floor=GroundLedger.Floor(x,y+.5f,z,GroundLedger.Land(0,x,z));
                Verify(Mathf.Abs(floor-y)<.3f,$"passage at {x},{z}, floor {floor:F3}, plan {y:F3}");
                Place(Quaternion.Inverse(game.Rotation)*new Vector3((float)(x-game.Latitude*OceanWorld.Radius),floor+.08f-game.Local.Position.y,(float)(z-game.SurfaceAngle*OceanWorld.Radius)));
                // Grounded can still refer to the cabin on the placement frame.
                for(int i=0;i<60;i++) yield return null;
            }
            else
            {
                yield return Wait("first 90 restored frames",()=>restoredFrames>=90,90);
                Debug.Log($"CREW READ {Role} maximum drift {worstGap:F3} m in {restoredFrames} frames");
            }
            var feet=game.Rotation*game.transform.position;
            float level=game.Local.Position.y+feet.y;
            double east=game.Latitude*OceanWorld.Radius+feet.x,north=game.SurfaceAngle*OceanWorld.Radius+feet.z;
            float roof=GroundLedger.Land(0,east,north);
            float bed=GroundLedger.Floor(east,level+.5f,north,roof);
            Verify(game.Outside && game.Feet.Grounded && Math.Abs(east-x)<.4 && Math.Abs(north-z)<.4 &&
                Mathf.Abs(level-bed)<.35f && roof-level>2 && GroundLedger.Gap(east,level+1,north)>0,
                $"under the roof at {east},{north}, target {x},{z}, boots {level:F3}, floor {bed:F3}, plan {y:F3}, roof {roof:F3}");
            yield return Sync("inside",120);
            var cut=tube.rings[tube.rings.Length-7].at;
            var bite=new GroundChange(GroundKind.Dig,tube.x+cut.x,tube.floor+cut.y-.3f,tube.z+cut.z,default,.8f);
            if(!resume && IsHost) Verify(GroundJudge.Now(0,bite).Volume>0,"cut the floor");
            yield return Wait("crew cut settled",()=>GroundLog.Order.Exists(r=>r.Change.Same(bite)) && GroundDigest.Ready,90);
            ulong Floor(Unity.Mathematics.float3 p)
            {
                double e=tube.x+p.x,n=tube.z+p.z;
                float h=GroundLedger.Floor(e,tube.floor+p.y+.5f,n,GroundLedger.Land(0,e,n));
                return (uint)BitConverter.SingleToInt32Bits(h);
            }
            yield return Exchange("floor",(Floor(a),Floor(b),Floor(cut)),"same floor at both pilots and the cut");
            yield return Sync("checked");
            if(!resume)
            {
                if(IsHost) crew.Disconnect();
                yield return Title();
                Verify(Saved()?.Now.Pilot.Present==true,"saved inside");
            }
            returningPilot=null;
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
