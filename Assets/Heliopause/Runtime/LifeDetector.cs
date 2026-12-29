using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A rotating search beam fixed to the local horizon. Return positions
    // stay at the last fix between sweeps, even while the vessel is moving.
    public sealed class LifeDetector
    {
        public const float Range=200, IdentificationRange=64, SweepSeconds=2.4f;
        // An identified animal's traits belong to its fix, just like its course.
        // Do not resample its diet or age while the pulse is held.
        public readonly struct Profile
        {
            public readonly string Stage, Role, Diet;
            public readonly float Years;
            public readonly bool Predator;

            internal Profile(in FaunaContact animal,string diet)
            {
                Stage=animal.Age switch {
                    FaunaAge.Juvenile=>"JUVENILE",FaunaAge.Adolescent=>"ADOLESCENT",
                    FaunaAge.Elder=>"ELDER",_=>"ADULT"
                };
                Role=Place(in animal);
                Predator=animal.Predator;
                Years=animal.AgeYears;
                Diet=diet;
            }
        }

        // Its place among the others, in plain words.
        public static string Place(in FaunaContact animal) => animal.Role switch {
            FaunaRole.Hunter=>animal.Maturity<1?"WITH ITS MOTHER":animal.Dependents>0?"MOTHER":"HUNTS ALONE",
            FaunaRole.Dependent=>animal.Age==FaunaAge.Juvenile?"WITH ITS MOTHER":"NOT YET GROWN",
            FaunaRole.Leader=>"LEADS THE BAND",
            _=>animal.Dependents>0?"MOTHER":animal.Role==FaunaRole.Sentinel?"KEEPS WATCH":animal.Male?"BULL":"ONE OF THE BAND"
        };

        // What an act is called by someone who sees it.
        static string Word(in FaunaContact animal) => animal.Act switch {
            FaunaAct.Drink=>"DRINKING",FaunaAct.Wade=>"FEEDING UNDER WATER",FaunaAct.Lick=>"LICKING SALT",
            FaunaAct.Bask=>"WARMING IN THE SUN",FaunaAct.Nurse=>animal.Maturity<1?"SUCKLING":"NURSING",
            FaunaAct.Nuzzle=>"GREETING",FaunaAct.Play=>"PLAYING",FaunaAct.Display=>"SHOWING ITS SIZE",
            FaunaAct.Parallel=>"SIZING UP A RIVAL",FaunaAct.Clash=>"FIGHTING A RIVAL",FaunaAct.Shove=>"SHOVING",
            FaunaAct.Court=>"COURTING",FaunaAct.Guard=>"GUARDING A MATE",FaunaAct.Mark=>"MARKING ITS GROUND",
            FaunaAct.Call=>"CALLING",FaunaAct.Ambush=>"LYING IN WAIT",FaunaAct.Drag=>"DRAGGING A KILL",
            FaunaAct.Stand when animal.Species==FaunaKinds.Lowmane && animal.Focus==Vector2.zero=>"COOLING IN THE WIND",
            FaunaAct.Stand=>"STANDING BY THE DEAD",FaunaAct.Limp=>"LAME",FaunaAct.Ring=>"HOLDING THE RING",
            FaunaAct.Freeze=>"HIDING",_=>null
        };

        public struct Track
        {
            public uint Id;
            public string Name, Activity;
            public Profile? Animal;
            public Vector3 Position;
            public float Bearing, Range, Heading, Course, Speed, Age;
            public bool HasPrevious, Marine;
            public float Depth;
            public float PreviousBearing, PreviousRange;
            internal double east,north,lastEast,lastNorth;
            internal float height;
        }

        // Hull's dorsal array, just above the flush fairing.
        static readonly Vector3 Aperture=new(0,2.78f,-2.78f);
        readonly RaycastHit[] hits=new RaycastHit[24];
        readonly Dictionary<string,string> foodLabels=new();
        readonly string[,] favorites=new string[OceanWorld.WorldCount,FloraLineage.SpeciesCount];
        const int Capacity=FaunaField.Capacity+MarineField.Capacity+HearthField.ScanCapacity;
        Track[] tracks=new Track[Capacity], prior=new Track[Capacity];
        bool enabled;
        float lastRange;
        float pulse,hold;
        public bool Pulsing => pulse>0;
        public bool Holding => hold>0;
        public float Pulse01 => Holding?1:Pulsing?1-pulse/SweepSeconds:0;

        public void Pulse()
        {
            if(Pulsing) return;
            if(!Enabled) Reset();
            world=OceanWorld.World;
            seed=OceanWorld.Seed(world);
            pulse=SweepSeconds;
        }
        float azimuth;
        int world;
        uint seed;

        public bool Enabled
        {
            get => enabled;
            set { enabled=value; if(!value) Reset(); else if(Holding) Reset(); }
        }
        public bool Operating { get; private set; }
        public float LoadKW => Operating?.28f:0;
        public float Bearing { get; private set; }
        public int Count { get; private set; }
        public Track this[int i] => (uint)i<(uint)Count ? tracks[i] : throw new System.ArgumentOutOfRangeException(nameof(i));

        public void Forget(uint id)
        {
            for(int i=0;i<Count;i++)
            {
                if(tracks[i].Marine || tracks[i].Id!=id) continue;
                Count--;
                System.Array.Copy(tracks,i+1,tracks,i,Count-i);
                tracks[Count]=default;
                return;
            }
        }

        public void Reset()
        {
            Operating=false;
            lastRange=0;
            pulse=hold=0;
            Count=0;
            Bearing=azimuth=0;
        }

        // The same coast, terrain, outcrop and trunk meshes used by the
        // collision predictor form the local horizon. Over a 200 m chord
        // planetary curvature contributes less than 3 mm at its midpoint.
        static Vector3 Chest(in FaunaContact animal,Vector3 up)
        {
            // Aim a little below the middle of the ribs, wherever the body is.
            var build=FaunaModels.Build(animal.Species);
            float rest=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.067f,1,animal.Rest));
            float chest=build.Chest.y-.06f-.5f*(build.KneelBy+build.SitBy)*rest;
            if(animal.Predator) chest+=.285f*animal.Pounce-FaunaBuild.Creep*animal.Vigilance;
            return animal.Position+up*(chest*animal.Scale);
        }

        bool Visible(Expedition game,Vector3 target,Vector3 eye,bool handheld,ref bool synced)
        {
            var origin=handheld?eye:Aperture;
            var aim=target-origin;
            float length=aim.magnitude;
            if(!(length>0)) return false;
            // The portable unit looks out of the windows like its owner.
            if(handheld) return game.Lookout.Look(new Ray(origin,aim/length),length).Clear;
            if(!synced)
            {
                Physics.SyncTransforms();
                synced=true;
            }
            int n=Physics.RaycastNonAlloc(origin,aim/length,hits,length,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(hits[i].collider is MeshCollider) return false;
            return n<hits.Length;
        }

        static float Compass(Vector3 v) => Mathf.Repeat(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg,360);

        internal Profile Describe(in FaunaContact animal)
        {
            if(animal.Predator) return new Profile(animal,"HUNTS GRAZERS");
            if(animal.Species==FaunaKinds.Lowmane) return new Profile(animal,"RAINTRIPE, STOVECUSHION, THAWFOLD");
            int world=OceanWorld.World,kind=Forage.Favorite(animal.Species);
            string diet=favorites[world,kind]??=
                "FAVORS "+FloraLineage.For(world,kind,0).SpeciesName.ToUpperInvariant();
            return new Profile(animal,diet);
        }

        // Classify the visible pose at the time of the fix. Lowering a
        // head alone doesn't establish contact with a particular plant.
        public string Observe(in FaunaContact animal)
        {
            if(Word(in animal) is {} act && !(animal.Alarm>.5f && animal.Speed>=2.5f)) return act;
            if(animal.Rest>=.5f) return "RESTING";
            string meal=animal.FeedingOn;
            if((animal.Predator?animal.Feeding:animal.Graze>.75f) && !string.IsNullOrEmpty(meal))
            {
                if(!foodLabels.TryGetValue(meal,out string label))
                    foodLabels[meal]=label="EATING "+meal.ToUpperInvariant();
                return label;
            }
            if(animal.Predator)
            {
                if(animal.Hunt==HuntPhase.Pouncing) return "POUNCING";
                if(animal.Hunt==HuntPhase.Pursuing) return "CHASING";
                if(animal.Hunt==HuntPhase.Stalking) return "STALKING";
            }
            if(animal.Alarm>.5f && animal.Speed>=2.5f) return "FLEEING";
            if(animal.Waiting) return "WAITING TO DRINK";
            if(animal.Vigilance>=.5f) return "WATCHING";
            if(animal.Graze>.5f) return "FORAGING";
            return animal.Speed>.05f?"TRAVELLING":"AT EASE";
        }

        public void Tick(Expedition game,FaunaField fauna,float dt)
        {
            float reach=game.ObservedHull?.WildlifeRange??Range;
            if(lastRange!=0 && lastRange!=reach) Reset();
            lastRange=reach;
            if((!Enabled && !Pulsing && !Holding) || game.AtTitle || game.Lost || !game.Power.Live || game.InOrbit || game.Route.Active ||
                game.Local.Clearance>reach || !game.systems.IsOn("Instruments"))
            {
                Reset();
                return;
            }
            if(game.Paused || !(dt>0) || !float.IsFinite(dt)) return;
            if(Holding && (hold-=dt)<=0) { Reset(); return; }
            if(!Enabled && Pulsing) dt=Mathf.Min(dt,pulse);
            Sweep(game,fauna,dt,TerrainChart.Heading(game),Vector3.zero,false);
            if(Pulsing && (pulse-=dt)<=0 && !Enabled)
            {
                hold=8;
                Operating=false;
            }
        }

        internal void Sweep(Expedition game,FaunaField fauna,float dt,float heading,Vector3 eye,bool handheld)
        {
            if(world!=OceanWorld.World || seed!=OceanWorld.Seed(world))
            {
                Reset();
                world=OceanWorld.World;
                seed=OceanWorld.Seed(world);
                if(!handheld && !Enabled) return;
            }
            if(game.Paused || !(dt>0) || !float.IsFinite(dt)) return;
            if(handheld && !Operating) azimuth=heading-6;
            Operating=!Holding;
            float range=handheld?IdentificationRange:game.ObservedHull?.WildlifeRange??Range;
            // Reproject the last measured positions during a single-shot
            // hold, without sampling motion or behaviour again.
            float arc=Holding?0:360*(dt/SweepSeconds);
            // Rounding the timer and the bearing separately can leave north
            // just outside the last step of a single revolution.
            if(!handheld && !Enabled && Pulsing && dt==pulse)
                arc+=Mathf.Max(0,Mathf.DeltaAngle(azimuth+arc,0));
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
            int regular=fauna.Count+(game.Marine?.Count??0);
            int total=regular+(fauna.Hearths?.ScanCount??0);
            for(int i=0;i<total;i++)
            {
                bool keeper=i>=regular, marine=i>=fauna.Count && !keeper;
                var worker=keeper?fauna.Hearths[i-regular]:default;
                var animal=marine || keeper?default:fauna[i];
                var swimmer=marine?game.Marine[i-fauna.Count]:default;
                uint id=keeper?worker.Id:marine?swimmer.Id:animal.Id;
                var relative=(keeper?worker.Position:marine?swimmer.Position:animal.Position)-eye;
                float distance2=relative.sqrMagnitude;
                if(!(distance2<=range*range)) continue;
                int j=0;
                while(j<previous && (prior[j].Id!=id || prior[j].Marine!=marine)) j++;
                bool known=j<previous;
                var track=known?prior[j]:default;
                var offset=pose*relative;
                if(Mathf.Repeat(azimuth-Compass(offset),360)<arc)
                {
                    var target=keeper?worker.Position:marine?swimmer.Position:Chest(animal,up);
                    if(!Visible(game,target,eye,handheld,ref synced)) continue;
                    track.HasPrevious=known;
                    track.lastEast=track.east;
                    track.lastNorth=track.north;
                    track.east=keeper?worker.East:marine?swimmer.East:animal.East;
                    track.north=keeper?worker.North:marine?swimmer.North:animal.North;
                    track.height=height+offset.y;
                    track.Id=id;
                    track.Marine=marine;
                    track.Depth=swimmer.Depth;
                    track.Name=distance2<=IdentificationRange*IdentificationRange?(keeper?worker.Name:marine?swimmer.Name:animal.Name):null;
                    track.Activity=track.Name==null?null:keeper?worker.Activity:marine?swimmer.Activity:Observe(animal);
                    track.Animal=track.Name==null || marine || keeper?null:Describe(animal);
                    track.Heading=Compass(pose*(keeper?worker.Forward:marine?swimmer.Forward:animal.Forward));
                    track.Course=track.Heading;
                    if(marine && swimmer.Speed>.05f)
                        track.Course=Compass(new Vector3(swimmer.course.x,0,swimmer.course.y));
                    else if(!marine && animal.Speed>.05f)
                    {
                        // Undo the body-frame projection in FaunaField.Move.
                        // Facing follows the tilted torso, travel the ground.
                        var forward=animal.Direction;
                        var right=new Vector2(forward.y,-forward.x);
                        var step=forward*animal.Travel.y+right*animal.Travel.x;
                        track.Course=Mathf.Repeat(Mathf.Atan2(step.x,step.y)*Mathf.Rad2Deg,360);
                    }
                    track.Speed=keeper?worker.Speed:marine?swimmer.Speed:animal.Speed;
                    track.Age=0;
                }
                else
                {
                    // A moving target can take a little longer than one
                    // rotation to cross the beam. Never extrapolate its path.
                    if(!known) continue;
                    track.Age+=dt;
                    if(!Holding && track.Age>SweepSeconds*1.25f) continue;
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
