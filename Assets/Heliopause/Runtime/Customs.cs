using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed class Customs : IDisposable
    {
        public const float PatrolSeconds=42;
        const float Acquisition=1000, OrbitRadius=230, EastBias=205;
        static readonly Color Idle=new(.12f,.78f,1), Alert=new(1,.36f,.045f), Danger=new(1,.08f,.025f);
        readonly RaycastHit[] hits=new RaycastHit[16];
        CustomsDrone drone;
        CustomsSweep sweep;
        Shipment tracking;
        string receipt;
        Vector3 sidestep;
        float distance,receiptSeconds,probe;
        bool visible,clear,restricted,inPort;

        public bool Scanning => sweep.Scanning;
        internal Vector3 Offset {get;private set;}
        public bool Visible => visible;
        internal float Progress => sweep.Scan;

        public static int Fine(Shipment job) =>
            job?.Kind==FreightKind.Contraband ? Math.Max(1,job.Fee/4) : 0;

        // Offset the circuit east of the apron. Hovering west of the depot
        // gives the pilot a predictable opening on the far half of every lap.
        public static Vector3 Patrol(double seconds)
        {
            double phase=2*Math.PI*(seconds%PatrolSeconds)/PatrolSeconds;
            return new(EastBias+OrbitRadius*(float)Math.Cos(phase),85+12*(float)Math.Sin(2*phase),OrbitRadius*(float)Math.Sin(phase));
        }

        // Project the maximum footprint onto the landing point. Positive
        // time guarantees horizontal separation even at patrol altitude.
        public static float LandingWindow(double seconds)
        {
            const float offset=EastBias+FreightRoute.Apron;
            const float limit=(CustomsSweep.Range*CustomsSweep.Range-offset*offset-OrbitRadius*OrbitRadius)
                /(2*offset*OrbitRadius);
            double end=Math.Acos(limit)*PatrolSeconds/(2*Math.PI);
            double t=Math.IEEERemainder(seconds,PatrolSeconds);
            if(t < -end) t+=PatrolSeconds;
            return (float)(t<end?end-t:t+end-PatrolSeconds);
        }

        public string Status
        {
            get
            {
                if(receiptSeconds>0) return receipt;
                if(!visible || !restricted || inPort) return "";
                if(Scanning)
                {
                    if(sweep.Held>0) return $"SURRENDER  {sweep.Held:0%}";
                    return $"SCAN {Mathf.CeilToInt((1-sweep.Scan)*CustomsSweep.ScanSeconds)}S   HOLD Y TO YIELD";
                }
                if(sweep.Scan>0) return $"LOSING LOCK  {sweep.Scan:0%}";
                if(distance<=CustomsSweep.Range) return "PATROL   MASKED";
                float window=LandingWindow(BinarySystem.Time);
                return window>0?$"LZ CLEAR FOR {Mathf.FloorToInt(window)}S":$"LZ OPENS IN {Mathf.CeilToInt(-window)}S";
            }
        }

        void Receipt(string text)
        {
            receipt=text;
            receiptSeconds=5;
        }

        // Only the captain settles fees. Switching chart selections or unloading
        // a single case from a mixed delivery cannot reset an active scan.
        static Shipment Inbound(CourierManifest manifest,int world)
        {
            Shipment first=null;
            for(int i=0;i<manifest.Capacity;i++)
            {
                var job=manifest[i];
                if(job==null || job.Stage==FreightStage.Pickup || job.Destination!=world) continue;
                if(job.Kind==FreightKind.Contraband) return job;
                if(!job.Inspected) first??=job;
            }
            return first;
        }

        bool Sight(Expedition game,Vector3 offset,Quaternion inverse)
        {
            // Check the streamed rock mesh, then terrain beyond its current
            // edge. Cabin colliders are boxes and cannot mask the transponder.
            var ray=inverse*(Vector3.up*1.5f-offset);
            int count=Physics.RaycastNonAlloc(inverse*offset,ray.normalized,hits,ray.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) if(hits[i].collider is MeshCollider) return false;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float height=game.Local.Position.y;
            int n=Mathf.CeilToInt(distance/OceanWorld.Spacing);
            for(int i=1;i<n;i++)
            {
                float t=i/(float)n;
                double x=east+offset.x*t, z=north+offset.z*t;
                if(!OceanWorld.TryFloor(x,z,out float floor)) floor=OceanWorld.Height(x,z);
                if(floor>=height+Mathf.Lerp(1.5f,offset.y,t)) return false;
            }
            return true;
        }

        void Resolve(Expedition game,bool surrender)
        {
            var manifest=game.Manifest;
            int before=manifest.Credits,removed=0;
            for(int i=0;i<manifest.Capacity;i++)
            {
                var job=manifest[i];
                if(job==null || job.Stage==FreightStage.Pickup || job.Destination!=OceanWorld.World) continue;
                if(job.Kind!=FreightKind.Contraband)
                {
                    if(!job.Inspected) manifest.ClearCustoms(i);
                }
                else if(manifest.Confiscate(game,i,surrender?0:Fine(job))) removed++;
            }
            int paid=before-manifest.Credits;
            Receipt(removed==0?(restricted?"SEIZURE FAILED":"CUSTOMS   CLEARED"):surrender?$"SURRENDERED {removed}   NO FINE":
                paid>0?$"SEIZED {removed}   -{paid} CR":$"SEIZED {removed}");
        }

        void Hide()
        {
            if(visible) drone?.Hide();
            visible=false;
            tracking=null;
            sidestep=default;
            probe=0;
            sweep=default;
        }

        public void Tick(Expedition game,float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return;
            receiptSeconds=Math.Max(0,receiptSeconds-dt);
            if(game.AtTitle || game.Lost || game.InOrbit)
            {
                receiptSeconds=0;
                Hide();
                return;
            }

            // Passengers see the captain's actual sightline and sidestep.
            // Never test another pilot's cargo against the local wallet.
            if(game.Crew?.Visiting==true)
            {
                receiptSeconds=0;
                var frame=game.ObserverShip;
                if(!frame.PatrolVisible) { Hide(); return; }
                tracking=null;
                sweep=default;
                Offset=frame.PatrolOffset;
                Show(Quaternion.Inverse(game.Rotation),frame.PatrolLock,frame.PatrolProgress);
                return;
            }
            var inbound=Inbound(game.Manifest,OceanWorld.World);
            // Finish the patrol after clearance or handover. The physical
            // drone only leaves the scene when the depot is out of view.
            var job=inbound??tracking;
            if(job==null || job.Destination!=OceanWorld.World || game.Altitude>Acquisition)
            {
                Hide();
                return;
            }
            var target=FreightRoute.Offset(game,job.DropEast,job.DropNorth);
            if(!(target.sqrMagnitude<=Acquisition*Acquisition))
            {
                Hide();
                return;
            }

            // A grounded ship inside the receiving yard is safe to unload.
            // Taking off again with contraband puts the cargo back at risk.
            if(tracking?.Id!=job.Id)
            {
                tracking=job;
                receiptSeconds=probe=0;
                sweep=default;
            }
            restricted=inbound?.Kind==FreightKind.Contraband;
            inPort=game.FreightLanded && target.sqrMagnitude<=CourierManifest.Reach*CourierManifest.Reach;
            var track=Patrol(BinarySystem.Time);
            float floor=OceanWorld.Height(job.DropEast+track.x,job.DropNorth+track.z,10);
            var offset=new Vector3(target.x+track.x,Math.Max(0,floor)+track.y-game.Local.Position.y,target.y+track.z);
            // Keep clear of the courier's hull even on a head-on intercept.
            if(offset.sqrMagnitude>=90*90) sidestep=default;
            else
            {
                if(sidestep==Vector3.zero)
                {
                    var velocity=Patrol(BinarySystem.Time+.5)-track-game.Local.Velocity*.5f;
                    sidestep=Vector3.Cross(velocity,Vector3.up).normalized;
                    if(sidestep==Vector3.zero) sidestep=Vector3.right;
                    if(Vector3.Dot(sidestep,offset)<0) sidestep=-sidestep;
                }
                offset+=sidestep*(38*Mathf.SmoothStep(0,1,Mathf.InverseLerp(90,30,offset.magnitude)));
            }
            Offset=offset;
            distance=offset.magnitude;
            var inverse=Quaternion.Inverse(game.Rotation);
            probe-=dt;
            if(distance>CustomsSweep.Range || inPort || inbound==null)
            {
                probe=0;
                clear=false;
            }
            else if(probe<=0)
            {
                clear=Sight(game,offset,inverse);
                probe=.12f;
            }

            bool scanning=Scanning;
            if(!restricted)
            {
                sweep=default;
                if(inbound!=null && (clear || inPort)) Resolve(game,false);
            }
            else if(inPort) sweep=default;
            else
            {
                bool surrender=game.Seat==Expedition.Station.Helm && !game.Paused &&
                    !game.ChangingSeat && game.Crew?.MenuOpen!=true && Keyboard.current?.yKey.isPressed==true;
                var outcome=sweep.Step(dt,distance,clear,surrender);
                if(outcome!=CustomsSweep.Outcome.Pending)
                    Resolve(game,outcome==CustomsSweep.Outcome.Surrendered);
                if(scanning!=Scanning && game.Seat==Expedition.Station.Helm) game.SwitchSound(Scanning);
            }

            Show(inverse,Scanning,sweep.Scan);
        }

        void Show(Quaternion inverse,bool locked,float progress)
        {
            visible=true;
            drone??=new CustomsDrone();
            float phase=(float)(BinarySystem.Time%1);
            float pulse=locked?4+3*Mathf.Cos(phase*4*Mathf.PI):2;
            drone.Show(inverse,Offset,!locked?Idle:progress<.66f?Alert:Danger,pulse);
        }

        public void Dispose()
        {
            Hide();
            drone?.Dispose();
            drone=null;
        }
    }

    public sealed partial class Avionics
    {
        bool DrawCustoms(Panel p,Vector2 center,float heading)
        {
            var patrol=game.Inspection;
            if(patrol==null) return false;
            var color=patrol.Scanning?(patrol.Progress>=.66f?Red:Gold):Cyan;
            if(patrol.Visible && chart.Range>0)
            {
                var offset=patrol.Offset;
                var relative=TerrainChart.Relative(new(offset.x,offset.z),heading);
                // Separate a distant patrol from the landing marker on the
                // same bearing. Preserve the bow symbol directly overhead.
                var delta=relative*(96/chart.Range);
                if(delta.sqrMagnitude>85*85) delta=delta.normalized*54;
                var point=center+delta;
                if(delta.sqrMagnitude>=18*18)
                {
                    p.Circle(point,5,6,Color.black);
                    p.Circle(point,5,2,color);
                    p.Line(point+Vector2.left*9,point+Vector2.left*3,2,color);
                    p.Line(point+Vector2.right*9,point+Vector2.right*3,2,color);
                }
                else p.Circle(center,13,2,color);
                if(patrol.Scanning) p.Bar(12,-111,221*patrol.Progress,3,color);
            }
            string message=patrol.Status;
            if(message.Length==0) return false;
            p.Text(12,-135,message,17,color,false,221);
            return true;
        }
    }
}
