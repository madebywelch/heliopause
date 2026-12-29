using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.HerdHome;

namespace Heliopause
{
    // Where the herds live: maps from above, and visits to a few of them.
    public static partial class LookViews
    {
        static readonly Color[] Hues={new(1,.86f,.2f),new(1,.45f,.1f),new(.3f,.95f,1),new(.95f,.95f,1),new(1,.1f,.25f),new(1,.35f,.85f),new(.75f,.6f,.4f),new(.55f,1,.3f),new(.6f,.5f,1),new(.96f,.75f,.55f)};
        static readonly string[] Kinds={"REEDHART","SAILBACK","TIDECROWN","FROSTBACK","RIFTSTALKER","LEDGEHORN","STONEPIP","FERNDIVER","GALEKITE","LOWMANE"};
        // Three by five dots a letter, from A, row by row.
        static readonly int[] Letters={0x2bed,0x6bae,0x3923,0x6b6e,0x79a7,0x79a4,0x396b,0x5bed,0x7497,0x126a,0x5bad,0x4927,0x5fed,0x6b6d,0x2b6a,0x6ba4,0x2b73,0x6bad,0x388e,0x7492,0x5b6f,0x5b6a,0x5bfd,0x5aad,0x5a92,0x72a7};

        // Six squares across, twelve kilometres, for every species whether or not
        // it has a body yet.
        [LookView("atlas")]
        static IEnumerator Atlas(Vector3 spot,Vector3 light)
        {
            const int Size=1200,Squares=6;
            int original=OceanWorld.World;
            LifeNiche.Unseen=true;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                double wide=Squares*LifeAtlas.Breadth,scale=wide/Size;
                // Take the busiest of a few places near the equator.
                double west=0,south=0,most=-1;
                var random=new System.Random(40+world);
                for(int i=0;i<7;i++)
                {
                    var (e,n)=LifeAtlas.Corner(LifeAtlas.DemeAt((random.NextDouble()-.5)*300000,(random.NextDouble()-.5)*900000));
                    int kinds=0,herds=0;
                    for(int k=0;k<9;k++)
                    {
                        uint deme=LifeAtlas.DemeAt(e+(k%3*2+.5)*LifeAtlas.Breadth,n+(k/3*2+.5)*LifeAtlas.Breadth);
                        LifeAtlas.Survey(deme);
                        foreach(var h in LifeAtlas.Herds(deme)) { kinds|=1<<h.species; if(h.species!=7) herds++; }
                    }
                    int count=0;
                    for(int b=0;b<FaunaKinds.Count;b++) count+=kinds>>b&1;
                    if(count*4+herds>most) (most,west,south)=(count*4+herds,e,n);
                }
                var map=new Color[Size*Size];
                for(int y=0;y<Size;y++)
                {
                    for(int x=0;x<Size;x++)
                    {
                        double e=west+(x+.5)*scale,n=south+(y+.5)*scale;
                        float h=OceanWorld.IntactHeight(e,n),shade=Mathf.Clamp(.62f+.09f*(OceanWorld.IntactHeight(e-12,n+12)-h),.25f,1.1f);
                        if(h<0) { map[y*Size+x]=Color.Lerp(new(.13f,.25f,.33f),new(.03f,.07f,.13f),-h/22); continue; }
                        // Climate and woods vary slowly, so ask once for four dots.
                        var g=default(LifeGround);
                        if((x&3)==0 || (y&3)!=0 && x==0) LifeLand.Sample(e,n,out g);
                        else { map[y*Size+x]=soil; map[y*Size+x]*=shade; continue; }
                        soil=Color.Lerp(world is 1?new(.58f,.42f,.29f):new Color(.46f,.44f,.36f),new Color(.36f,.47f,.24f),g.Grass);
                        soil=Color.Lerp(soil,new Color(.78f,.82f,.86f),g.Frost*.8f);
                        soil=Color.Lerp(soil,new Color(.08f,.24f,.11f),Mathf.Clamp01(g.Canopy*1.3f));
                        map[y*Size+x]=soil*shade;
                    }
                    if((y&31)==0) yield return null;
                }
                void Dot(double e,double n,float r,Color c,bool ring=false)
                {
                    int cx=(int)((e-west)/scale),cy=(int)((n-south)/scale),reach=(int)r+1;
                    for(int y=-reach;y<=reach;y++) for(int x=-reach;x<=reach;x++)
                    {
                        float d=Mathf.Sqrt(x*x+y*y);
                        if(d>r || ring && d<r-1.7f || (uint)(cx+x)>=Size || (uint)(cy+y)>=Size) continue;
                        map[(cy+y)*Size+cx+x]=c;
                    }
                }
                void Line(double e,double n,double f,double m,float r,Color c)
                {
                    int steps=(int)(Math.Max(Math.Abs(f-e),Math.Abs(m-n))/scale)+1;
                    for(int i=0;i<=steps;i++) Dot(e+(f-e)*i/steps,n+(m-n)*i/steps,r,c);
                }
                var seen=new int[FaunaKinds.Count];
                var sites=new LifeSite[8];
                for(int j=0;j<Squares;j++) for(int i=0;i<Squares;i++)
                {
                    uint deme=LifeAtlas.DemeAt(west+(i+.5)*LifeAtlas.Breadth,south+(j+.5)*LifeAtlas.Breadth);
                    LifeAtlas.Survey(deme);
                    int waters=LifeAtlas.Waters(deme,sites);
                    for(int k=0;k<waters;k++) Dot(sites[k].East,sites[k].North,9,new Color(.2f,.6f,1),true);
                    foreach(var h in LifeAtlas.Herds(deme))
                    {
                        var hue=Hues[h.species];
                        seen[h.species]++;
                        if(h.Travels) for(int k=1;k<h.route.Length;k++) Line(h.route[k-1].east,h.route[k-1].north,h.route[k].east,h.route[k].north,1.2f,hue);
                        foreach(var ground in new[]{h.summer,h.winter})
                        {
                            var hub=ground.sites[Bed];
                            foreach(var s in ground.sites)
                            {
                                if(s.Kind==LifeStation.None) continue;
                                Line(hub.East,hub.North,s.East,s.North,.6f,hue*.7f);
                                Dot(s.East,s.North,2.6f,hue);
                            }
                            // Summer grounds are full, winter grounds are open.
                            Dot(hub.East,hub.North,h.species==7?4:7.5f,hue,ground!=h.summer);
                        }
                    }
                    int more=LifeAtlas.Colonies(deme,sites);
                    for(int k=0;k<more;k++) { Dot(sites[k].East,sites[k].North,4,Hues[6]); seen[6]++; }
                    more=LifeAtlas.Cliffs(deme,sites);
                    for(int k=0;k<more;k++) { Dot(sites[k].East,sites[k].North,7,Hues[8]); seen[8]++; }
                    yield return null;
                }
                void Write(string text,int x,int y,Color c)
                {
                    foreach(char letter in text)
                    {
                        int bits=letter is >='A' and <='Z'?Letters[letter-'A']:0;
                        for(int k=0;k<15;k++) if((bits>>(14-k)&1)!=0)
                            for(int a=0;a<4;a++) for(int b=0;b<4;b++) map[(y-k/3*4-b)*Size+x+k%3*4+a]=c;
                        x+=16;
                    }
                }
                int row=0;
                for(int s=0;s<seen.Length;s++)
                {
                    if(seen[s]==0) continue;
                    int y=34+row++*28;
                    for(int a=-24;a<4;a++) for(int x=12;x<190;x++) map[(y+a+2)*Size+x]*=.35f;
                    Write(Kinds[s],18,y,Hues[s]);
                }
                Write(OceanWorld.Name(world),18,Size-20,Color.white);
                var image=new Texture2D(Size,Size,TextureFormat.RGB24,false);
                image.SetPixels(map);
                image.Apply();
                File.WriteAllBytes(Path.Combine(Folder,$"atlas-{OceanWorld.Name(world).ToLowerInvariant()}.png"),image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);
                Debug.Log($"LOOK atlas {OceanWorld.Name(world)} at {west:F0}, {south:F0}: {string.Join(", ",Array.ConvertAll(new[]{0,1,2,3,4,5,6,7,8},s=>Kinds[s]+" "+seen[s]))}");
            }
            OceanWorld.World=original;
            LifeNiche.Unseen=false;
            LifeAtlas.Forget();
        }
        static Color soil;

        // A place to watch from: the ground under the eye and the way to the herd.
        sealed class Watch
        {
            public HerdHome home;
            public double time,east,north,toEast,toNorth;
            public float ground,aim;
        }

        // Look through days and places until a herd does what is wanted, in good
        // light, with nothing between it and the eye.
        static Watch Await(int world,int species,float away,Func<HerdPlan,bool> wanted,Func<float,float,float,bool> lie,bool across=false)
        {
            OceanWorld.World=world;
            LifeAtlas.Forget();
            var random=new System.Random(77);
            for(int tries=0;tries<1500;tries++)
            {
                uint deme=LifeAtlas.DemeAt((random.NextDouble()-.5)*600000,(random.NextDouble()-.5)*9e6);
                LifeAtlas.Survey(deme);
                foreach(var h in LifeAtlas.Herds(deme))
                {
                    if(h.species!=species) continue;
                    for(double t=0;t<LifeClock.YearSeconds;t+=15)
                    {
                        if(!LifeScript.Where(h,t,out var p) || !wanted(p)) continue;
                        double n0=LifeLand.Nearest(p.North,0);
                        var sun=SolarSystem.Surface(world,p.East/OceanWorld.Radius,n0/OceanWorld.Radius,20,t);
                        if(sun.Direction.y is <.32f or >.88f || sun.Visibility<.95f) { t+=400; continue; }
                        float there=OceanWorld.IntactHeight(p.East,n0);
                        for(int i=0;i<32;i++)
                        {
                            float a=i*Mathf.PI/16;
                            var way=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                            // Light from behind the shoulder.
                            float behind=Vector2.Dot(way,new Vector2(sun.Direction.x,sun.Direction.z).normalized);
                            if(behind is <.1f or >.9f) continue;
                            // A file is best seen from the side.
                            if(across && Mathf.Abs(Vector2.Dot(way,new Vector2(Mathf.Sin(p.Heading),Mathf.Cos(p.Heading))))>.5f) continue;
                            double e=p.East+way.x*away,n=n0+way.y*away;
                            float here=OceanWorld.IntactHeight(e,n);
                            if(here<1.5f || !lie(here,there,LifeLand.Slope(e,n))) continue;
                            bool open=true;
                            for(int k=1;k<24 && open;k++)
                            {
                                float q=k/24f;
                                double x=e+(p.East-e)*q,z=n+(n0-n)*q;
                                LifeLand.Sample(x,z,out var g);
                                open=g.Height<Mathf.Lerp(here+1.6f,there+.6f,q)-.35f && g.Canopy<(away>200?.6f:.12f);
                            }
                            if(open) return new Watch{home=h,time=t,east=e,north=n,toEast=p.East,toNorth=n0,ground=here,aim=there};
                        }
                    }
                }
            }
            throw new InvalidOperationException($"{Kinds[species]} never seen like that");
        }

        static IEnumerator Attend(Watch w,float seconds)
        {
            game.enabled=false;
            BinarySystem.Reset(w.time);
            // The ship waits behind the watcher.
            var back=new Vector2((float)(w.east-w.toEast),(float)(w.north-w.toNorth)).normalized*46;
            double e=w.east+back.x,n=w.north+back.y;
            game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,Mathf.Max(2,OceanWorld.IntactHeight(e,n))+3,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            LifeAtlas.Tick(w.east,w.north,1e9f);
            var plants=UnityEngine.Object.FindAnyObjectByType<FloraField>();
            Aim(w,60);
            for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/60); plants?.Refresh(false); yield return Frames(1); }
            Physics.SyncTransforms();
            // The search for a view knows nothing of boulders.
            for(int i=1;i<60 && OceanWorld.OverlapsRock(w.east,w.north,3.5f);i++)
            {
                w.east+=1.6*Math.Sin(i*2.4)*Math.Sqrt(i);
                w.north+=1.6*Math.Cos(i*2.4)*Math.Sqrt(i);
                w.ground=OceanWorld.IntactHeight(w.east,w.north);
            }
            yield return Elapse(w,seconds);
        }

        static void Aim(Watch w,float fov,float lift=0)
        {
            var level=Quaternion.Inverse(game.Rotation);
            double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
            var eye=new Vector3((float)(w.east-e),w.ground+1.7f+lift-game.Local.Position.y,(float)(LifeLand.Nearest(w.north,n)-n));
            var target=new Vector3((float)(w.toEast-e),w.aim+1-game.Local.Position.y,(float)(LifeLand.Nearest(w.toNorth,n)-n));
            game.eyes.transform.SetPositionAndRotation(level*eye,level*Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
        }

        static IEnumerator Elapse(Watch w,float seconds)
        {
            float fov=game.eyes.fieldOfView;
            for(int i=0;i<seconds*30;i++)
            {
                BinarySystem.Advance(1/30d);
                game.weather.Simulate(game,1f/30);
                Aim(w,fov);
                game.Fauna.Tick(1f/30);
                yield return Frames(1);
            }
        }

        // Look at the animals themselves once they act, not at their script.
        static Watch Upon(Watch w)
        {
            int cast=0;
            double e=0,n=0;
            for(int i=0;i<game.Fauna.Count;i++)
                if(game.Fauna[i].Herd==w.home.key && !(w.home.species is 0 or 3 && game.Fauna[i].Seat>=w.home.seats-3)) { cast++; e+=game.Fauna[i].East; n+=game.Fauna[i].North; }
            if(cast==0) return w;
            (w.toEast,w.toNorth)=(e/cast,n/cast);
            w.aim=OceanWorld.IntactHeight(w.toEast,w.toNorth);
            return w;
        }

        static IEnumerator Still(string label,Watch w,float fov,float lift=0)
        {
            w=Upon(w);
            Aim(w,fov,lift);
            for(int i=0;i<40;i++) { game.weather.Simulate(game,1f/240); Aim(w,fov,lift); game.Fauna.Tick(1f/240); yield return Frames(1); }
            Save(label);
            LifeScript.Where(w.home,LifeClock.Now,out var p);
            // How far the acting animals stand from their script, on average.
            int cast=0;
            double e=0,n=0;
            for(int i=0;i<game.Fauna.Count;i++) if(game.Fauna[i].Herd==w.home.key) { cast++; e+=game.Fauna[i].East; n+=game.Fauna[i].North; }
            // How many of them the ground does not hide.
            int bare=0;
            for(int i=0;i<game.Fauna.Count;i++)
            {
                var a=game.Fauna[i];
                float y=a.Position.y+game.Local.Position.y+1;
                bool open=true;
                for(int k=1;k<40 && open;k++) open=OceanWorld.IntactHeight(w.east+(a.East-w.east)*k/40,w.north+(a.North-w.north)*k/40)<Mathf.Lerp(w.ground+1.7f+lift,y,k/40f);
                if(open) bare++;
            }
            string where=cast==0?"":FormattableString.Invariant($", standing about {e/cast-p.East:F0} east {n/cast-LifeLand.Nearest(p.North,n/cast):F0} north of the script, {bare} in plain sight");
            Debug.Log(FormattableString.Invariant($"LOOK {label} {Kinds[w.home.species]} {p.Season} {p.Act} at {p.Station}, {game.Fauna.Count} acting, {game.Fauna.Distant} far, {game.Fauna.Rendered} drawn, eye {w.east:F0}, {w.north:F0}, herd {p.East:F0}, {p.North:F0}{where}"));
        }

        [LookView("far-herd")]
        static IEnumerator FarHerd(Vector3 spot,Vector3 light)
        {
            var w=Await(0,0,900,p=>p.Moving && p.Station==LifeStation.Crossing && p.ActAge>30 && p.ActLeft>60,(here,there,slope)=>there>here+4 && slope<14,true);
            yield return Attend(w,3);
            yield return Still("far-herd",w,50);
            yield return Still("far-herd-zoom",w,3.5f);
            yield return Elapse(w,8);
            yield return Still("far-herd-zoom-later",w,3.5f);
            // Walk toward it: the same animals, close by.
            LifeScript.Where(w.home,LifeClock.Now,out var plan);
            foreach(float far in new[]{310f,60f})
            {
                var near=w;
                var way=new Vector2((float)(w.east-plan.East),(float)(w.north-LifeLand.Nearest(plan.North,w.north))).normalized;
                // Round the herd to a side from which the ground does not hide it.
                float best=float.NegativeInfinity;
                var first=way;
                for(int k=0;k<24;k++)
                {
                    float a=(k%2==0?1:-1)*((k+1)/2)*Mathf.PI/12;
                    var d=new Vector2(first.x*Mathf.Cos(a)+first.y*Mathf.Sin(a),first.y*Mathf.Cos(a)-first.x*Mathf.Sin(a));
                    double n0=LifeLand.Nearest(plan.North,w.north);
                    float from=OceanWorld.IntactHeight(plan.East+d.x*far,n0+d.y*far)+1.7f,to=OceanWorld.IntactHeight(plan.East,n0)+1,room=99;
                    if(from<2.5f) continue;
                    for(int j=1;j<20;j++) room=Mathf.Min(room,Mathf.Lerp(from,to,j/20f)-OceanWorld.IntactHeight(plan.East+d.x*far*(1-j/20f),n0+d.y*far*(1-j/20f)));
                    if(Mathf.Min(room,1)-k*.01f<=best) continue;
                    (best,way)=(Mathf.Min(room,1)-k*.01f,d);
                }
                near.time=LifeClock.Now;
                near.toEast=plan.East;
                near.toNorth=LifeLand.Nearest(plan.North,w.north);
                near.east=near.toEast+way.x*far;
                near.north=near.toNorth+way.y*far;
                near.ground=OceanWorld.IntactHeight(near.east,near.north);
                near.aim=OceanWorld.IntactHeight(near.toEast,near.toNorth);
                yield return Attend(near,1);
                yield return Still($"far-herd-from-{far:F0}-m",near,far>200?14:50,far>200?0:1);
            }
            game.enabled=true;
        }

        // The heat comes in the middle of a round: before it, after it, and for
        // somebody who only arrives at that same second.
        [LookView("lowmane-heat")]
        static IEnumerator LowmaneHeat(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            LifeAtlas.Forget();
            Watch w=null;
            float best=.12f;
            // The rim is cold and its sun is low. Take the brightest such hour.
            foreach(uint family in new[]{3668717792u,RunChecks.RimFamily})
            {
                LifeAtlas.Survey(LifeAtlas.DemeOf(family));
                var h=LifeAtlas.Home(family);
                bool fed=false;
                for(double t=0;t<8*SolarSystem.DayOf(2);t+=30)
                {
                    LifeScript.Where(h,t,out var p);
                    bool warmed=fed && !p.Moving && p.Station==LifeStation.Feed && p.Act==FaunaAct.Stand && p.ActAge>120 && p.ActLeft>200;
                    fed=p.Act==FaunaAct.Graze;
                    if(!warmed) continue;
                    double n0=LifeLand.Nearest(p.North,0);
                    var sun=SolarSystem.Surface(2,p.East/OceanWorld.Radius,n0/OceanWorld.Radius,20,t);
                    Debug.Log($"LOOK heat for {family} at {t:F0}, sun {sun.Direction.y:F2}, seen {sun.Visibility:F2}");
                    if(sun.Direction.y<=best || sun.Visibility<.95f) continue;
                    float there=OceanWorld.IntactHeight(p.East,n0),score=float.NegativeInfinity;
                    Watch at=null;
                    for(int i=0;i<32;i++)
                    {
                        var way=new Vector2(Mathf.Sin(i*Mathf.PI/16),Mathf.Cos(i*Mathf.PI/16));
                        double e=p.East+way.x*19,n=n0+way.y*19;
                        float here=OceanWorld.IntactHeight(e,n),room=1;
                        if(here<1.5f) continue;
                        for(int k=1;k<20;k++)
                            room=Mathf.Min(room,Mathf.Lerp(here+1.7f,there+.8f,k/20f)-OceanWorld.IntactHeight(e+(p.East-e)*k/20,n+(n0-n)*k/20));
                        float behind=Vector2.Dot(way,new Vector2(sun.Direction.x,sun.Direction.z).normalized);
                        float value=2*Mathf.Min(room,.4f)-Mathf.Abs(behind-.6f);
                        if(value<=score) continue;
                        score=value;
                        at=new Watch{home=h,time=t,east=e,north=n,toEast=p.East,toNorth=n0,ground=here,aim=there};
                    }
                    if(at!=null) (w,best)=(at,sun.Direction.y);
                }
            }
            if(w==null) throw new InvalidOperationException("No family warms by day while it grazes.");
            int Cooling(string when)
            {
                int stand=0,broad=0;
                string acts="";
                var wind=game.weather.LocalAir.SurfaceWind;
                for(int i=0;i<game.Fauna.Count;i++)
                {
                    var a=game.Fauna[i];
                    if(a.Herd!=w.home.key) continue;
                    acts+=$" {a.Act}";
                    if(a.Act!=FaunaAct.Stand) continue;
                    stand++;
                    if(Mathf.Abs(Vector2.Dot(a.Direction,new Vector2(wind.x,wind.z).normalized))<.35f) broad++;
                }
                LifeScript.Where(w.home,LifeClock.Now,out var p);
                Debug.Log($"LOOK heat {when} at {LifeClock.Now:F0}: script {p.Act}, {stand} stand, {broad} broadside,{acts}");
                return broad;
            }
            // Found within 30 s after the heat came.
            double came=w.time,late=came+80;
            w.time=came-60;
            yield return Attend(w,30);
            yield return Still("lowmane-heat-before",w,50);
            int before=Cooling("before");
            yield return Elapse(w,(float)(late-LifeClock.Now));
            yield return Still("lowmane-heat-after",w,50);
            int after=Cooling("after");
            // Go away until the family has left the stage, then land at the same second.
            var away=new Watch{home=w.home,time=late-6,east=w.east+6000,north=w.north,toEast=w.toEast+6000,toNorth=w.toNorth,ground=w.ground,aim=w.aim};
            yield return Attend(away,2);
            for(int i=0;i<game.Fauna.Count;i++) if(game.Fauna[i].Herd==w.home.key) throw new InvalidOperationException("The family never left the stage.");
            w.time=late-4;
            yield return Attend(w,4);
            yield return Still("lowmane-heat-late",w,50);
            int arrived=Cooling("late arrival");
            if(before!=0 || after<5 || arrived<5) throw new InvalidOperationException($"Cooling {before} before, {after} after, {arrived} on a late arrival.");
            game.enabled=true;
        }

        [LookView("water")]
        static IEnumerator AtWater(Vector3 spot,Vector3 light)
        {
            var w=Await(0,0,30,p=>p.Station==LifeStation.Water && !p.Moving && p.ActAge<16 && LifeAtlas.Home(p.Herd).summer.At(HerdHome.Water).Height<1.6f && LifeAtlas.Home(p.Herd).winter.At(HerdHome.Water).Height<1.6f,(here,there,slope)=>slope<12 && Mathf.Abs(here-there)<5);
            w.time-=20;
            yield return Attend(w,14);
            yield return Still("water-arriving",w,54,.8f);
            yield return Elapse(w,26);
            yield return Still("water",w,54,.8f);
            game.enabled=true;
        }

        [LookView("sailback-home")]
        static IEnumerator SailbackHome(Vector3 spot,Vector3 light)
        {
            var w=Await(1,1,26,p=>p.Act==FaunaAct.Bask && p.ActAge>40 && p.ActLeft>40,(here,there,slope)=>slope<14 && here>there-1 && here<there+6);
            yield return Attend(w,4);
            yield return Still("sailback-home",w,44,1.3f);
            game.enabled=true;
        }

        [LookView("frostback-home")]
        static IEnumerator FrostbackHome(Vector3 spot,Vector3 light)
        {
            var w=Await(0,3,30,p=>p.Act==FaunaAct.Graze && p.Station==LifeStation.Feed && p.ActAge>40 && p.ActLeft>40,(here,there,slope)=>slope<14 && Mathf.Abs(here-there)<6);
            yield return Attend(w,4);
            yield return Still("frostback-home",w,50,.8f);
            game.enabled=true;
        }

        [LookView("tidecrown-home")]
        static IEnumerator TidecrownHome(Vector3 spot,Vector3 light)
        {
            var w=Await(2,2,34,p=>p.Act==FaunaAct.Wade && p.ActAge>40 && p.ActLeft>40,(here,there,slope)=>slope<14 && here<9);
            yield return Attend(w,4);
            yield return Still("tidecrown-home",w,52,1);
            game.enabled=true;
        }

        [LookView("ledgehorn-home")]
        static IEnumerator LedgehornHome(Vector3 spot,Vector3 light)
        {
            var w=Await(0,5,46,p=>p.ActAge>40 && p.ActLeft>40 && !p.Moving,(here,there,slope)=>slope<24 && here<there-6);
            yield return Attend(w,4);
            yield return Still("ledgehorn-home",w,34,.8f);
            game.enabled=true;
        }

        // Processor time of the script, the stage and the distant herds, against
        // the whole of the animals' share of a frame.
        [LookView("far-cost")]
        static IEnumerator FarCost(Vector3 spot,Vector3 light)
        {
            var w=Await(0,0,700,p=>!p.Moving && p.Station==LifeStation.Feed && p.ActAge>30,(here,there,slope)=>slope<14);
            yield return Attend(w,2);
            var field=game.Fauna;
            var rove=(Action<float,bool>)Delegate.CreateDelegate(typeof(Action<float,bool>),field,typeof(FaunaField).GetMethod("Rove",Instance));
            var show=(Action<bool,Vector3>)Delegate.CreateDelegate(typeof(Action<bool,Vector3>),field,typeof(FaunaField).GetMethod("ShowFar",Instance));
            var models=typeof(FaunaField).GetField("models",Instance).GetValue(field);
            var flush=(Action<Camera>)Delegate.CreateDelegate(typeof(Action<Camera>),models,models.GetType().GetMethod("Flush",Instance));
            var watch=new System.Diagnostics.Stopwatch();
            var parts=new List<double>[4];
            for(int i=0;i<4;i++) parts[i]=new List<double>();
            for(int i=0;i<400;i++)
            {
                BinarySystem.Advance(1/60d);
                game.weather.Simulate(game,1f/60);
                Aim(w,60);
                watch.Restart(); field.Tick(1f/60); parts[0].Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); rove(1f/60,false); parts[1].Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); show(true,game.eyes.transform.position); parts[2].Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); flush(null); parts[3].Add(watch.Elapsed.TotalMilliseconds);
                yield return Frames(1);
            }
            foreach(var part in parts) part.Sort();
            string Of(int i) => FormattableString.Invariant($"{parts[i][200]:F3} ms, 95% under {parts[i][380]:F3}");
            Debug.Log($"LOOK far-cost {field.Distant} distant and {field.Count} acting. Whole tick {Of(0)}. Script and stage {Of(1)}. Distant herds {Of(2)}. Submission {Of(3)}");
            Save("far-cost");
            game.enabled=true;
        }

        // What the first landing finds around it, from the ship and on foot.
        [LookView("arrival")]
        static IEnumerator Arrival(Vector3 spot,Vector3 light)
        {
            double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
            string list="";
            for(int i=0;i<9;i++)
                foreach(var h in LifeAtlas.Herds(LifeAtlas.DemeAt(e+(i%3-1)*LifeAtlas.Breadth,n+(i/3-1)*LifeAtlas.Breadth)))
                    if(LifeNiche.Embodied(h.species) && LifeScript.Where(h,LifeClock.Now,out var p))
                    {
                        double x=p.East-e,z=LifeLand.Nearest(p.North,n)-n;
                        if(x*x+z*z<1500*1500) list+=FormattableString.Invariant($" | {Kinds[h.species]} {Math.Sqrt(x*x+z*z):F0} m, {p.Season} {p.Act}");
                    }
            Debug.Log($"LOOK arrival at {LifeClock.Now:F0} s: {game.Fauna.Count} acting, {game.Fauna.Distant} distant{list}");
            if(game.Fauna.Count==0) yield break;
            int near=0;
            for(int i=1;i<game.Fauna.Count;i++) if(game.Fauna[i].Position.sqrMagnitude<game.Fauna[near].Position.sqrMagnitude) near=i;
            var way=game.Fauna[near].Position.normalized;
            var eye=new Vector3(way.x*22,2.4f,way.z*22);
            var target=game.Fauna[near].Position+Vector3.up;
            game.enabled=false;
            for(int i=0;i<60;i++)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=48;
                game.weather.Simulate(game,1f/240);
                game.Fauna.Tick(1f/240);
                yield return Frames(1);
            }
            Save("arrival");
            game.enabled=true;
        }
    }
}
