using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A rotating search beam fixed to the local horizon. Return positions
    // stay on the ground between sweeps, even while the vessel is moving.
    public sealed class LifeDetector
    {
        public const float Range=200, IdentificationRange=64, SweepSeconds=2.4f;
        public struct Track
        {
            public uint Id;
            public string Name, Activity;
            public Vector3 Position;
            public float Bearing, Range, Heading, Course, Speed, Age;
            public bool HasPrevious;
            public float PreviousBearing, PreviousRange;
            internal double east,north,lastEast,lastNorth;
            internal float height;
        }

        // Hull's dorsal array, just above the flush fairing.
        static readonly Vector3 Aperture=new(0,2.78f,-2.78f);
        readonly RaycastHit[] hits=new RaycastHit[24];
        readonly Dictionary<string,string> foodLabels=new();
        Track[] tracks=new Track[FaunaField.Capacity], prior=new Track[FaunaField.Capacity];
        bool enabled;
        float azimuth;
        int world;
        uint seed;

        public bool Enabled
        {
            get => enabled;
            set { enabled=value; if(!value) Reset(); }
        }
        public bool Operating { get; private set; }
        public float LoadKW => Operating?.28f:0;
        public float Bearing { get; private set; }
        public int Count { get; private set; }
        public Track this[int i] => (uint)i<(uint)Count ? tracks[i] : throw new System.ArgumentOutOfRangeException(nameof(i));

        public void Reset()
        {
            Operating=false;
            Count=0;
            Bearing=azimuth=0;
        }

        // The same coast, terrain, outcrop and trunk meshes used by the
        // collision predictor form the local horizon. Over a 200 m chord
        // planetary curvature contributes less than 3 mm at its midpoint.
        bool Visible(in FaunaContact animal,Vector3 up,Vector3 eye,bool handheld,ref bool synced)
        {
            // Match the lowering of the torso in Fauna.shader.
            float rest=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.067f,1,animal.Rest));
            float chest=OceanWorld.Biome(animal.Species)==0?.8f-.569f*rest:.62f-.497f*rest;
            var origin=handheld?eye:Aperture;
            var aim=animal.Position+up*(chest*animal.Scale)-origin;
            float length=aim.magnitude;
            if(!(length>0)) return false;
            if(!synced)
            {
                Physics.SyncTransforms();
                synced=true;
            }
            // The portable unit must also respect the cabin bulkheads.
            if(handheld) return !Physics.Raycast(origin,aim/length,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            int n=Physics.RaycastNonAlloc(origin,aim/length,hits,length,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(hits[i].collider is MeshCollider) return false;
            return n<hits.Length;
        }

        static float Compass(Vector3 v) => Mathf.Repeat(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg,360);

        // Classify the visible pose at the time of the fix. Lowering a
        // head alone doesn't establish contact with a particular plant.
        internal string Observe(in FaunaContact animal)
        {
            if(animal.Speed>=2.5f) return "RUNNING";
            if(animal.Speed>.05f)
            {
                // Travel is the accepted step in the animal's body frame.
                var step=animal.Travel;
                if(Mathf.Abs(step.x)>Mathf.Abs(step.y)) return "SIDESTEPPING";
                return step.y<0?"BACKING UP":"WALKING";
            }
            if(animal.Rest>=.5f) return "RESTING";
            string plant=animal.FeedingOn;
            if(animal.Graze>.75f && !string.IsNullOrEmpty(plant))
            {
                if(!foodLabels.TryGetValue(plant,out string label))
                    foodLabels[plant]=label="EATING "+plant.ToUpperInvariant();
                return label;
            }
            if(Mathf.Abs(animal.TurnRate)>=.1f) return "TURNING";
            if(animal.Graze>.75f) return "HEAD DOWN";
            return animal.Vigilance>=.5f?"WATCHING":"STANDING";
        }

        public void Tick(Expedition game,FaunaField fauna,float dt)
        {
            if(!Enabled || game.AtTitle || game.Lost || !game.Power.Live || game.InOrbit || game.Route.Active ||
                game.Local.Clearance>Range || !game.systems.IsOn("Instruments"))
            {
                Reset();
                return;
            }
            Sweep(game,fauna,dt,TerrainChart.Heading(game),Vector3.zero,false);
        }

        internal void Sweep(Expedition game,FaunaField fauna,float dt,float heading,Vector3 eye,bool handheld)
        {
            if(world!=OceanWorld.World || seed!=OceanWorld.Seed(world))
            {
                Reset();
                world=OceanWorld.World;
                seed=OceanWorld.Seed(world);
            }
            if(game.Paused || !(dt>0) || !float.IsFinite(dt)) return;
            if(handheld && !Operating) azimuth=heading-6;
            Operating=true;
            float range=handheld?IdentificationRange:Range;
            float arc=360*(dt/SweepSeconds);
            azimuth=Mathf.Repeat(azimuth+arc,360);
            Bearing=Mathf.Repeat(azimuth-heading,360);

            var pose=game.Rotation;
            var inverse=Quaternion.Inverse(pose);
            var up=inverse*Vector3.up;
            var observer=pose*eye;
            double east=game.Latitude*OceanWorld.Radius+observer.x,north=game.SurfaceAngle*OceanWorld.Radius+observer.z;
            float height=game.Local.Position.y+observer.y;
            bool synced=false;
            (tracks,prior)=(prior,tracks);
            int previous=Count;
            Count=0;
            for(int i=0;i<fauna.Count;i++)
            {
                var animal=fauna[i];
                var relative=animal.Position-eye;
                float distance2=relative.sqrMagnitude;
                if(!(distance2<=range*range)) continue;
                int j=0;
                while(j<previous && prior[j].Id!=animal.Id) j++;
                bool known=j<previous;
                var track=known?prior[j]:default;
                var offset=pose*relative;
                if(Mathf.Repeat(azimuth-Compass(offset),360)<arc)
                {
                    if(!Visible(animal,up,eye,handheld,ref synced)) continue;
                    track.HasPrevious=known;
                    track.lastEast=track.east;
                    track.lastNorth=track.north;
                    track.east=animal.East;
                    track.north=animal.North;
                    track.height=height+offset.y;
                    track.Id=animal.Id;
                    track.Name=distance2<=IdentificationRange*IdentificationRange?animal.Name:null;
                    track.Activity=track.Name==null?null:Observe(animal);
                    track.Heading=Compass(pose*animal.Forward);
                    track.Course=track.Heading;
                    if(animal.Speed>.05f)
                    {
                        // Undo the body-frame projection in FaunaField.Move.
                        // Facing follows the tilted torso, travel the ground.
                        var forward=animal.Direction;
                        var right=new Vector2(forward.y,-forward.x);
                        var step=forward*animal.Travel.y+right*animal.Travel.x;
                        track.Course=Mathf.Repeat(Mathf.Atan2(step.x,step.y)*Mathf.Rad2Deg,360);
                    }
                    track.Speed=animal.Speed;
                    track.Age=0;
                }
                else
                {
                    // A moving target can take a little longer than one
                    // rotation to cross the beam. Never extrapolate its path.
                    if(!known || (track.Age+=dt)>SweepSeconds*1.25f) continue;
                    offset=new Vector3((float)(track.east-east),track.height-height,(float)(track.north-north));
                    if(offset.sqrMagnitude>range*range) continue;
                }

                track.Position=eye+inverse*offset;
                track.Range=new Vector2(offset.x,offset.z).magnitude;
                track.Bearing=Mathf.Repeat(Compass(offset)-heading,360);
                if(track.HasPrevious)
                {
                    var last=new Vector3((float)(track.lastEast-east),0,(float)(track.lastNorth-north));
                    track.PreviousBearing=Mathf.Repeat(Compass(last)-heading,360);
                    track.PreviousRange=last.magnitude;
                }
                int slot=Count++;
                while(slot>0 && tracks[slot-1].Range>track.Range)
                {
                    tracks[slot]=tracks[slot-1];
                    slot--;
                }
                tracks[slot]=track;
            }
        }
    }
}
