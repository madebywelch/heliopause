using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using Layer=Heliopause.Soundscape.Layer;
using Object=UnityEngine.Object;
using Mood=Heliopause.MusicDirector.Mood;

namespace Heliopause
{
    // What can be heard, where and why. Posed places test the mix by itself.
    // The tour then stands a listener in real terrain on all four worlds and
    // prints each layer's gain. Copied into the isolated project by
    // Look/render.sh and started by the "sound" view.
    public static class SoundChecks
    {
        const float Step=1f/30;
        const float Silent=.005f;

        static void Check(bool valid,string what)
        {
            if(!valid) throw new InvalidOperationException("Sound: "+what);
            Debug.Log("LOOK sound ok "+what);
        }

        public static IEnumerator Run(Expedition game)
        {
            Clips();
            Posed();
            Air();
            Homes();
            Score();
            yield return Tour(game);
            Debug.Log("LOOK sound PASS");
        }

        // ---- the recordings ----

        [Serializable] sealed class Entry { public string file, prompt; public float seconds, peakDb; public bool loop; public int channels, variants; }
        [Serializable] sealed class Manifest { public Entry[] clips; }

        static void Clips()
        {
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE");
            string json=File.ReadAllText(Path.Combine(root,"Tools/Audio/clips/outdoors.json"));
            var entries=JsonUtility.FromJson<Manifest>("{\"clips\":"+json+"}").clips;
            int files=0;
            foreach(var entry in entries)
            for(int take=1;take<=entry.variants;take++)
            {
                string name=entry.file.Substring("Resources/".Length).Replace(".wav",entry.variants>1?take.ToString():"");
                var clip=Resources.Load<AudioClip>(name);
                if(!clip || clip.samples==0 || entry.loop && (clip.length<12 || clip.channels!=entry.channels))
                    throw new InvalidOperationException($"Missing or unusable recording {name}");
                if(entry.seconds>22 || entry.prompt.Length>450) throw new InvalidOperationException($"{name} asks too much of one take");
                files++;
            }
            Check(files>150,$"{files} recordings in {entries.Length} entries load");
        }

        // ---- posed places ----

        static readonly float[] mix=new float[Soundscape.Layers];
        static float At(Layer layer) => mix[(int)layer];
        static float Canopy => Mathf.Max(Mathf.Max(At(Layer.Canopy),At(Layer.Canopy2)),Mathf.Max(At(Layer.Canopy3),At(Layer.Canopy4)));

        static Soundscape.Surroundings Heath(float wind) => new() {
            Exposure=1, Density=1, Helmet=1, Land=1, Wind=wind, Soil=.7f, Sward=.8f, Shore=400, Height=1.7f
        };
        static Soundscape.Surroundings Basalt(float wind) => new() {
            Exposure=1, Density=1, Helmet=1, Land=1, Wind=wind, Rock=1, Edge=.8f, Shore=400, Height=1.7f
        };

        static void Posed()
        {
            float[] Pose(Soundscape.Surroundings s) { Soundscape.Mix(s,mix); return mix; }
            float Sum() { float total=0; foreach(float g in mix) total+=g; return total; }

            Pose(Basalt(8));
            Check(Canopy==0 && At(Layer.Grass)==0 && At(Layer.Sand)==0 && At(Layer.Snow)==0 && At(Layer.Surf)==0 && At(Layer.Rock)>.1f,
                "bare rock has wind over stone and no leaf, blade, grain or wave");
            float breeze=At(Layer.Rock);
            Check(At(Layer.Whistle)==0,"a breeze does not whistle over an edge");
            Pose(Basalt(20));
            Check(At(Layer.Whistle)>.12f && At(Layer.Rock)>breeze*1.5f,"a gale does");
            Pose(Heath(0));
            Check(Sum()==0,"still air over a dry meadow is silence");

            var tree=Heath(6);
            tree.TreeHeight=new(7,0,0,0);
            tree.TreeRange=new(5,0,0,0);
            tree.TreeWind=new(6,0,0,0);
            Pose(tree);
            float beside=At(Layer.Canopy);
            Check(beside>.2f && beside>At(Layer.Grass),"a tree beside the listener leads the mix in a breeze");
            tree.TreeWind=new(2,0,0,0);
            Pose(tree);
            Check(At(Layer.Canopy)<beside*.45f,"the same tree drops away in the lull behind the gust");
            tree.TreeWind=new(6,0,0,0);
            tree.TreeRange=new(25,0,0,0);
            Pose(tree);
            Check(At(Layer.Canopy)>0 && At(Layer.Canopy)<beside*.4f,"twenty metres further off it is a detail");
            tree.TreeRange=new(61,0,0,0);
            Pose(tree);
            Check(At(Layer.Canopy)==0,"beyond sixty metres it is gone");

            var dune=Heath(13);
            dune.Sward=0;
            dune.Loose=.9f;
            Pose(dune);
            Check(At(Layer.Sand)>.2f,"dry sand streams in a strong wind");
            dune.Rain=.4f;
            Pose(dune);
            Check(At(Layer.Sand)==0 && At(Layer.Soil)>.1f,"rain pins it down and patters instead");

            var beach=Heath(6);
            beach.Shore=12; beach.Swell=.8f; beach.Water=1;
            Pose(beach);
            float surf=At(Layer.Surf);
            beach.Shore=90;
            Pose(beach);
            Check(surf>.3f && At(Layer.Surf)>.02f && At(Layer.Surf)<surf*.35f,"surf falls off inland");
            beach.Water=0;
            Pose(beach);
            Check(At(Layer.Surf)==0,"a rock pool has no surf");

            foreach(var (name,place) in new[]{("turf",Heath(3)),("basalt",Basalt(3))})
            {
                var wet=place;
                wet.Rain=.7f;
                Pose(wet);
                bool rock=name=="basalt";
                Check(At(Layer.Helmet)>.3f && (rock ? At(Layer.Stone)>.2f && At(Layer.Leaf)==0 && At(Layer.Soil)==0
                    : At(Layer.Leaf)>.1f && At(Layer.Stone)==0),$"rain on {name} sounds of {name} and of the helmet above it");
                wet.Cover=1;
                Pose(wet);
                Check(At(Layer.Helmet)==0 && (At(Layer.Stone)>0 || At(Layer.Leaf)>0),$"under the hull only the {name} around it is hit");
            }

            // Everything is present at once in the worst case.
            var all=tree;
            all.TreeRange=new(5,6,7,8); all.TreeHeight=new(8,8,8,8); all.TreeWind=new(20,20,20,20);
            all.Wind=20; all.Rain=1; all.Rock=.5f; all.Edge=1; all.Shore=5; all.Swell=1; all.Water=1; all.Crown=1;
            Pose(all);
            float loudest=0;
            foreach(float g in mix) loudest=Mathf.Max(loudest,g);
            Check(loudest<1,$"the loudest layer of a storm in a coastal wood is {loudest:F2}, below full scale");
            var gone=all;
            gone.Density=0;
            Check(Total(gone)==0,"vacuum silences all of it");
            gone=all; gone.Exposure=0;
            Check(Total(gone)==0,"so does a sealed hull");
            gone=all; gone.Submerged=1; gone.Exposure=1;
            Pose(gone);
            Check(Mathf.Approximately(Sum(),At(Layer.Submerged)) && At(Layer.Submerged)>.3f,"underwater there is only the water");
            gone=all; gone.Height=300; gone.TreeRange=new(300,300,300,300);
            Pose(gone);
            Check(Canopy==0 && At(Layer.Grass)==0 && At(Layer.Soil)==0 && At(Layer.Surf)==0,"nothing on the ground reaches a high camera");
            var wader=Heath(0);
            wader.Land=0;
            wader.Wading=.2f;
            Pose(wader);
            float shin=At(Layer.Lapping);
            wader.Wading=1.3f;
            Pose(wader);
            Check(shin<.01f && At(Layer.Lapping)>.12f,"water laps louder as it climbs from the shins to the collar");
            wader.Submerged=1;
            Pose(wader);
            float shallow=At(Layer.Submerged);
            wader.Fathoms=20;
            Pose(wader);
            Check(At(Layer.Lapping)==0 && At(Layer.Submerged)<.8f*shallow,"and is quieter on the bottom");
            var afloat=new Soundscape.Surroundings{Density=1,HullWater=1,Swell=.8f,Shore=400};
            Pose(afloat);
            Check(At(Layer.Lapping) is >.05f and <.2f && Mathf.Approximately(Sum(),At(Layer.Lapping)),"a sealed floating hull hears water on its skin");

            float Total(Soundscape.Surroundings s) { Pose(s); return Sum(); }
        }

        static void Air()
        {
            Check(Hearing.Cutoff(0,1,0)>18000 && Hearing.Cutoff(0,1,1) is >6000 and <8000,"a helmet dulls the open air slightly");
            Check(Hearing.Cutoff(60,1,0)<Hearing.Cutoff(5,1,0)*.7f && Hearing.Cutoff(0,.2f,0)<Hearing.Cutoff(0,1,0)*.5f,
                "distance and thin air take the highs first");
            float whale=FaunaVoices.Transmission(100,180,1,true,false,2);
            Check(whale==0 && FaunaVoices.Transmission(100,24,0,true,false,1)==0,"no fish or whale is heard in open air at any distance");
            Check(FaunaVoices.Transmission(100,180,0,true,true,2)>.3f && FaunaVoices.Transmission(100,180,1,true,true,2)>.3f,
                "water carries a whale to a floating hull and to a diver");
        }

        // One sky over three listeners: in the open, behind one shut door and
        // behind two.
        static void Homes()
        {
            var air=new Squall();
            air.Tick(1,0,OceanWorld.Point(0,0));
            var rig=new GameObject("Home sound probe");
            (float wind,float rain,float roof,float walls,float tone) Under(Hearing.Passage home)
            {
                var storm=new StormAudio(rig.AddComponent<AudioSource>(),rig.AddComponent<AudioSource>()) { Home=home };
                for(int i=0;i<60;i++) storm.Tick(air,Vector3.right*14,Vector3.right,home.Gain,1,Step);
                var heard=(storm.Wind.volume,storm.Rain.volume,storm.Roof.volume,storm.Hull.volume,storm.Wind.GetComponent<AudioLowPassFilter>().cutoffFrequency);
                storm.Stop();
                return heard;
            }
            var open=Under(Hearing.Passage.Open);
            var first=Under(new(true,21,0));
            var second=Under(new(true,37,0));
            Object.DestroyImmediate(rig);
            Check(first.wind<open.wind*.1f && second.wind<first.wind*.2f && first.tone<700 && open.walls==0 && first.walls>second.walls && second.walls>0,
                $"wind falls from {open.wind:F3} to {first.wind:F3} and {second.wind:F3} behind one and two shut doors");
            Check(first.rain<=open.rain*.1f && first.roof>=open.roof && second.roof>=first.roof*.99f,"the rain far off stays out and the roof still sounds");
        }

        static void Score()
        {
            var scene=new MusicDirector.Scene{Daylight=.5f};
            Check(MusicDirector.Choose(scene)==Mood.None,"an ordinary day on the ground has no music");
            Check(MusicDirector.Choose(new(){Daylight=.5f,Outside=true,Alone=200})==Mood.Solitude,"a long walk away from the ship does");
            Check(MusicDirector.Choose(new(){Daylight=.5f,Outside=true,Alone=200,Storm=.5f,Rise=.002f})==Mood.Storm,"a building front takes over");
            Check(MusicDirector.Choose(new(){Daylight=.5f,Outside=true,Alone=200,Storm=.9f})==Mood.None,"its height is left to the thunder");
            Check(MusicDirector.Choose(new(){Orbit=true,Peril=true})==Mood.Danger,"danger outranks everything");
        }

        // ---- the tour ----

        static Expedition game;
        static Soundscape Scape => game.weather.Surroundings;
        static readonly StringBuilder line=new();

        static double East => game.Latitude*OceanWorld.Radius;
        static double North => game.SurfaceAngle*OceanWorld.Radius;

        // Stand the pilot at a spot in the ship's surface frame without waiting
        // for collision meshes. Weather, plants and the mix read the same pose.
        static void Place(double x,double z)
        {
            float y=OceanWorld.TryFloor(East+x,North+z,out float floor) ? floor : OceanWorld.ChartHeight(East+x,North+z);
            var local=new Vector3((float)x,y-game.Local.Position.y,(float)z);
            game.transform.position=Quaternion.Inverse(game.Rotation)*local;
            game.eyes.transform.position=game.transform.position+Quaternion.Inverse(game.Rotation)*Vector3.up*1.7f;
        }

        static IEnumerator Listen(string place,float seconds=3.5f)
        {
            for(int i=0;i<seconds/Step;i++)
            {
                game.weather.Simulate(game,Step);
                yield return null;
            }
            var here=Scape.Here;
            line.Clear();
            line.Append(FormattableString.Invariant($"LOOK sound {OceanWorld.Name(OceanWorld.World)} {place}: wind {here.Wind:F1} lee {Scape.Lee:F2} rain {here.Rain:F2} rock {here.Rock:F2} soil {here.Soil:F2} edge {here.Edge:F2} loose {here.Loose:F2} snow {here.Snow:F2} sward {here.Sward:F2} shore {here.Shore:F0} cover {here.Cover:F1} tree {Nearest(here):F0} |"));
            for(int i=0;i<Soundscape.Layers;i++)
                if(Scape.Level((Layer)i)>=Silent) line.Append(FormattableString.Invariant($" {(Layer)i} {Scape.Level((Layer)i):F3}"));
            var storm=game.weather.StormSound;
            line.Append(FormattableString.Invariant($" | air {storm.Wind.volume:F3} rain {storm.Rain.volume:F3} roof {storm.Roof.volume:F3} hull {storm.Hull.volume:F3} gust {(storm.Gust.isPlaying?storm.Gust.volume:0):F3} | voices {Scape.Playing} of {Sounding()} | {Tread()}"));
            Debug.Log(line.ToString());
            if(Scape.Playing>Soundscape.Voices || Sounding()>24) throw new InvalidOperationException("too many voices");
        }

        // Every source this area owns, on the weather and on the boots.
        static readonly string[] Boots={"Cabin","Ramp","Gravel","Grass","Soil","Mud","Rock","Snow","Shallow","Scuff","Suit"};
        static int Sounding()
        {
            int count=0;
            foreach(var source in game.weather.GetComponentsInChildren<AudioSource>())
                if(source.isPlaying && source.name is "Surroundings" or "Distant ice" or "Wind" or "Rain" or "Rain on hull" or
                    "Wind through hull" or "Wind gust" or "Thunder" or "Wildlife" or "Herd footfalls") count++;
            foreach(var source in game.GetComponents<AudioSource>())
                if(source.isPlaying && source.clip && Array.Exists(Boots,name=>source.clip.name.StartsWith(name,StringComparison.Ordinal))) count++;
            return count;
        }

        // Set a boot down here and name the recording it plays.
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static string Tread()
        {
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            Physics.SyncTransforms();
            if(!Physics.Raycast(game.transform.position+up*1.2f,-up,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                return "no ground";
            var boots=typeof(Footing).GetField("boots",Hidden).GetValue(game.Feet);
            var clip=(AudioClip)boots.GetType().GetMethod("Play",Hidden).Invoke(boots,new object[]{hit,true,.39f,0f});
            return clip ? clip.name : "silent";
        }

        static float Leaves => Mathf.Max(Mathf.Max(Scape.Level(Layer.Canopy),Scape.Level(Layer.Canopy2)),
            Mathf.Max(Scape.Level(Layer.Canopy3),Scape.Level(Layer.Canopy4)));

        static float Nearest(in Soundscape.Surroundings s)
        {
            float metres=999;
            for(int i=0;i<Soundscape.Trees;i++) if(s.TreeHeight[i]>0) metres=Mathf.Min(metres,s.TreeRange[i]);
            return metres;
        }

        static Habitat Ground(double east,double north,out float y)
        {
            float Floor(double e,double n) => OceanWorld.TryFloor(e,n,out float f) ? f : OceanWorld.ChartHeight(e,n);
            y=Floor(east,north);
            var normal=new Vector3(y-Floor(east+3,north),3,y-Floor(east,north+3)).normalized;
            return Habitat.Sample(east,north,y,normal);
        }

        // The best of many places in the hemisphere the ship arrived in.
        static bool Search(Func<double,double,float> score,int tries,out double east,out double north)
        {
            var random=new System.Random(77+OceanWorld.World);
            float best=0;
            east=north=0;
            for(int i=0;i<tries;i++)
            {
                double x=(random.NextDouble()-.5)*400000, z=(random.NextDouble()-.5)*400000, value=score(x,z);
                if(value<=best) continue;
                best=(float)value;
                (east,north)=(x,z);
            }
            return best>0;
        }

        // Hold the ship to one side so that neither its lee nor its shelter
        // reaches the listener.
        static void Travel(double east,double north)
        {
            Ground(east-70,north,out float y);
            game.Local.ManualEntry((east-70)/OceanWorld.Radius,north/OceanWorld.Radius,Mathf.Max(0,y)+14,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            Place(70,0);
        }

        static void Weather(WeatherPreset sky)
        {
            if(!game.weather.DebugPanel.Set(game,sky)) throw new InvalidOperationException($"{sky} is unavailable");
        }

        // Below freezing the same front brings snow, which none of the rain layers play.
        static bool Snows => game.weather.LocalAir.Rain<.5f*game.weather.LocalAir.Conditions.Rain;
        static bool Hushed => Scape.Level(Layer.Leaf)<Silent && Scape.Level(Layer.Stone)<Silent && Scape.Level(Layer.Helmet)<Silent && Scape.Level(Layer.Soil)<Silent;

        static IEnumerator Tour(Expedition owner)
        {
            game=owner;
            var flora=game.weather.GetComponent<FloraField>();
            var woods=new Stand[160];
            game.enabled=false;
            game.GetComponent<CharacterController>().enabled=false;
            Time.timeScale=1;
            var settled=new List<string>();
            int rained=0;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                Weather(WeatherPreset.Live);
                OceanWorld.World=world;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                game.transform.position=new Vector3(0,.05f,-1);
                game.eyes.transform.position=new Vector3(0,1.67f,-1);
                Weather(WeatherPreset.Clear);
                yield return Listen("sealed cabin",6);
                float inside=0;
                for(int i=0;i<Soundscape.Layers;i++) inside=Mathf.Max(inside,Scape.Level((Layer)i));
                Check(inside<Silent && Scape.Playing==0,"no outdoor detail enters a sealed cabin");
                if(world==0) Quiet();
                int count=flora.Listen(game.eyes.transform.position,130,woods);
                float tall=0;
                for(int i=0;i<count;i++) tall=Mathf.Max(tall,woods[i].Height);
                Debug.Log(FormattableString.Invariant($"LOOK sound {OceanWorld.Name(world)} {count} trees within 130 m, tallest {tall:F1} m"));

                // Beside a real tree, dry and in rain.
                float beside=0;
                if(count>0)
                {
                    int pick=0;
                    for(int i=0;i<count;i++) if(woods[i].Range>22 && woods[i].Height>woods[pick].Height*.8f) { pick=i; break; }
                    double tx=woods[pick].East-East, tz=woods[pick].North-North;
                    Place(tx+3.5,tz);
                    yield return Listen("beside a tree");
                    beside=Leaves;
                    Check(beside>.05f && Nearest(Scape.Here)<11,$"the crown {Nearest(Scape.Here):F1} m away is heard at {beside:F2}");
                    Weather(WeatherPreset.Rain);
                    yield return Listen("beside a tree in rain");
                    if(Snows) Check(Hushed,"snow on that crown makes no sound");
                    else Check(Scape.Here.Rain>.05f && Scape.Level(Layer.Leaf)>.03f && Scape.Level(Layer.Helmet)>.03f,"rain on that crown and on the helmet");
                    Weather(WeatherPreset.Clear);
                    settled.Add(OceanWorld.Name(world));
                }
                Place(woods[0].East-East>0?-14:14,-24);
                yield return Listen("open grass");
                Check(Scape.Here.Sward>.05f && Scape.Level(Layer.Grass)>.01f && Leaves<=Mathf.Max(beside,Silent),"grass underfoot is heard and trees recede");

                yield return Herd();

                // The lee of the hull, against the open ground beyond it.
                if(world==0)
                {
                    Weather(WeatherPreset.Gusts);
                    var flow=game.weather.LocalAir.SurfaceWind.normalized;
                    Place(flow.x*40,flow.z*40);
                    yield return Listen("open to the gale");
                    Physics.SyncTransforms();
                    flow=game.weather.LocalAir.SurfaceWind.normalized;
                    // Step downwind until clear of the plating.
                    for(float d=5;d<24;d+=.5f)
                    {
                        Place(flow.x*d,flow.z*d);
                        if(!Physics.CheckSphere(game.eyes.transform.position,1.2f)) break;
                    }
                    yield return Listen("behind the hull");
                    Check(Scape.Lee<.95f,$"the hull shelters the listener, {Scape.Lee:F2} of the wind remains");
                    Allocation();
                }

                bool rocky=Search((x,z)=>{
                    float worst=1;
                    for(int i=0;i<5 && worst>0;i++)
                    {
                        var h=Ground(x+(i-2)*9,z+(i%2)*14,out float y);
                        worst=Mathf.Min(worst,y is >2 and <70 ? h.Rock-1.5f*h.Grass : 0);
                    }
                    return worst;
                },3000,out double east,out double north);
                Check(rocky,$"found bare ground on {OceanWorld.Name(world)}");
                Travel(east,north);
                Weather(WeatherPreset.Clear);
                yield return Listen("bare rock",5);
                Check(Scape.Here.Rock>.5f && Nearest(Scape.Here)<62 || Leaves<Silent,"no leaves on bare rock without a tree");
                float calm=Scape.Level(Layer.Rock);
                Weather(WeatherPreset.Gusts);
                yield return Listen("bare rock in a gale");
                Check(Scape.Level(Layer.Rock)>calm && Scape.Level(Layer.Rock)>.15f && (Scape.Here.Wind<14 || Scape.Level(Layer.Whistle)>.02f) &&
                    Scape.Level(Layer.Rock)>4*Mathf.Max(Leaves,Scape.Level(Layer.Grass)),"a gale over rock is wind over rock");
                if(world==1) Check(Scape.Level(Layer.Sand)>.03f,"and moves the sand on Ochre");
                else Check(Scape.Level(Layer.Sand)==0,"with no sand where there is none");
                if(world==3) Check(Scape.Level(Layer.Snow)>.05f,"and drifts the snow on Rime");
                Weather(WeatherPreset.Rain);
                yield return Listen("bare rock in rain");
                if(Snows) Check(Hushed,"where snow falls on stone without a sound");
                else
                {
                    Check(Scape.Level(Layer.Stone)>.08f && Scape.Level(Layer.Stone)>3*Scape.Level(Layer.Leaf),"where rain strikes stone");
                    rained++;
                }

                // Find a brink, then stand a few metres back from open water.
                bool coastal=Search((x,z)=>{
                    float y=OceanWorld.ChartHeight(x,z);
                    if(y is <.2f or >3) return 0;
                    for(int i=1;i<5;i++) if(OceanWorld.ChartHeight(x+i*8,z)<-1.4f) return 5-i;
                    return 0;
                },30000,out east,out north);
                Check(coastal,$"found a coast on {OceanWorld.Name(world)}");
                Travel(east,north);
                Weather(WeatherPreset.Clear);
                yield return Listen("shore",5);
                var toward=game.Rotation*(Scape.Shoreline-game.eyes.transform.position);
                Check(Scape.Level(Layer.Surf)>.05f && toward.x>0,$"surf {Scape.Level(Layer.Surf):F2} comes from the water, {toward.x:F0} m east");
            }
            Check(rained>0,$"heard rain on stone on {rained} of the worlds");
            Check(settled.Count>=2,"heard real trees on "+string.Join(", ",settled));
        }

        // Follow the nearest animals as they live their own lives, and name
        // whatever they are heard to do.
        static IEnumerator Herd()
        {
            // The field still holds the last world's animals.
            for(int i=0;i<4/Step;i++)
            {
                game.Fauna.Tick(Step);
                game.Marine.Tick(Step);
                yield return null;
            }
            if(game.Fauna.Count==0) yield break;
            int pick=0;
            for(int i=1;i<game.Fauna.Count;i++)
                if(!game.Fauna[i].Predator && game.Fauna[i].Position.sqrMagnitude<game.Fauna[pick].Position.sqrMagnitude) pick=i;
            string name=game.Fauna[pick].Name;
            var up=game.Rotation*game.Fauna[pick].Position;
            Place(up.x+7,up.z);
            var heard=new HashSet<string>();
            for(int i=0;i<14/Step;i++)
            {
                game.weather.Simulate(game,Step);
                game.Fauna.Tick(Step);
                game.Marine.Tick(Step);
                yield return null;
                foreach(var source in game.weather.GetComponentsInChildren<AudioSource>())
                    if(source.isPlaying && source.clip && source.volume>0 && source.name is "Wildlife" or "Herd footfalls")
                        heard.Add(source.clip.name);
            }
            Debug.Log($"LOOK sound {OceanWorld.Name(OceanWorld.World)} seven metres from a {name}: {string.Join(", ",heard)}");
            foreach(string clip in heard)
                if(clip.StartsWith("Glassfin") || clip.StartsWith("Veilray") || clip.StartsWith("Ridgewhale"))
                    throw new InvalidOperationException($"{clip} in open air");
        }

        static void Quiet()
        {
            var rig=new GameObject("Music check");
            var director=new MusicDirector(game,rig.AddComponent<AudioSource>(),game.sounds.score);
            for(int i=0;i<4000;i++) director.Tick(.65f,false,.1f);
            bool none=director.Playing==Mood.None;
            Object.Destroy(rig);
            Check(none && director.Silence<0,"four hundred seconds at the helm by day pass without music");
        }

        static void Allocation()
        {
            // The profiler's own counter, as in Unity's allocation constraint.
            var recorder=Recorder.Get("GC.Alloc");
            int Count(Action work)
            {
                recorder.enabled=false;
                recorder.FilterToCurrentThread();
                recorder.enabled=true;
                work();
                recorder.enabled=false;
                recorder.CollectFromAllThreads();
                return recorder.sampleBlockCount;
            }
            byte[] control=null;
            bool counts=Count(()=>control=new byte[64])>0 && control!=null;
            int spent=Count(()=>{ for(int i=0;i<240;i++) Scape.Tick(Step); });
            Debug.Log($"LOOK sound {spent} allocations over 240 frames, counter {(counts?"works":"unavailable")}");
            Check(counts && spent==0,"the mix allocates nothing per frame");
            // Standing still, then crossing the country fast enough that every
            // sample starts the survey again.
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<240;i++) Scape.Tick(Step);
            double still=clock.Elapsed.TotalMilliseconds/240;
            var eye=game.eyes.transform.position;
            clock.Restart();
            for(int i=0;i<240;i++)
            {
                game.eyes.transform.position=eye+Vector3.right*(i%2*400);
                Scape.Tick(.12f);
            }
            double fast=clock.Elapsed.TotalMilliseconds/240;
            game.eyes.transform.position=eye;
            Debug.Log(FormattableString.Invariant($"LOOK sound {still:F3} ms a frame on foot, {fast:F3} ms for a full survey"));
            Check(still<.25,"the mix is a small part of a frame");
        }
    }
}
