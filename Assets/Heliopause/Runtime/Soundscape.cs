using System;
using UnityEngine;
using Unity.Mathematics;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // The one voice of the place around the listener. Every layer states its reason to
    // be heard and the strongest has the word: the sea on a beach, the rain on the
    // helmet, one tree in a gust. Mostly there is none. Wind and thunder belong to
    // StormAudio.
    public sealed class Soundscape
    {
        public enum Layer
        {
            Canopy, Canopy2, Canopy3, Canopy4, Grass, Sand, Snow, Surf, Lapping, Helmet, Submerged, Rapids, Plunge
        }

        public const int Layers=(int)Layer.Plunge+1, Trees=4, Voices=2;

        // What a listener could justify hearing, in metres, metres per second
        // and fractions. Mix reads nothing else, so any place can be posed.
        public struct Surroundings
        {
            public float Exposure, Density, Helmet, Submerged, HullWater;
            // Water up the body of a wader, and over the ears.
            public float Wading, Fathoms;
            public float Wind, Rain, Height, Land;
            // The wind without its gusts, and how far this ground stands above the rest.
            public float Steady, Bare;
            public float Loose, Snow, Sward;
            public float Shore, Swell, Water, Rapids, Plunge;
            public float Cover, Crown;
            public Vector4 TreeRange, TreeHeight, TreeWind;
            // How far leaves and blades are stirred by a gust that passes now.
            public float Stir;
            public Vector4 TreeStir;
        }

        static float Rise(float from,float to,float v) => Mathf.Clamp01((v-from)/(to-from));
        static float Ease(float from,float to,float v) => Mathf.SmoothStep(0,1,Rise(from,to,v));

        // Every gain before the listener's own ambience setting. Recordings
        // share a loudness, so these numbers can be compared with each other.
        public static void Mix(in Surroundings s,float[] gain)
        {
            Array.Clear(gain,0,Layers);
            float air=Hearing.Level(s.Density)*(1-s.Submerged);
            float open=air*s.Exposure;
            // Ground detail belongs to someone standing on it. It is gone
            // before a climbing ship or a high camera could have heard it.
            float ground=open*(1-Ease(5,38,s.Height));
            float land=ground*s.Land;
            float rain=Mathf.Sqrt(Mathf.Clamp01(s.Rain));

            for(int i=0;i<Trees;i++)
            {
                float height=s.TreeHeight[i];
                if(height<=0) continue;
                // A crown is a wide source. It stops growing louder inside
                // about half its height and fades out by sixty metres.
                float near=Mathf.Min(1,(1.2f+.42f*height)/Mathf.Max(.1f,s.TreeRange[i]));
                float size=Mathf.Lerp(.55f,1,Rise(2,9,height));
                gain[(int)Layer.Canopy+i]=.20f*s.TreeStir[i]*open*size*near*(1-Ease(32,60,s.TreeRange[i]))*
                    Mathf.Pow(Rise(.8f,15,s.TreeWind[i]),.8f)*(1-.25f*rain);
            }
            gain[(int)Layer.Grass]=.060f*s.Stir*land*s.Sward*Mathf.Pow(Rise(1.2f,14,s.Wind),.85f)*(1-.4f*rain);
            // Grains leave the ground above a threshold and rain pins them.
            gain[(int)Layer.Sand]=.46f*land*s.Loose*Ease(15,26,s.Steady)*(1-Ease(0,.12f,s.Rain));
            gain[(int)Layer.Snow]=.20f*land*s.Snow*Ease(15,26,s.Steady)*(1-Ease(.02f,.25f,s.Rain));
            float sea=Mathf.Clamp01(s.Swell/.9f);
            gain[(int)Layer.Surf]=.85f*open*s.Water*sea*(1-Ease(35,120,s.Height))*
                (1-Ease(30,60,s.Shore))/(1+s.Shore/16);
            gain[(int)Layer.Rapids]=open*s.Rapids;
            gain[(int)Layer.Plunge]=open*s.Plunge;
            // Close water on stone, or against the skin of a floating hull.
            float brink=.30f*ground*(1-Ease(6,16,s.Shore))/(1+s.Shore/3);
            float hull=s.HullWater*(1-s.Submerged)*Mathf.Lerp(.13f,.24f*air,s.Exposure)*(.5f+.5f*sea);
            // It laps at the waist, then against the collar of the helmet.
            float chest=.34f*open*Ease(.25f,1.3f,s.Wading)*(.6f+.4f*sea);
            gain[(int)Layer.Lapping]=Mathf.Max(Mathf.Max(brink,hull),chest);

            gain[(int)Layer.Helmet]=.38f*open*s.Helmet*rain*(1-s.Cover)*(1-.45f*s.Crown);
            gain[(int)Layer.Submerged]=.55f*s.Submerged*s.Exposure*(1-.35f*Ease(2,20,s.Fathoms));
        }

        bool SwiftWalk => world==0 && game.Outside && !game.Exterior && game.ObservedHull==ShipType.Swift;
        static bool WalkingBed(int i) => i<Trees || i==(int)Layer.Grass || i==(int)Layer.Surf;
        readonly bool[] audible=new bool[Layers];

        // The strongest reason has the word, and keeps it until another is half as
        // strong again. The rest are silent.
        void Lead(float[] gain)
        {
            int best=0;
            for(int i=1;i<Layers;i++) if(gain[i]>gain[best]) best=i;
            if(lead<0 || gain[lead]<Faint || gain[best]>1.5f*gain[lead]) lead=best;
            // The foot of a fall and its running channel are one event.
            // Keep both bearings when water leads, within the same two voices.
            int partner=(Layer)lead switch
            {
                Layer.Rapids => (int)Layer.Plunge,
                Layer.Plunge => (int)Layer.Rapids,
                _ => -1
            };
            // Only crossfade slowly while the old source still exists. A lull,
            // bare ground, or a different event gets the ordinary quick release.
            bool walk=SwiftWalk && WalkingBed(lead);
            for(int i=0;i<Layers;i++)
            {
                audible[i]=walk && WalkingBed(i) && gain[i]>0;
                if(i!=lead && i!=partner) gain[i]=0;
            }
        }
        int lead=-1;

        sealed class Channel
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public int layer=-1;
            public float grip;
            public bool leaving;
        }

        readonly Expedition game;
        readonly FloraField flora;
        readonly GustBanks banks=new();
        readonly Channel[] channels=new Channel[Voices];
        // With audio disabled Unity accepts load requests but keeps the clips unloaded.
        readonly bool audioDisabled=Array.Exists(Environment.GetCommandLineArgs(),arg=>arg is "-disable-audio" or "-noaudio");
        readonly AudioClip[] clips=new AudioClip[Layers];
        readonly AudioClip[] ice=new AudioClip[3];
        readonly AudioSource spot, bubble, pump, drip;
        readonly Takes drips=new("Storm/Drip",3);
        float nextDrip=1;
        internal float Cave {get; private set;}
        internal float Hall {get; private set;}
        readonly AudioLowPassFilter pumpFilter;
        readonly AudioClip stroke, cough, pumpRelay, pumpStop;
        GroundPump previousPump;
        float pumpAge, pumpGap, nextCough;
        bool drawingAir, pumping;
        readonly AudioLowPassFilter spotFilter, bubbleFilter;
        int bubbleFrame=-1;
        float lastPhase;
        readonly float[] target=new float[Layers], level=new float[Layers];
        readonly Stand[] nearest=new Stand[Trees], nearby=new Stand[16], trees=new Stand[Trees];
        readonly System.Random random=new(8861);

        const int Bearings=16, Plots=5;
        readonly float[] drops=new float[Bearings];
        // The bank of air over each tree and, last, over the grass.
        readonly float[] pressed=new float[Trees+1];
        readonly uint[] rooted=new uint[Trees];
        float stirAge=Stirring, stirRest;
        int stirred;
        readonly (double east,double north,float open)[] shore=new (double,double,float)[Bearings];
        readonly (float snow,float loose)[] plots=new (float,float)[Plots];
        Surroundings here;
        Vector3 rapidsAt, plungeAt;
        float rapidsRange, plungeRange, rapidsNarrow, plungeNarrow;
        Vector3 surfAt, windward=Vector3.forward;
        float scan, lee=1, cover, spread, nextIce=90, iceGain;
        int plot, bearing, world=-1;
        double lastEast, lastNorth;
        bool playing;

        public ref readonly Surroundings Here => ref here;
        public float Level(Layer layer) => level[(int)layer];
        internal float HelmetRain
        {
            get
            {
                foreach(var channel in channels)
                    if(channel.layer==(int)Layer.Helmet) return channel.source.volume;
                return 0;
            }
        }
        public int Playing { get; private set; }
        // How much of the wind is sand or snow streaming past.
        internal float Drift => Mathf.Clamp01(6*Mathf.Max(level[(int)Layer.Sand],level[(int)Layer.Snow]));
        // Wind over the listener once a hull or a rock face is upwind of them.
        public float Lee => lee;
        // How much of the open sky reaches the listener past the earth overhead.
        public float Sky { get; private set; }=1;
        public Vector3 Shoreline => surfAt;
        // The transfer every other outdoor voice shares.
        // Water between the ear and the air keeps all but the lowest of it.
        public float Cutoff(float metres) =>
            Mathf.Lerp(Hearing.Cutoff(metres,here.Density,here.Helmet)*(1-.55f*(game.weather.Snow?.Hush ?? 0)),420,here.Submerged);

        internal Soundscape(Expedition owner)
        {
            game=owner;
            flora=owner.weather.GetComponent<FloraField>();
            (AudioSource,AudioLowPassFilter) Voice(string name,bool loop)
            {
                var child=new GameObject(name);
                child.transform.SetParent(owner.weather.transform,false);
                var source=child.AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.volume=0;
                source.loop=loop;
                source.dopplerLevel=0;
                // Mix already accounts for distance. Unity only pans.
                source.rolloffMode=AudioRolloffMode.Linear;
                source.minDistance=4000;
                source.maxDistance=4001;
                return (source,child.AddComponent<AudioLowPassFilter>());
            }
            for(int i=0;i<channels.Length;i++)
            {
                channels[i]=new Channel();
                (channels[i].source,channels[i].filter)=Voice("Surroundings",true);
            }
            (spot,spotFilter)=Voice("Distant ice",false);
            spot.spatialBlend=1;
            (drip,_)=Voice("Cave drip",false);
            drip.spatialBlend=1;
            (bubble,bubbleFilter)=Voice("Oil seep",false);
            bubble.spatialBlend=1;
            bubble.clip=Load("Seep");
            (pump,pumpFilter)=Voice("Field pump",false);
            pump.spatialBlend=1;
            stroke=Load("PumpStroke");
            cough=Load("PumpDry");
            pumpRelay=Resources.Load<AudioClip>("Ship/Relay2");
            pumpStop=Load("TripodPlug");
        }

        static AudioClip Load(string name) => Resources.Load<AudioClip>("Outdoors/"+name);

        // Tidewillow curtains, copper scales, waxy paddles and needles do not
        // sound alike. Each world has one tree and one kind of ground cover.
        void Settle()
        {
            Stop();
            world=World;
            var tree=Load(world switch {0=>"CanopyFrond",1=>"CanopyScale",2=>"CanopyBlade",_=>"CanopyNeedle"});
            for(int i=0;i<Trees;i++) clips[(int)Layer.Canopy+i]=tree;
            clips[(int)Layer.Grass]=Load(Biome(world)==1?"Reed":"Sedge");
            clips[(int)Layer.Sand]=Load("Sand");
            clips[(int)Layer.Snow]=Load("Snow");
            clips[(int)Layer.Surf]=Load("Surf");
            clips[(int)Layer.Lapping]=Load("Lapping");
            clips[(int)Layer.Rapids]=Resources.Load<AudioClip>("Freshwater/Rapids");
            clips[(int)Layer.Plunge]=Resources.Load<AudioClip>("Freshwater/Plunge");
            clips[(int)Layer.Helmet]=Load("RainHelmet");
            clips[(int)Layer.Submerged]=Load("Submerged");
            for(int i=0;i<ice.Length;i++) ice[i]=Load("Ice"+(i+1));
        }

        // Count voice slots, including shared canopy clips. Failed and refused
        // requests release the loading screen but cannot play.
        internal (int ready,int all,int failed,int refused,int loading,bool disabled) Loaded
        {
            get
            {
                if(audioDisabled) return (0,0,0,0,0,true);
                int loaded=0, all=0, failed=0, refused=0, loading=0;
                foreach(var group in new[]{clips,ice})
                foreach(var clip in group)
                {
                    if(!clip) continue;
                    all++;
                    if(clip.loadState==AudioDataLoadState.Unloaded && !clip.LoadAudioData()) refused++;
                    else switch(clip.loadState)
                    {
                        case AudioDataLoadState.Loaded: loaded++; break;
                        case AudioDataLoadState.Failed: failed++; break;
                        case AudioDataLoadState.Loading: loading++; break;
                    }
                }
                return (loaded+failed+refused,all,failed,refused,loading,false);
            }
        }

        public void Stop()
        {
            if(!playing) return;
            playing=false;
            foreach(var channel in channels) Release(channel);
            if(spot) { spot.volume=0; spot.Stop(); }
            if(bubble) bubble.Stop();
            if(drip) drip.Stop();
            StopPump();
            bubbleFrame=-1;
            Array.Clear(level,0,Layers);
            Array.Clear(target,0,Layers);
            Array.Clear(audible,0,Layers);
            Array.Clear(trees,0,Trees);
            here=default;
            world=lead=-1;
            scan=0;
            lee=Sky=1;
            stirAge=Stirring;
            Playing=0;
        }

        static void Release(Channel channel)
        {
            channel.layer=-1;
            channel.grip=0;
            channel.leaving=false;
            // Weather owns the emitters and can unload first.
            if(!channel.source) return;
            channel.source.volume=0;
            channel.source.Stop();
        }

        static float Floor(double east,double north) =>
            TryFloor(east,north,out float y) ? y : ChartHeight(east,north);

        void Survey(int i,double east,double north)
        {
            float angle=i*Mathf.PI*.5f+.4f;
            const float stride=5;
            double x=i==0?east:east+stride*Mathf.Cos(angle), z=i==0?north:north+stride*Mathf.Sin(angle);
            float y=Floor(x,z), right=Floor(x+3,z), front=Floor(x,z+3);
            var normal=new Vector3(y-right,3,y-front).normalized;
            var ground=Habitat.Sample(x,z,y,normal);
            bool outcrop=OverlapsRock(x,z,2.6f);
            float rock=Mathf.Max(ground.Rock,outcrop?.8f:0);
            // Little of it lies on a bare face, but it still blows across.
            float snow=Mathf.Max(Hearing.Snow(ground),Mathf.Min(1,game.weather.Snow?.On(x,z,y,normal,ground.Rock,ground.Region.Woodland*ground.Grass).depth ?? 0))*(1-.45f*rock);
            float loose=world==1 ? (1-.62f*ground.Rock)*(1-ground.Grass)*(1-Ease(.42f,.68f,ground.Moisture))*(1-snow) : 0;
            plots[i]=(snow,loose);
        }

        // Walk outwards until dry land meets water, or the reverse offshore.
        void Coast(int i,double east,double north,bool wet)
        {
            float angle=i*2*Mathf.PI/Bearings;
            float x=Mathf.Cos(angle), z=Mathf.Sin(angle);
            bool Wet(float r) => Floor(east+x*r,north+z*r)<-OpenOcean.Draft;
            float last=0;
            shore[i]=default;
            for(float r=2.5f;r<175;r=r*1.38f+1)
            {
                if(Wet(r)==wet) { last=r; continue; }
                for(int k=0;k<4;k++)
                {
                    float middle=.5f*(last+r);
                    if(Wet(middle)==wet) last=middle;
                    else r=middle;
                }
                // Only depth beyond the brink can raise a breaking wave. A
                // pool on the shelf laps but has no surf.
                float beyond=wet?r-14:r+14;
                float depth=-OpenOcean.Draft-Floor(east+x*beyond,north+z*beyond);
                shore[i]=(east+x*r,north+z*r,.02f+Mathf.Clamp01(depth/1.4f));
                return;
            }
        }

        void Sense(Vector3 ear,Quaternion turn,Quaternion inverse,float dt)
        {
            var eye=turn*ear;
            double east=game.Latitude*Radius+eye.x, north=game.SurfaceAngle*Radius+eye.z;
            float height=game.Local.Position.y+eye.y;
            float floor=Floor(east,north);
            float standing=OceanWorld.Waterline(east,north);
            float surface=standing-OpenOcean.Draft;
            bool wet=floor<surface && !OceanWorld.DryPit(east,north);
            // Coast compares every probe to sea level. A river bed above
            // sea level must not look like a beach in every direction.
            bool atSea=wet && floor<-OpenOcean.Draft;
            bool jumped=Math.Abs(east-lastEast)+Math.Abs(north-lastNorth)>25;
            for(int i=0;i<(jumped?Plots:1);i++) Survey(plot=(plot+1)%Plots,east,north);
            for(int i=0;i<(jumped?Bearings:1);i++) Coast(bearing=(bearing+1)%Bearings,east,north,atSea);
            // A summit or a ridge has lower ground around it. A slope has as much above.
            for(int i=0;i<(jumped?Bearings:1);i++)
            {
                int way=(bearing+i)%Bearings;
                float angle=way*2*Mathf.PI/Bearings, x=Mathf.Cos(angle), z=Mathf.Sin(angle);
                float Drop(float r) => floor-Mathf.Max(Floor(east+x*r,north+z*r),-OpenOcean.Draft);
                drops[way]=.5f*(Drop(90)+Drop(240));
            }
            float drop=0;
            foreach(float d in drops) drop+=d/Bearings;
            lastEast=east;
            lastNorth=north;

            var air=game.weather.LocalAir;
            here.Density=air.Density;
            here.Rain=air.Rain;
            bool walking=game.Outside && !game.Exterior;
            // Earth overhead shuts the weather out as well as a hull does.
            Sky=walking?Mathf.Lerp(.05f,1,GroundLedger.Sky(east,height,north)):1;
            here.Exposure=game.weather.StormSound.Exposure*Sky;
            here.Land=wet?0:1;
            here.Height=Mathf.Max(0,height-Mathf.Max(floor,surface));
            here.Bare=Ease(10,38,drop)*(1-Ease(5,38,here.Height));
            // On foot a passing crest can cover the dome for a moment.
            here.Submerged=walking ? Rise(-.03f,.08f,game.Waters.Eye) : wet && height<surface ? 1 : 0;
            here.Wading=walking ? game.Waters.Depth(game.transform.position) : 0;
            here.Fathoms=Mathf.Max(0,surface-height);
            here.HullWater=game.Afloat ? game.Passage.Gain/(1+.0025f*ear.sqrMagnitude) : 0;
            here.Snow=here.Loose=0;
            foreach(var p in plots)
            {
                here.Snow+=p.snow/Plots;
                here.Loose+=p.loose/Plots;
            }

            // The hull, a boulder or a cliff upwind leaves still air behind
            // it. A trunk is too thin to shelter anyone.
            var flow=air.SurfaceWind;
            float speed=flow.magnitude;
            float shelter=0, roof=0;
            if(walking)
            {
                if(speed>.5f && Physics.Raycast(ear,inverse*(flow/-speed),out var hit,15,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !hit.collider.TryGetComponent<FloraTrunk>(out _))
                    shelter=.66f*(1-hit.distance/15);
                if(Physics.Raycast(ear,inverse*Vector3.up,out hit,14,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) && !hit.collider.TryGetComponent<FloraTrunk>(out _)) roof=1;
            }
            float ease=1-Mathf.Exp(-dt/.7f);
            lee=Mathf.Lerp(lee,1-shelter,jumped?1:ease);
            cover=Mathf.Lerp(cover,roof,jumped?1:ease);
            here.Cover=cover;
            here.Wind=speed*lee*(1+.7f*banks.At(east,north,air.Drift));
            here.Steady=game.weather.StormSound.Settled*lee;
            windward=speed>.1f ? inverse*(flow/-speed) : windward;

            here.Sward=here.Land>0 && here.Height<14 ? flora.Sward(ear) : 0;
            Crowns(ear,air,speed);
            Stir(banks.At(east,north,air.Drift),air,dt);
            Waterline(ear,inverse,east,north,height,air);
            if(standing>0) here.Swell=0;
            game.weather.Islands.ListenRiver(east,north,height,out var run,out var fall);
            here.Rapids=run.gain;
            here.Plunge=fall.gain;
            // Keep the last bearing through the fade at the edge of earshot.
            if(run.gain>0) (rapidsAt,rapidsRange,rapidsNarrow)=(ear+inverse*run.offset,run.range,run.narrow);
            if(fall.gain>0) (plungeAt,plungeRange,plungeNarrow)=(ear+inverse*fall.offset,fall.range,fall.narrow);
        }

        // Only the nearest four can join. On a walk keep looking for a
        // sounding crown behind them so a closer trunk cannot cut it off.
        // Listen still excludes felled trees and cleared ground.
        void Crowns(Vector3 ear,Squall air,float speed)
        {
            var found=SwiftWalk ? nearby : nearest;
            int count=here.Height<70 ? flora.Listen(ear,62,found) : 0;
            int candidates=Math.Min(Trees,count);
            for(int i=0;i<Trees;i++)
            {
                int limit=level[i]>=Faint ? count : candidates;
                int match=limit;
                if(trees[i].Height>0)
                    for(match=0;match<limit && found[match].Site!=trees[i].Site;) match++;
                if(match<limit) (trees[i],found[match].Height)=(found[match],0);
                else trees[i].Height=0;
            }
            here.Crown=0;
            for(int i=0;i<Trees;i++)
            {
                if(trees[i].Height==0 && level[(int)Layer.Canopy+i]<Faint)
                    for(int k=0;k<candidates;k++)
                    {
                        if(found[k].Height==0) continue;
                        (trees[i],found[k].Height)=(found[k],0);
                        break;
                    }
                ref readonly var tree=ref trees[i];
                here.TreeHeight[i]=tree.Height;
                here.TreeRange[i]=tree.Range;
                here.TreeWind[i]=speed*(1+1.15f*banks.At(tree.East,tree.North,air.Drift));
                if(tree.Height==0) continue;
                var overhead=tree.Crown-ear;
                float across=new Vector2(overhead.x,overhead.z).magnitude;
                here.Crown=Mathf.Max(here.Crown,1-Ease(.2f*tree.Height,.6f*tree.Height+1.5f,across));
            }
        }

        // The front of a passing gust stirs one crown, or the grass, for a moment.
        // Leave space between these accents.
        const float Stirring=2.2f, Front=.08f;
        void Stir(float pressure,Squall air,float dt)
        {
            stirAge+=dt;
            stirRest-=dt;
            int reached=-1;
            float nearest=float.PositiveInfinity;
            for(int i=0;i<=Trees;i++)
            {
                bool grass=i==Trees;
                if(!grass && trees[i].Height==0) { rooted[i]=0; continue; }
                float now=grass ? pressure : banks.At(trees[i].East,trees[i].North,air.Drift);
                float wind=grass ? here.Wind : here.TreeWind[i], range=grass ? 6 : trees[i].Range;
                bool front=pressed[i]<Front && now>=Front && wind>2 && (grass ? here.Sward>.05f : rooted[i]==trees[i].Site);
                pressed[i]=now;
                if(!grass) rooted[i]=trees[i].Site;
                if(!front || range>=nearest) continue;
                nearest=range;
                reached=i;
            }
            if(reached>=0 && stirRest<=0)
            {
                stirred=reached;
                stirAge=0;
                stirRest=25+35*(float)random.NextDouble();
            }
            // Nothing of it comes through a wall.
            float x=stirAge/Stirring;
            float strength=x>=1 ? 0 : Ease(0,.3f,x)*(1-Ease(.3f,1,x))*Ease(.15f,.5f,here.Exposure);
            here.Stir=stirred==Trees ? strength : 0;
            here.TreeStir=default;
            if(stirred<Trees) here.TreeStir[stirred]=strength;

            // On foot on Vesper, follow the visible bend between gust fronts.
            // Only nearby plants rustle, falling silent in the lee or a lull.
            if(world!=0 || !game.Outside || game.Exterior) return;
            float outside=Ease(.15f,.5f,here.Exposure);
            // Wind already follows the bank. A weaker bend still moves the
            // blades (Flora.shader), but a deep trough or shelter silences them.
            bool walk=SwiftWalk;
            float Rustle(float wind,float bank)
            {
                float bend=walk ? Ease(-.5f,-.4f,bank)*Mathf.Lerp(.3f,1,Ease(-.4f,.25f,bank)) : Ease(-.3f,.25f,bank);
                return outside*Ease(2,5,wind)*bend;
            }
            here.Stir=Mathf.Max(here.Stir,.65f*Rustle(here.Wind,pressure));
            for(int i=0;i<Trees;i++)
            {
                if(trees[i].Height<=0) continue;
                float close=1-Ease(8,20,trees[i].Range);
                here.TreeStir[i]=Mathf.Max(here.TreeStir[i],.45f*close*Rustle(here.TreeWind[i],pressed[i]));
            }
        }

        // Surf comes from the side the water is on. In a cove it surrounds the
        // listener, on a straight beach it is a line to one side.
        void Waterline(Vector3 ear,Quaternion inverse,double east,double north,float height,Squall air)
        {
            float total=0, open=0, nearest=400;
            var pull=Vector3.zero;
            foreach(var brink in shore)
            {
                if(brink.open<=0) continue;
                var way=new Vector3((float)(brink.east-east),0,(float)(brink.north-north));
                float metres=way.magnitude, weight=1/((metres+2)*(metres+2));
                nearest=Mathf.Min(nearest,metres);
                total+=weight;
                open+=weight*brink.open;
                pull+=way*(weight/Mathf.Max(.1f,metres));
            }
            here.Shore=nearest;
            here.Water=total>0 ? open/total : 0;
            here.Swell=Swell(world,air.Storm)*(.55f+.6f*Mathf.Clamp01(air.SurfaceWind.magnitude/18));
            float bearing=total>0 ? pull.magnitude/total : 0;
            spread=Mathf.Lerp(200,50,bearing);
            if(bearing>.02f) surfAt=ear+inverse*(pull.normalized*Mathf.Min(nearest,80)+Vector3.down*(height+OpenOcean.Draft));
        }

        // Below this a layer has nothing left to give and returns its voice.
        const float Faint=.004f;

        static float Settling(int layer) => layer switch
        {
            >=(int)Layer.Canopy and <=(int)Layer.Grass => .30f,
            (int)Layer.Submerged => .12f,
            _ => .45f
        };

        // Use only the ground already cut for this flight. The sky probe alone
        // mistakes the fallen roof for a return to the meadow.
        void Tube(float dt)
        {
            var storm=game.weather.StormSound;
            storm.Cave=Cave=Hall=storm.Hole=0;
            if(World!=0 || !game.Outside || game.Exterior || game.InOrbit || game.Route.Active || game.Lost) return;
            var ear=game.eyes.transform.position;
            var eye=game.Rotation*ear;
            double east=game.Latitude*Radius+eye.x, north=game.SurfaceAngle*Radius+eye.z;
            if(!GroundLedger.TryField(east,north,out var field) || !field.tube.active) return;
            ref var tube=ref field.tube;
            var p=tube.Local(east,game.Local.Position.y+eye.y,north);
            if(tube.Smooth(p)>LavaTube.Rough) return;
            float depth=math.length(p.xz);
            var axis=tube.rings[1].at.xz-tube.rings[0].at.xz;
            if(math.dot(p.xz,axis)<0) return;
            int centre=tube.rings.Length-3;
            storm.Cave=Cave=Ease(0,10,depth)*(1-Ease(tube.hole.y-1,tube.hole.y+1,p.y));
            Hall=1-Ease(5,11,math.distance(p.xz,tube.rings[centre].at.xz));
            float opening=1-Ease(tube.shaft-1,tube.shaft+3,math.distance(p.xz,tube.hole.xz));
            storm.Hole=Cave*opening;
            storm.HolePan=Vector3.Dot(game.Rotation*game.eyes.transform.right,math.normalizesafe(tube.hole-p));

            // Two wet seams on opposite sides of the walk, below the boot level
            // in the mix. Let each drop finish before choosing the next seam.
            if(Cave<=0 || game.Paused || Ambience<=0 || game.weather.LocalAir.Density<=0) return;
            if((nextDrip-=dt)>0 || drip.isPlaying) return;
            int i=Hall>.5f ? centre-1 : centre/2;
            var ring=tube.rings[i];
            var way=math.normalize(tube.rings[i+1].at.xz-tube.rings[i-1].at.xz);
            var at=ring.at;
            at.xz+=new float2(way.y,-way.x)*ring.half*(i==centre-1 ? -.62f : .62f);
            float range=math.distance(at,p);
            if(range>8) return;
            nextDrip=2.6f+5*(float)random.NextDouble();
            drip.transform.position=ear+Quaternion.Inverse(game.Rotation)*(Vector3)(at-p);
            drip.volume=.48f*Ambience*Cave*Hearing.Level(game.weather.LocalAir.Density)*(1-Ease(5,8,range))/Mathf.Max(1,range/2);
            drip.clip=drips.Next();
            if(drip.clip) drip.Play();
        }

        public void Tick(float dt)
        {
            if(dt<=0 || AudioListener.pause) { StopPump(); bubbleFrame=-1; return; }
            Tube(dt);
            var air=game.weather.LocalAir;
            if(game.InOrbit || game.Route.Active || game.AtTitle || game.Lost || air.Density<=0 ||
                game.Settings.nature<=0 || game.Settings.volume<=0)
            {
                Stop();
                return;
            }
            if(world!=World) Settle();
            playing=true;
            var ear=game.eyes.transform.position;
            // The glass can come off between terrain scans. Release the taps
            // quickly enough that they do not follow the pilot into clothes.
            here.Helmet=Hearing.Helmet(game);
            if(here.Helmet==0) target[(int)Layer.Helmet]=0;
            if((scan-=dt)<=0)
            {
                scan=.12f;
                // Nothing on the ground carries to a ship this high.
                if(game.Local.Position.y-Shoulder(game.Latitude*Radius,game.SurfaceAngle*Radius)>LocalRange-140)
                {
                    here=default;
                    Array.Clear(target,0,Layers);
                    Array.Clear(audible,0,Layers);
                }
                else
                {
                    Sense(ear,game.Rotation,Quaternion.Inverse(game.Rotation),.12f);
                    Mix(here,target);
                    Lead(target);
                }
            }
            float step=Mathf.Pow(10,2.95f*dt/20);
            for(int i=0;i<Layers;i++)
            {
                float old=level[i];
                float settling=i==(int)Layer.Helmet && here.Helmet==0 ? .025f : Settling(i);
                float next=old+(target[i]-old)*(1-Mathf.Exp(-dt/settling));
                if(audible[i])
                {
                    // Let the sine fade bring a new voice just to Faint.
                    // Only then climb in dB, even if it waited for a channel.
                    bool ready=false;
                    foreach(var channel in channels)
                        if(channel.layer==i && channel.grip>=1) ready=true;
                    if(target[i]>=Faint) next=Mathf.Max(next,Faint);
                    next=Mathf.Clamp(next,old/step,Mathf.Max(Faint,ready?old*step:old));
                }
                level[i]=next;
            }
            Voice(ear,dt);
            Ice(ear,dt);
            if(game.Paused) { StopPump(); bubbleFrame=-1; }
            else
            {
                Bubble(ear);
                FieldPump(ear,dt);
            }
        }

        // There are more reasons to make a sound than voices to spend on it.
        // The loudest layers hold the channels and every change crossfades.
        void Voice(Vector3 ear,float dt)
        {
            for(int i=0;i<Layers;i++)
            {
                if(level[i]<(audible[i]?Faint:Faint*1.5f) || !clips[i]) continue;
                Channel free=null, quietest=null;
                bool held=false, turning=false;
                foreach(var channel in channels)
                {
                    if(channel.layer==i) { held=true; break; }
                    if(channel.layer<0) free??=channel;
                    else if(channel.leaving) turning=true;
                    else if(quietest==null || level[channel.layer]<level[quietest.layer]) quietest=channel;
                }
                if(held) continue;
                if(free==null)
                {
                    if(!turning && level[i]>1.5f*level[quietest.layer]) quietest.leaving=true;
                    continue;
                }
                var clip=clips[i];
                if(clip.loadState==AudioDataLoadState.Unloaded) clip.LoadAudioData();
                if(clip.loadState!=AudioDataLoadState.Loaded) continue;
                free.layer=i;
                free.source.clip=clip;
                free.source.timeSamples=random.Next(clip.samples);
                free.source.Play();
            }
            Playing=0;
            float ambience=Ambience*(1-Cave);
            foreach(var channel in channels)
            {
                int i=channel.layer;
                if(i<0) continue;
                if(level[i]<Faint) channel.leaving=true;
                else if(audible[i] && target[i]>=Faint) channel.leaving=false;
                channel.grip=Mathf.MoveTowards(channel.grip,channel.leaving?0:1,dt/.9f);
                if(channel.leaving && channel.grip==0) { Release(channel); continue; }
                Playing++;
                var source=channel.source;
                float bed=(Layer)i==Layer.Helmet ? StormAudio.Bed*game.weather.StormSound.RainGain : 1;
                source.volume=ambience*bed*level[i]*Mathf.Sin(channel.grip*Mathf.PI*.5f);
                Place(channel,(Layer)i,ear);
            }
        }

        void Place(Channel channel,Layer layer,Vector3 ear)
        {
            var source=channel.source;
            float metres=1.5f, blend=0, pitch=1, wide=0;
            switch(layer)
            {
                case Layer.Canopy: case Layer.Canopy2: case Layer.Canopy3: case Layer.Canopy4:
                    ref readonly var tree=ref trees[(int)layer-(int)Layer.Canopy];
                    source.transform.position=tree.Crown;
                    metres=tree.Range;
                    blend=1;
                    wide=Mathf.Lerp(140,25,metres/30);
                    // A taller crown moves larger, slower limbs.
                    pitch=Mathf.Clamp(1.10f-.012f*tree.Height,.86f,1.08f);
                    break;
                case Layer.Rapids: case Layer.Plunge:
                    source.transform.position=layer==Layer.Rapids ? rapidsAt : plungeAt;
                    metres=layer==Layer.Rapids ? rapidsRange : plungeRange;
                    blend=1;
                    pitch+=.12f*(layer==Layer.Rapids ? rapidsNarrow : plungeNarrow);
                    wide=Mathf.Lerp(125,35,metres/35);
                    break;
                case Layer.Surf:
                    source.transform.position=surfAt;
                    metres=here.Shore;
                    blend=1;
                    wide=spread;
                    break;
                case Layer.Lapping:
                    bool hull=here.HullWater>0 || here.Wading>.6f;
                    source.transform.position=hull ? ear+Vector3.down*2 : surfAt;
                    blend=hull?.4f:.85f;
                    wide=100;
                    break;
            }
            // No two passes through a loop may line up.
            pitch*=1+.05f*(Noise(new Vector3(Time.time*.09f,(int)layer*7.31f,3))-.5f);
            source.pitch=pitch;
            source.spatialBlend=blend;
            source.spread=wide;
            source.panStereo=blend>0 ? 0 : .22f*Vector3.Dot(game.eyes.transform.right,windward);
            channel.filter.cutoffFrequency=layer switch
            {
                Layer.Helmet => 17000,
                // The deeper, the less of the surface is left in it.
                Layer.Submerged => Mathf.Lerp(2600,700,Rise(0,14,here.Fathoms)),
                _ => Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(Cutoff(metres),here.Exposure))
            };
        }

        float Ambience => game.Settings.nature*(game.sounds ? game.sounds.Others*game.sounds.Yield : 1);

        void StopPump()
        {
            if(!previousPump.Set) return;
            if(pump) pump.Stop();
            previousPump=default;
            drawingAir=pumping=false;
            pumpAge=pumpGap=nextCough=0;
        }

        void FieldPump(Vector3 ear,float dt)
        {
            ref var kit=ref game.Drill.Portable;
            if(!kit.Plugged || !kit.Laid || !kit.Site.Locate(game,out var pose))
            {
                StopPump();
                return;
            }

            // Keep the baseline so the first paid stroke after a power cut counts.
            if(game.Drill.PumpStatus is "No ship power" or "No open hole to the oil")
            {
                if(pumping || drawingAir) StopPump();
                previousPump=kit;
                return;
            }

            // A crew snapshot establishes the fill level. Even a large later
            // increase means one stroke here, never a queue of missed strokes.
            bool dry=game.Drill.Shake;
            if(!previousPump.Site.Same(kit.Site) || previousPump.Intake!=kit.Intake ||
                previousPump.Bed.Key!=kit.Bed.Key || drawingAir!=dry)
            {
                StopPump();
                drawingAir=dry;
            }
            bool draw=previousPump.Set && kit.Grams>previousPump.Grams;
            // Inspect reports a receding seep on the step AFTER the last paid
            // draw. Unlike a shaking hose this earns just one last gulp.
            bool full=draw && kit.Grams==GroundPump.Capacity;
            bool empty=pumping && !draw && game.Drill.PumpStatus=="No oil at hose";
            bool start=draw && !pumping && !full;
            previousPump=kit;
            pumpGap+=dt;
            if(dry)
            {
                nextCough-=dt;
                if(nextCough>0) return;
                nextCough=.54f+.78f*(float)random.NextDouble();
            }
            else
            {
                if(!draw && !empty) return;
                pumping=!full && !empty;
            }
            bool reset=!dry && (start || full || empty || pumpGap>GroundPump.Step*1.5f);
            pumpAge=reset?0:pumpAge+pumpGap;
            pumpGap=0;

            bool air=dry || empty;
            var at=pose.position+pose.rotation*(air?kit.Intake:Vector3.up*.18f);
            float metres=Vector3.Distance(ear,at);
            float gain=Ambience*Hearing.Level(here.Density)*here.Exposure*(1-here.Submerged)*
                2/Mathf.Max(2,metres)*(1-Ease(10,22,metres));
            var clip=full?pumpStop:air?cough:stroke;
            if(!clip || gain<Faint) return;
            pump.transform.position=at;
            pump.clip=clip;
            pump.pitch=full?1:air?.86f+.28f*(float)random.NextDouble():.97f+.06f*(float)random.NextDouble();
            const float first=.55f;
            float level=full?1:air?.34f:start?first:.38f;
            pump.volume=gain*level*Mathf.Lerp(1,.45f,Ease(.6f,2.5f,pumpAge));
            pumpFilter.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(Cutoff(metres),here.Exposure));
            pump.Play();
            // Strike inherits the first stroke's volume. Match the furnace relay.
            if(start && pumpRelay) pump.Strike(pumpRelay,VesselAudio.Answer/first);
        }

        void Bubble(Vector3 ear)
        {
            // SeepFilm starts the collapse at .68. Only adjacent live frames
            // can witness it, so a pause or a new listener cannot replay it.
            float phase=Mathf.Repeat(Time.time*.21f,1);
            bool collapse=bubbleFrame==Time.frameCount-1 && lastPhase<.68f && phase>=.68f;
            lastPhase=phase;
            bubbleFrame=Time.frameCount;
            if(!collapse || !game.Outside || !Inventory.OnFoot(game) || game.Cutter.FillingOil || !bubble.clip) return;

            var seep=Shader.GetGlobalVector("_OilSeep");
            var vent=new Vector2(.72f,-.53f);
            if(seep.w==0 || seep.z<=Drilling.Film(vent)) return;
            var well=game.Drill.Own;
            if(well.Phase==Pump.Drawing && well.Bed.Key==game.Drill.Finder.First.Key) return;

            var rotation=game.Rotation;
            var at=rotation*ear;
            var column=new Vector3(seep.x+vent.x,at.y,seep.y+vent.y);
            if((column-at).sqrMagnitude>=36) return;
            var inverse=Quaternion.Inverse(rotation);
            // Look past the pilot or equipment standing over the vent.
            RaycastHit hit=default;
            foreach(var candidate in Physics.RaycastAll(inverse*(column+Vector3.up*6),inverse*Vector3.down,
                12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(GroundBed.Terrain(candidate.collider) && (!hit.collider || candidate.distance<hit.distance))
                    hit=candidate;
            if(!hit.collider || hit.collider.name=="Fractured basalt" || (rotation*hit.normal).y<=.78f) return;

            float metres=Vector3.Distance(ear,hit.point);
            float gain=Ambience*Hearing.Level(here.Density)*here.Exposure*(1-here.Submerged)*
                2/Mathf.Max(2,metres)*(1-Ease(2,6,metres));
            if(gain<Faint) return;
            bubble.transform.position=hit.point;
            bubble.volume=gain;
            bubble.pitch=.89f+.22f*(float)random.NextDouble();
            bubbleFilter.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(Cutoff(metres),here.Exposure));
            bubble.Play();
        }

        // Sheet ice on Rime gives way once in a while, a long way off.
        void Ice(Vector3 ear,float dt)
        {
            bool frozen=world==3 && here.Snow>.35f && here.Height<40 && here.Submerged==0 && (!game.sounds || game.sounds.Others>=1);
            if(frozen && !spot.isPlaying && (nextIce-=dt)<=0)
            {
                nextIce=240+300*(float)random.NextDouble();
                float bearing=2*Mathf.PI*(float)random.NextDouble();
                iceGain=.16f+.14f*(float)random.NextDouble();
                spot.transform.position=ear+new Vector3(Mathf.Cos(bearing),0,Mathf.Sin(bearing))*200;
                spot.clip=ice[random.Next(ice.Length)];
                spot.pitch=.86f+.24f*(float)random.NextDouble();
                if(spot.clip) spot.Play();
            }
            if(!spot.isPlaying) return;
            spot.volume=game.Settings.nature*iceGain*Hearing.Level(here.Density)*here.Exposure*(1-here.Submerged);
            spotFilter.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(Cutoff(420),here.Exposure));
        }
    }
}
