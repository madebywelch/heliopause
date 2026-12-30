#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // Lists the deposits of every world, measures how rare they are and draws
    // them on a map. Copied beside the runtime by Look/render.sh.
    // HELIOPAUSE_LOOK_VIEWS=ore-map runs only this.
    public static class OreSurvey
    {
        static int surveyed; // Each world by its own size
        static double R => OceanWorld.RadiusOf(surveyed);
        static readonly List<Lode> near=new();
        static void Say(FormattableString text) => Debug.Log("LOOK ore "+FormattableString.Invariant(text));

        // Colours for charts only. The ground takes its own from Lodes.hlsl.
        static readonly Dictionary<Matter,Color32> Ink=new()
        {
            [Matter.Quartz]=new(236,232,222,255), [Matter.Copper]=new(40,190,120,255), [Matter.Iron]=new(200,48,36,255),
            [Matter.Gold]=new(255,205,40,255), [Matter.Aluminium]=new(240,130,90,255), [Matter.Titanium]=new(60,50,90,255),
            [Matter.Graphite]=new(120,124,136,255), [Matter.Zinc]=new(150,84,40,255), [Matter.Nickel]=new(150,210,60,255),
            [Matter.Tin]=new(190,170,140,255), [Matter.Lithium]=new(220,150,230,255), [Matter.Silver]=new(255,80,150,255),
            [Matter.Uranium]=new(250,240,60,255), [Matter.Chromite]=new(20,20,24,255), [Matter.Opal]=new(90,220,230,255),
            [Matter.Meteorite]=new(90,90,100,255), [Matter.RareEarth]=new(255,150,30,255), [Matter.Platinum]=new(200,220,255,255),
            [Matter.Diamond]=new(40,110,255,255)
        };

        public static void ScannerChecks()
        {
            var rig=new Drilling();
            var site=LandingSite.Current;
            var beds=new List<Pool>();
            rig.Open(site,new WellRecord { First=Drilling.Starter(site) });
            var origin=rig.Finder.First.Place;
            rig.Finder.Scan(origin,ShipType.Swift.OreRange,rig.Store,beds);
            if(beds.Exists(b=>b.Deep)) throw new InvalidOperationException("Old flight gained deep oil");
            int oldCount=beds.Count;
            rig.Open(site);
            rig.Finder.Scan(origin,ShipType.Swift.OreRange,rig.Store,beds);
            var target=beds.Find(b=>b.Deep);
            if(!target.Valid || beds.Count!=oldCount+1 ||
                !OceanWorld.TryLand(0,target.East,target.North,out float height,out var up))
                throw new InvalidOperationException("Missing deep oil on land");
            var field=new OreSweep.Echo { Pool=target, Ground=height };
            var frame=new CrewFrame { Landed=true, Gear=true, Integrity=1, Power=100, Rotation=Quaternion.FromToRotation(Vector3.up,up),
                Latitude=target.Place.Latitude, Longitude=target.Place.Longitude, Altitude=height };
            if(!rig.Ask(ref rig.Own,frame,WellOrder.Start) || rig.Own.Bed.Key!=target.Key)
                throw new InvalidOperationException("Turnstone cannot start at deep oil");
            float pending=0;
            for(int i=0;i<600 && rig.Own.Grams==0;i++) rig.Run(ref rig.Own,frame,1,ref pending,(uint)i);
            var saved=JsonUtility.FromJson<WellRecord>(JsonUtility.ToJson(rig.Capture()));
            rig.Open(site,saved);
            if(!saved.Valid(ShipType.Turnstone) || saved.Prospect.Key!=target.Key || rig.Own.Grams<=0 ||
                rig.Store.Used(target)!=rig.Own.Grams || Mathf.Abs(rig.Own.Depth-target.Depth)>.01f)
                throw new InvalidOperationException("Deep well failed to draw or reload");
            Say($"deep oil from {site.East},{site.North} at {target.East},{target.North}, suction {GroundPump.Limit(height,0)} m, bit {rig.Own.Depth} m, saved {rig.Own.Grams} g");

            var oil=new OreSweep.Echo { Pool=new Pool { Kind=Pool.Oil, Seep=true } };
            var brine=new OreSweep.Echo { Pool=new Pool { Kind=Pool.Brine } };
            var ore=new OreSweep.Echo();
            var deep=new OreSweep.Echo { Pool=new Pool { Kind=Pool.Oil } };
            while(deep.Pool.Depth<=WellState.Reach && deep.Pool.East<1000) deep.Pool.East++;
            foreach(var ship in new[]{ShipType.Swift,ShipType.Kestrel,ShipType.Dray,ShipType.Turnstone,ShipType.Heron})
            {
                bool small=ship!=ShipType.Turnstone;
                foreach(var bed in new[]{oil,brine,field})
                {
                    bool quiet=small && bed!=oil;
                    if(bed.ScopeOnly(ship)!=quiet || bed.Warning(ship)!=(quiet?"NEEDS TURNSTONE":null) ||
                        deep.Warning(ship)!="TOO DEEP" || deep.ScopeOnly(ship)!=small || ore.ScopeOnly(ship) || ore.Warning(ship)!=null)
                        throw new InvalidOperationException($"{ship} scanner guidance for {Pool.Name(bed.Pool.Kind)}");
                    if(OreSweep.Prefer(bed,ore,ship,false)!=quiet || OreSweep.Prefer(bed,ore,ship,true) ||
                        OreSweep.Prefer(ore,bed,ship,false) || OreSweep.Prefer(ore,ore,ship,false) ||
                        OreSweep.Prefer(bed,deep,ship,false))
                        throw new InvalidOperationException($"{ship} scanner selection for {Pool.Name(bed.Pool.Kind)}");
                }
                Say($"{ship} scanner guidance and selection passed");
            }
        }

        public static void Report(string folder)
        {
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                surveyed=world;
                Rates(world,folder);
                Rides(world);
                Map(world,folder);
            }
        }

        // The ground shader and the game must agree on every body. Draw the
        // field at a thousand random points and read the numbers back.
        public static void Parity()
        {
            const int N=64;
            var probe=new Material(Shader.Find("Hidden/Heliopause/Lode Probe"));
            var target=new RenderTexture(N,N,0,RenderTextureFormat.ARGBFloat);
            var points=new Texture2D(N,N,TextureFormat.RGBAFloat,false);
            var read=new Texture2D(N,N,TextureFormat.RGBAFloat,false);
            var random=new System.Random(5);
            int tested=0, bad=0, skipped=0;
            float worst=0, spread=0;
            for(int round=0;round<60;round++)
            {
                int world=surveyed=round%4;
                double x=(random.NextDouble()-.5)*R, z=(random.NextDouble()-.5)*4*R;
                if(OceanWorld.IntactHeight(world,x,z,1000)<2) continue;
                Strata.Near(world,x,z,2500,near);
                foreach(var body in near)
                {
                    if(tested>=2600 || body.show<=0) continue;
                    var lode=body;
                    var place=new Color[N*N];
                    for(int i=0;i<place.Length;i++)
                    {
                        float U() => (float)random.NextDouble()*2.2f-1.1f;
                        float t=max(lode.reach,1);
                        lode.Axes(out var along,out var dip);
                        var p=lode.form==Form.Sheet?along*(U()*lode.reach)+dip*(U()*lode.down)+lode.normal*(U()*lode.half*2):new float3(U()*t,U()*lode.down,U()*t);
                        place[i]=new Color(p.x,p.y,p.z,0);
                    }
                    points.SetPixels(place);
                    points.Apply();
                    probe.SetTexture("_Points",points);
                    probe.SetVectorArray("_LodePlace",new[]{new Vector4(0,0,0,lode.half)});
                    probe.SetVectorArray("_LodePlane",new[]{new Vector4(lode.normal.x,lode.normal.y,lode.normal.z,lode.seed)});
                    probe.SetVectorArray("_LodeKind",new[]{new Vector4(lode.reach,(int)lode.ore,lode.down,(int)lode.form)});
                    probe.SetVectorArray("_LodeTrail",new[]{new Vector4(0,0,lode.wave,1)});
                    Graphics.Blit(null,target,probe);
                    var prior=RenderTexture.active;
                    RenderTexture.active=target;
                    read.ReadPixels(new Rect(0,0,N,N),0,0);
                    RenderTexture.active=prior;
                    var seen=read.GetPixels();
                    for(int i=0;i<seen.Length;i+=31)
                    {
                        var p=new float3(place[i].r,place[i].g,place[i].b);
                        tested++;
                        float error;
                        if(lode.form==Form.Sheet)
                        {
                            float across=lode.Across(p,out float thickness);
                            error=max(abs(across-seen[i].r),abs(thickness-seen[i].g))/max(1,lode.reach/300);
                        }
                        else error=lode.form==Form.Blanket?abs(lode.Cover(p.xz)-seen[i].b):abs(lode.Gap(p)-seen[i].b)/max(1,lode.reach/30);
                        // The quick test may never skip ground that the body colours.
                        bool marks=lode.form==Form.Sheet?abs(seen[i].r)<seen[i].g:lode.form==Form.Blanket?seen[i].b>.02f:seen[i].b<lode.wave;
                        if(marks && seen[i].a>.01f) skipped++;
                        if(error>worst) worst=error;
                        // A missing number is a failure too.
                        if(!(error<=.02f)) bad++;
                        spread+=abs(lode.form==Form.Sheet?seen[i].r:seen[i].b);
                    }
                }
            }
            UnityEngine.Object.Destroy(probe); UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(points); UnityEngine.Object.Destroy(read);
            Say($"parity {tested} points, {bad} differ by more than 2 cm or 2 percent, worst {worst:E1}, {skipped} wrongly skipped, mean value read {spread/tested:F2}");
            if(bad>tested/200 || skipped>0) Debug.LogError("The ore shader and the ore field disagree");
        }

        // Dig straight down. How deep does this body start, if within 60 m?
        static float Dig(int world,in Lode lode,double x,double z,float surface)
        {
            for(float d=.1f;d<60;d+=d<4?.2f:1)
                if(lode.Holds(new float3((float)(x-lode.x),surface-d-lode.y,(float)(z-lode.z)),d)) return d;
            return -1;
        }

        static void PulseEdges()
        {
            double r=OceanWorld.RadiusOf(0);
            float range=ShipType.Swift.OreRange;
            foreach(var (name,latitude,longitude) in LandingSite.Showings(null))
            {
                PulseVeins.Search(0,latitude*r,longitude*r,range,near);
                var ore=Enum.Parse<Matter>(name);
                var body=near.Find(b=>b.ore==ore);
                if(body.ore!=ore) throw new InvalidOperationException($"No {name} at its Vesper marker");
                PulseVeins.Search(0,body.x-range,body.z,range,near);
                if(!near.Contains(body)) throw new InvalidOperationException($"{name} missing at {range} m");
                PulseVeins.Search(0,body.x-range-.01,body.z,range,near);
                if(near.Contains(body)) throw new InvalidOperationException($"{name} still visible beyond {range} m");
            }
        }

        // Ground that the scanner names must have the body right under it, and a
        // body without a mark must not come near the surface.
        public static void Truth()
        {
            // Strata includes bodies that overlap the rim. The ship reports
            // only centres in range, even when the next pulse reuses the list.
            if(OceanWorld.Seed(0)==OceanWorld.DefaultSeed(0)) PulseEdges();
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                surveyed=world;
                var random=new System.Random(77+world);
                var tally=new SortedDictionary<string,(int named,int real,int stained,int deep,float sum)>();
                int hidden=0, spots=0, bare=0;
                string worst="";
                for(int t=0;t<9000;t++)
                {
                    double x=(random.NextDouble()-.5)*2.2*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    Strata.Near(world,x,z,1200,near);
                    foreach(var lode in near.ToArray())
                    {
                        var at=lode.Crown();
                        float girth=lode.form==Form.Sheet?lode.reach:lode.Girth;
                        string key=(lode.reach>200 || lode.half>45?"main ":"small ")+lode.ore+" "+lode.form;
                        tally.TryGetValue(key,out var c);
                        if(lode.show<=0) hidden++;
                        for(int k=0;k<10;k++)
                        {
                            double px=lode.x+at.x+(random.NextDouble()*2-1)*girth, pz=lode.z+at.z+(random.NextDouble()*2-1)*girth;
                            if(lode.form==Form.Sheet && k<8) (px,pz,_,_)=Meet(world,lode,(float)(random.NextDouble()*2-1)*lode.reach);
                            float y=OceanWorld.IntactHeight(world,px,pz,0);
                            if(y<.5f) continue;
                            float d=Dig(world,lode,px,pz,y);
                            if(lode.show<=0)
                            {
                                spots++;
                                if(d is >0 and <2) { bare++; worst=key; }
                                continue;
                            }
                            var p=new float3((float)(px-lode.x),y-.1f-lode.y,(float)(pz-lode.z));
                            if(lode.Holds(p,.1f)) { c.named++; if(d is >0 and <1) c.real++; }
                            else if(lode.form is Form.Pod or Form.Pipe && lode.Gap(p)<.5f*lode.wave) { c.stained++; if(d<0) continue; c.deep++; c.sum+=d; }
                        }
                        tally[key]=c;
                    }
                }
                foreach(var (key,c) in tally)
                    Say($"truth {OceanWorld.Name(world)} {key}: {c.named} spots named by the scanner, {100f*c.real/Math.Max(1,c.named):F1}% with ore within 1 m; {c.stained} more stained, ore below {100f*c.deep/Math.Max(1,c.stained):F0}% of them, {c.sum/Math.Max(1,c.deep):F1} m down on average");
                Say($"truth {OceanWorld.Name(world)} hidden: {hidden} bodies without a mark, {spots} holes dug, {bare} meet ore within 2 m {worst}");
                if(bare>spots/500) Debug.LogError("Ore lies bare without a mark");
            }
        }

        // How far to each side a sign of this ore can be made out.
        static float Swath(Matter ore,bool main) => ore switch
        {
            Matter.Quartz or Matter.Copper or Matter.Zinc or Matter.Tin or Matter.Uranium => main?.7f:.12f,
            Matter.Iron or Matter.Aluminium => main?1:.20f,
            Matter.Lithium or Matter.Chromite => main?.5f:.3f,
            Matter.Nickel => main?.5f:.15f, Matter.Graphite => main?.3f:.2f,
            Matter.Gold or Matter.Opal or Matter.Meteorite => .055f,
            Matter.RareEarth => main?1:.12f, Matter.Diamond => .27f, Matter.Platinum => .15f, _ => .08f
        };

        // The length over which a rider sees a body from any side: how far it
        // comes out of the ground, and for a sheet two thirds of that.
        static float Span(int world,in Lode lode)
        {
            int hits=0;
            if(lode.form==Form.Sheet)
            {
                const int n=24;
                for(int i=0;i<n;i++)
                {
                    var (x,z,y,thickness)=Meet(world,lode,((i+.5f)/n*2-1)*lode.reach);
                    if(thickness>.07f && y>.5f && OceanWorld.SandAt(world,x,z).share<.3f) hits++;
                }
                return .64f*2*lode.reach*hits/n;
            }
            float girth=lode.Girth;
            const int m=12;
            for(int i=0;i<m*m;i++)
            {
                float a=((i%m+.5f)/m*2-1)*girth, b=((i/m+.5f)/m*2-1)*girth;
                float y=OceanWorld.IntactHeight(world,lode.x+a,lode.z+b,0);
                if(y>.5f && lode.Holds(new float3(a,y-.3f-lode.y,b),.3f) && OceanWorld.SandAt(world,lode.x+a,lode.z+b).share<.3f) hits++;
            }
            // A lump smaller than the net still counts as itself.
            return hits==0?lode.reach<3 && lode.show>0?1:0:2*girth*Mathf.Sqrt(hits/(float)(m*m)*1.27f);
        }

        // A reef as thick as a hand between two pencil lines: most riders cross
        // it and see nothing.
        static float Notice(Matter ore) => ore==Matter.Platinum?.15f:1;

        static void Rates(int world,string folder)
        {
            var random=new System.Random(71+world);
            const int Side=32;              // Squares of 128 m, 4 km a side
            const float Block=16.78f;       // km2
            int blocks=0, n=(int)Matter.Diamond+1;
            var count=new int[n]; var buried=new int[n]; var mains=new int[n]; var width=new float[n]; var home=new float[n]; var country=new float[n]; var stained=new int[n];
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int t=0;t<40000 && blocks<1500;t++)
            {
                double lat=Math.Asin(random.NextDouble()*1.94-.97), lon=(random.NextDouble()*2-1)*Math.PI;
                double x=Math.Floor(lat*R/128)*128, z=Math.Floor(lon*R/128)*128;
                if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                blocks++;
                var here=new HashSet<Matter>();
                // An ore's own country is land with its cause, whether or not a camp is there.
                var cause=OceanWorld.Causes(world,x,z);
                for(int k=(int)Matter.Quartz;k<n;k++) if(Ore.Recipe(world,(Matter)k)>0 && Ore.Drive((Matter)k,cause)>.5f) here.Add((Matter)k);
                if(Ore.Recipe(world,Matter.Platinum)>0 && here.Contains(Matter.Chromite)) here.Add(Matter.Platinum);
                foreach(var ore in here) country[(int)ore]+=Block;
                Strata.Near(world,x,z,Side*64*1.42f,near);
                foreach(var lode in near)
                {
                    if(Math.Abs(lode.x-x)>Side*64 || Math.Abs(lode.z-z)>Side*64) continue;
                    int k=(int)lode.ore;
                    if(lode.show<=0) { buried[k]++; continue; }
                    float span=Span(world,lode);
                    if(span<=0) { if(lode.wave>100) stained[k]++; else buried[k]++; continue; }
                    bool main=lode.reach>200 || lode.half>45;
                    if(main) mains[k]++;
                    count[k]++;
                    span=(span+1000*Swath(lode.ore,main))*Notice(lode.ore);
                    width[k]+=span;
                    if(here.Contains(lode.ore)) home[k]+=span;
                }
            }
            int shore=0, black=0;
            for(int t=0;t<400000 && shore<3000;t++)
            {
                double x=(random.NextDouble()*1.9-.95)*R, z=(random.NextDouble()*2-1)*Math.PI*R;
                float y=OceanWorld.IntactHeight(world,x,z,0);
                if(y is <.8f or >2.4f) continue;
                shore++;
                if(Strata.Sand(world,x,z,y)>.5f) black++;
            }
            Say($"rate {OceanWorld.Name(world)} black sand on {100f*black/Math.Max(1,shore):F0}% of the ground at the storm line");
            float area=blocks*Block, all=0;
            for(int k=0;k<n;k++) all+=count[k];
            var csv=new StringBuilder("ore,shown per 1000 km2,main bodies per 1000 km2,buried per 1000 km2,share of finds,hours on the trike anywhere,hours in its own country\n");
            for(int k=(int)Matter.Quartz;k<n;k++)
            {
                var ore=(Matter)k;
                if(count[k]+buried[k]==0) continue;
                // A straight line in any direction crosses a sign once in 1/(density x width).
                float hours=1000*area/(32*width[k]), own=home[k]>0?1000*country[k]/(32*home[k]):float.NaN;
                csv.Append(FormattableString.Invariant($"{Ore.Of(ore).Name},{1000*count[k]/area:F1},{1000*mains[k]/area:F2},{1000*buried[k]/area:F1},{100*count[k]/all:F1}%,{hours:F1},{own:F1}\n"));
                Say($"rate {OceanWorld.Name(world)} {ore}: {1000*count[k]/area:F2} shown ({count[k]} counted), {1000*stained[k]/area:F2} stained and {1000*buried[k]/area:F2} buried in 1000 km2, {100*count[k]/all:F1}% of finds, every {hours:F1} h anywhere, {own:F1} h in its country ({100*country[k]/area:F0}% of land)");
            }
            Say($"rate {OceanWorld.Name(world)} all: {all/area:F2} shown per km2 over {area:F0} km2 of land in {clock.Elapsed.TotalSeconds:F1} s");
            File.WriteAllText(Path.Combine(folder,$"ore-rates-{OceanWorld.Name(world).ToLowerInvariant()}.csv.txt"),csv.ToString());
        }

        // Land anywhere, pick a heading and ride straight on at 32 km/h.
        static void Rides(int world)
        {
            var random=new System.Random(999+world);
            var first=new List<float>();
            var met=new SortedDictionary<Matter,int>();
            float hours=0;
            for(int t=0;t<4000 && first.Count<200;t++)
            {
                double x=(random.NextDouble()-.5)*1.8*R, z=(random.NextDouble()-.5)*2*Math.PI*R, a=random.NextDouble()*2*Math.PI;
                if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                var known=new HashSet<(double,double,float)>();
                float found=60;
                for(int k=0;k<128;k++)
                {
                    double px=x+Math.Cos(a)*k*250, pz=z+Math.Sin(a)*k*250;
                    if(OceanWorld.IntactHeight(world,px,pz,200)<0) continue;
                    hours+=.25f/32;
                    Strata.Near(world,px,pz,650,near);
                    foreach(var lode in near)
                    {
                        if(lode.show<=0 || known.Contains((lode.x,lode.z,lode.y))) continue;
                        float view=500*Swath(lode.ore,lode.reach>200 || lode.half>45);
                        bool seen=false;
                        for(int i=0;i<25 && !seen;i++)
                        {
                            var (ox,oz,y,thickness)=Meet(world,lode,(i/12f-1)*(lode.form==Form.Sheet?lode.reach:0));
                            double forward=(ox-px)*Math.Cos(a)+(oz-pz)*Math.Sin(a), side=Math.Abs((oz-pz)*Math.Cos(a)-(ox-px)*Math.Sin(a));
                            float body=lode.form==Form.Sheet?0:Mathf.Min(300,.6f*lode.reach);
                            seen=thickness>.07f && y>.5f && Math.Abs(forward)<125+body && side<view+body;
                        }
                        if(!seen) continue;
                        known.Add((lode.x,lode.z,lode.y));
                        met.TryGetValue(lode.ore,out int c);
                        met[lode.ore]=c+1;
                        found=Mathf.Min(found,k*.25f/32*60);
                    }
                }
                first.Add(found);
            }
            first.Sort();
            Say($"rides {OceanWorld.Name(world)}: {first.Count} blind rides, {hours:F0} h. The first find comes after {first[first.Count/2]:F0} min in half of them and after {first[first.Count*9/10]:F0} min in nine of ten. Hours between finds: {string.Join(", ",System.Linq.Enumerable.Select(met,p=>FormattableString.Invariant($"{p.Key} {hours/p.Value:F1} ({p.Value})")))}");
        }

        // Shaded land from the game's own height field, then a sample of the camps.
        static void Map(int world,string folder)
        {
            const int W=1600,H=800;
            var pixels=new Color32[W*H];
            for(int j=0;j<H;j++)
            for(int i=0;i<W;i++)
            {
                double e=((j+.5)/H-.5)*Math.PI*R, n=((i+.5)/W-.5)*2*Math.PI*R, d=3300;
                float h=OceanWorld.IntactHeight(world,e,n,3000), a=OceanWorld.IntactHeight(world,e+d,n,3000), b=OceanWorld.IntactHeight(world,e,n+d,3000);
                float light=Mathf.Clamp(.62f+.012f*(a-h)-.012f*(b-h)+.0016f*h,.2f,1);
                pixels[j*W+i]=h<0?new Color(.10f,.13f,.17f)*(1.1f+.004f*Mathf.Max(-60,h)):new Color(.40f,.385f,.36f)*light*1.35f;
            }
            int total=0;
            var tally=new Dictionary<Matter,int>();
            var list=new StringBuilder("ore,latitude,longitude,main body shown,reach m,half m,down m,grade\n");
            const double S=8192;
            int m=(int)(R/S)+1;
            for(int i=-m;i<=m;i++)
            for(int j=-m;j<=m;j++)
            {
                double ax=(i+.5)*S, ay=(j+.5)*S, flat=ax*ax+ay*ay;
                double outer=(R+S)*(R+S)-flat, inner=(R-S)*(R-S)-flat;
                if(outer<0) continue;
                int k1=(int)Math.Ceiling(Math.Sqrt(outer)/S), k0=inner>0?(int)Math.Floor(Math.Sqrt(inner)/S)-1:0;
                for(int k=k0;k<=k1;k++)
                for(int side=0;side<2;side++)
                {
                    foreach(var camp in Strata.In(world,new int3(i,j,side==0?k:-1-k)))
                    {
                        total++;
                        tally.TryGetValue(camp.ore,out int c);
                        tally[camp.ore]=c+1;
                        bool rare=Ore.Of(camp.ore).Chance<=.12f;
                        if((camp.seed&(rare?15u:63u))!=0) continue;
                        int px=Mathf.Clamp((int)((camp.z/(2*Math.PI*R)+.5)*W),1,W-3), py=Mathf.Clamp((int)((camp.x/(Math.PI*R)+.5)*H),1,H-3);
                        const int size=2;
                        for(int v=0;v<=size;v++) for(int u=0;u<=size;u++) pixels[(py+v)*W+px+u]=Ink[camp.ore];
                        if((camp.seed&1023)!=0) continue;
                        foreach(var body in Strata.Mains(world,camp))
                            list.Append(FormattableString.Invariant($"{Ore.Of(body.ore).Name},{camp.x/R*180/Math.PI:F4},{camp.z/R*180/Math.PI:F4},{(body.show>=1?"yes":"no")},{body.reach:F0},{body.half:F1},{body.down:F0},{body.rich:F2}\n"));
                    }
                }
            }
            Region(world,folder);
            var image=new Texture2D(W,H,TextureFormat.RGB24,false);
            image.SetPixels32(pixels);
            string name=OceanWorld.Name(world).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(folder,$"ore-map-{name}.png"),image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            var text=new StringBuilder();
            foreach(var (ore,c) in tally) text.Append(FormattableString.Invariant($"{ore},{Ore.Of(ore).Name},{c},{Ink[ore].r},{Ink[ore].g},{Ink[ore].b}\n"));
            File.WriteAllText(Path.Combine(folder,$"ore-camps-{name}.csv.txt"),text.ToString());
            File.WriteAllText(Path.Combine(folder,$"ore-list-{name}.csv.txt"),list.ToString());
            Say($"map {name} {total} camps on the whole world: {string.Join(", ",System.Linq.Enumerable.Select(tally,p=>$"{p.Key} {p.Value}"))}");
        }

        // Every camp of one coast at its true size: the ring is the reach of its
        // small showings and the disc is a main body that meets the surface.
        static void Region(int world,string folder)
        {
            const int W=1600,H=800;
            const double M=150;             // Metres in a pixel
            var random=new System.Random(4+world);
            double cx=0, cz=0;
            for(int t=0;t<4000;t++)
            {
                cx=(random.NextDouble()-.5)*.9*R; cz=(random.NextDouble()-.5)*2*Math.PI*R;
                int dry=0;
                for(int k=0;k<49;k++) if(OceanWorld.IntactHeight(world,cx+(k/7-3)*M*H/7,cz+(k%7-3)*M*W/7,2000)>0) dry++;
                if(dry is >34 and <44) break;
            }
            var pixels=new Color[W*H];
            for(int j=0;j<H;j++) for(int i=0;i<W;i++)
            {
                double e=cx+(j-H/2)*M, n=cz+(i-W/2)*M;
                float h=OceanWorld.IntactHeight(world,e,n,(float)M), a=OceanWorld.IntactHeight(world,e+M,n,(float)M), b=OceanWorld.IntactHeight(world,e,n+M,(float)M);
                float light=Mathf.Clamp(.62f+.03f*(a-h)-.03f*(b-h)+.0018f*h,.18f,1.1f);
                pixels[j*W+i]=h<0?new Color(.09f,.12f,.16f)*(1.1f+.004f*Mathf.Max(-60,h)):new Color(.46f,.44f,.41f)*light;
            }
            var done=new HashSet<uint>();
            for(int j=0;j<H;j+=40) for(int i=0;i<W;i+=40)
                foreach(var camp in Strata.Camps(world,cx+(j-H/2)*M,cz+(i-W/2)*M))
                {
                    if(!done.Add(camp.seed)) continue;
                    float x=(float)((camp.z-cz)/M)+W/2, y=(float)((camp.x-cx)/M)+H/2, ring=(float)(camp.reach/M);
                    Color ink=Ink[camp.ore];
                    var mains=Strata.Mains(world,camp);
                    float core=0;
                    foreach(var body in mains)
                        if(body.show>=1) core=Mathf.Max(core,body.form==Form.Sheet?2.2f:Mathf.Max(2.2f,(float)(body.reach/M)));
                    for(int v=(int)(y-ring-1);v<=y+ring+1;v++) for(int u=(int)(x-ring-1);u<=x+ring+1;u++)
                    {
                        if(u<0||v<0||u>=W||v>=H) continue;
                        float d=Mathf.Sqrt((u-x)*(u-x)+(v-y)*(v-y));
                        float amount=d<core?1:Mathf.Clamp01(1.3f-Mathf.Abs(d-ring))*.75f+(d<ring?.10f:0);
                        pixels[v*W+u]=Color.Lerp(pixels[v*W+u],ink,amount);
                    }
                    foreach(var body in mains)
                    {
                        // A bed or a dyke is a line on the map.
                        if(body.show<1 || body.form!=Form.Sheet) continue;
                        body.Axes(out var along,out _);
                        for(float s=-body.reach;s<=body.reach;s+=70)
                        {
                            var p=along*s;
                            p-=body.normal*body.Across(p,out float thick);
                            int u=(int)(x+p.z/M), v=(int)(y+p.x/M);
                            if(thick<=0||u<1||v<1||u>=W-1||v>=H-1) continue;
                            pixels[v*W+u]=pixels[v*W+u+1]=pixels[(v+1)*W+u]=ink;
                        }
                    }
                }
            var image=new Texture2D(W,H,TextureFormat.RGB24,false);
            image.SetPixels(pixels);
            File.WriteAllBytes(Path.Combine(folder,$"ore-region-{OceanWorld.Name(world).ToLowerInvariant()}.png"),image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            Say($"region {OceanWorld.Name(world)} centre latitude {cx/R*180/Math.PI:F2} longitude {cz/R*180/Math.PI:F2}, {done.Count} camps in 240 by 120 km");
        }

        // Main thread cost of the field: new ground as a pilot uncovers it, then
        // the same ground again.
        public static void Cost()
        {
            var random=new System.Random(8);
            var places=new List<(int,double,double)>();
            while(places.Count<400)
            {
                int world=places.Count%4;
                double x=(random.NextDouble()-.5)*R, z=(random.NextDouble()-.5)*4*R;
                if(OceanWorld.IntactHeight(world,x,z,1000)>2) places.Add((world,x,z));
            }
            foreach(string pass in new[]{"new","known","known"})
            {
                var clock=System.Diagnostics.Stopwatch.StartNew();
                foreach(var (world,x,z) in places) Strata.Near(world,x,z,96,near);
                Say($"cost {pass} ground {clock.Elapsed.TotalMilliseconds*1000/places.Count:F0} us for each tile query");
            }
        }

        // Follow the sheet to the land. Mirrors IslandStream.Reefs.
        internal static (double x,double z,float y,float thickness) Meet(int world,in Lode lode,float u,float depth=0)
        {
            lode.Axes(out var along,out var dip);
            if(lode.form!=Form.Sheet)
            {
                // The middle of a lens comes to the surface down the dip from its top.
                float w=0;
                if(lode.form==Form.Pod && lode.normal.y<.98f)
                    for(int i=0;i<12;i++) w=clamp(w+(lode.y+w*dip.y-OceanWorld.IntactHeight(world,lode.x+w*dip.x,lode.z+w*dip.z,0))/-dip.y,-lode.down*.9f,lode.down*.9f);
                double cx=lode.x+w*dip.x, cz=lode.z+w*dip.z;
                return (cx,cz,OceanWorld.IntactHeight(world,cx,cz,0),lode.half*Mathf.Sqrt(1-w*w/(lode.down*lode.down)));
            }
            float v=0;
            float3 p=default;
            float y=0;
            for(int i=0;i<9;i++)
            {
                p=along*u+dip*v;
                p-=lode.normal*lode.Across(p,out _);
                y=OceanWorld.IntactHeight(world,lode.x+p.x,lode.z+p.z,0);
                v+=(lode.y+p.y-y+depth)/max(.12f,-dip.y);
            }
            lode.Across(p,out float thickness);
            return (lode.x+p.x,lode.z+p.z,y,thickness);
        }

        public struct Site
        {
            public string label, text;
            public int world;
            public double x, z, shipX, shipZ;
            public float height, deck, width;
            public Vector3 strike;
            internal object lode;
            internal LandingSite berth;
        }

        // A beach where the surf has sorted its sand, with firm ground behind it.
        static bool Beach(int world,System.Random random,out Site site)
        {
            site=default;
            for(int t=0;t<900000;t++)
            {
                double x=(random.NextDouble()-.5)*.8*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                float y=OceanWorld.IntactHeight(world,x,z,0);
                if(y is <.7f or >1.3f || Strata.Sand(world,x,z,y)<.8f) continue;
                if(SolarSystem.Surface(world,x/R,z/R,20,BinarySystem.Time).Direction.y is <.38f or >.86f) continue;
                float gx=OceanWorld.IntactHeight(world,x+9,z,0)-OceanWorld.IntactHeight(world,x-9,z,0), gz=OceanWorld.IntactHeight(world,x,z+9,0)-OceanWorld.IntactHeight(world,x,z-9,0);
                float slope=Mathf.Sqrt(gx*gx+gz*gz)/18;
                if(slope is <.035f or >.11f) continue;
                var up=new Vector2(gx,gz).normalized;
                double sx=Math.Round(x+up.x*44), sz=Math.Round(z+up.y*44);
                if(!OceanWorld.TryLand(world,sx,sz,out float deck,out var normal) || normal.y<.99f || deck<2) continue;
                site=new Site { world=world, x=x, z=z, height=y, width=5, shipX=sx, shipZ=sz, deck=deck, strike=new Vector3(-up.y,0,up.x),
                    text=FormattableString.Invariant($"black sand on {OceanWorld.Name(world)} at latitude {x/R*180/Math.PI:F4} longitude {z/R*180/Math.PI:F4}, slope {slope:F2}") };
                Say($"site {site.text}");
                return true;
            }
            Say($"site none for black sand on {OceanWorld.Name(world)}");
            return false;
        }

        static readonly HashSet<(int,bool,Matter)> taken=new();

        // The first outcrop that comes along, with no eye for beauty. Each call
        // for a world wants another ore.
        public static bool Any(int world,int number,bool main,out Site site)
        {
            var random=new System.Random(31337+world*101+number*7+(main?5000:0));
            site=default;
            for(int t=0;t<200000;t++)
            {
                double x=(random.NextDouble()-.5)*1.2*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                if(OceanWorld.IntactHeight(world,x,z,1000)<3) continue;
                if(SolarSystem.Surface(world,x/R,z/R,20,BinarySystem.Time).Direction.y is <.30f or >.9f) continue;
                Strata.Near(world,x,z,main?3000:1500,near);
                foreach(var lode in near)
                {
                    if(lode.show<=0 || (lode.reach>200 || lode.half>45)!=main || taken.Contains((world,main,lode.ore)) || Span(world,lode)<=0) continue;
                    var (ox,oz,y,thickness)=Meet(world,lode,(float)(random.NextDouble()-.5)*lode.reach);
                    if(thickness<.1f || y<2 || OceanWorld.SandAt(world,ox,oz).share>.2f) continue;
                    for(int k=0;k<60;k++)
                    {
                        float a=k*.9f, r=50+k*2;
                        double sx=Math.Round(ox+Math.Cos(a)*r), sz=Math.Round(oz+Math.Sin(a)*r);
                        if(!OceanWorld.TryLand(world,sx,sz,out float deck,out var up) || up.y<.985f || deck<1.5f) continue;
                        lode.Axes(out var along,out _);
                        taken.Add((world,main,lode.ore));
                        site=new Site { world=world, x=ox, z=oz, height=y, width=thickness, shipX=sx, shipZ=sz, deck=deck, strike=along, lode=lode, label=lode.ore.ToString().ToLowerInvariant(),
                            text=FormattableString.Invariant($"{Ore.Of(lode.ore).Name} on {OceanWorld.Name(world)}, latitude {ox/R*180/Math.PI:F4} longitude {oz/R*180/Math.PI:F4}, {2*thickness:F1} m wide") };
                        Say($"any {site.text}");
                        return true;
                    }
                }
            }
            return false;
        }

        // The finest sunlit outcrop of one ore, with room for the ship nearby.
        public static bool Find(int world,string wanted,bool main,out Site site,bool forDig=false)
        {
            var ore=Enum.Parse<Matter>(wanted,true);
            var random=new System.Random(900+world*31+(int)ore);
            site=default;
            if(ore==Matter.Titanium) return Beach(world,random,out site);
            float best=0;
            int seen=0;
            for(int t=0;t<60000 && seen<26;t++)
            {
                double x=(random.NextDouble()-.5)*.9*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                if(OceanWorld.IntactHeight(world,x,z,1000)<2) continue;
                if(SolarSystem.Surface(world,x/R,z/R,20,BinarySystem.Time).Direction.y is <.38f or >.86f) continue;
                Strata.Near(world,x,z,main?2500:900,near);
                foreach(var lode in near)
                {
                    if(lode.ore!=ore || lode.show<1 || Span(world,lode)<=0 || (lode.reach>200 || lode.half>45)!=main) continue;
                    for(float u=-.6f;u<=.61f;u+=.15f)
                    {
                        var (ox,oz,y,thickness)=Meet(world,lode,u*(lode.form==Form.Sheet?lode.reach:0));
                        if(y<2.5f || thickness<.6f*lode.half && lode.form==Form.Sheet) continue;
                        float swell=.5f+.5f*Mathf.Sin(u*lode.reach*.21f/Mathf.Max(1,lode.reach/68)+lode.seed*13)*Mathf.Sin(u*lode.reach*.083f+lode.seed*31);
                        float gx=OceanWorld.IntactHeight(world,ox+8,oz,0)-OceanWorld.IntactHeight(world,ox-8,oz,0), gz=OceanWorld.IntactHeight(world,ox,oz+8,0)-OceanWorld.IntactHeight(world,ox,oz-8,0);
                        float slope=Mathf.Sqrt(gx*gx+gz*gz)/16;
                        float score=(1+Mathf.Min(thickness,main?60:3))*(.3f+swell)*(.6f+Mathf.Min(slope,.12f)*4)*(slope>.20f?.25f:1)*(y<6?.3f:1);
                        if(forDig) score=thickness/(.02f+slope);
                        if(score<=best) continue;
                        for(int k=0;k<48;k++)
                        {
                            float a=k*.26f, r=46+k*1.6f;
                            double sx=Math.Round(ox+Math.Cos(a)*r), sz=Math.Round(oz+Math.Sin(a)*r);
                            LandingSite berth=default;
                            if(forDig)
                            {
                                sx=4*Math.Round(sx/4);
                                sz=4*Math.Round(sz/4);
                                if(!LandingSite.Survey(world,(int)sx,(int)sz,OceanWorld.Height(sx,sz),out berth,out _)) continue;
                            }
                            if(!OceanWorld.TryLand(world,sx,sz,out float deck,out var up) || up.y<.991f || deck<1.5f) continue;
                            bool level=true;
                            for(int c=0;c<8;c++) level&=Mathf.Abs(OceanWorld.IntactHeight(world,sx+15*Math.Cos(c*.785),sz+15*Math.Sin(c*.785),0)-OceanWorld.IntactHeight(world,sx,sz,0))<2.2f;
                            if(!level) continue;
                            lode.Axes(out var along,out _);
                            best=score;
                            site=new Site { world=world, x=ox, z=oz, height=y, width=thickness, shipX=sx, shipZ=sz, deck=deck, strike=along, lode=lode, berth=berth,
                                label=$"{OceanWorld.Name(world).ToLowerInvariant()}-{wanted.ToLowerInvariant()}{(main?"-main":"")}",
                                text=FormattableString.Invariant($"{Ore.Of(ore).Name} on {OceanWorld.Name(world)} at latitude {ox/R*180/Math.PI:F4} longitude {oz/R*180/Math.PI:F4}, {y:F0} m above the sea, {2*thickness:F1} m wide at the surface, reach {lode.reach:F0} m, {lode.down:F0} m down the dip of {degrees(acos(lode.normal.y)):F0} degrees, slope {slope:F2}, grade {lode.Grade(default,.5f):F2}") };
                            break;
                        }
                    }
                    seen++;
                }
            }
            Say($"site {(best>0?site.text:$"none for {ore} on {OceanWorld.Name(world)}")}, {seen} bodies looked at");
            return best>0;
        }

        // A block of ground lifted out whole, with the land on top, the real
        // field on its cut faces and the hard tip standing on it.
        public static GameObject Cut(Site site,Vector3 at,Quaternion turn,Shader shader,out Vector3 size,out Vector3 tip)
        {
            var lode=(Lode)site.lode;
            lode.Axes(out var along,out _);
            // x runs across the body and z along its strike.
            var a=new double2(along.z,-along.x); var b=new double2(along.x,along.z);
            float wide=lode.form==Form.Sheet?Mathf.Clamp(lode.down*1.25f,60,420):lode.reach*2.3f, deep=lode.form==Form.Sheet?lode.down*1.32f:Mathf.Max(lode.half*2.2f,lode.down*1.05f);
            float thick=wide*.42f;
            size=new Vector3(wide,deep,thick);
            // Look along the strike and keep the dip in the picture.
            float shift=lode.form==Form.Sheet?Mathf.Sign(math.dot(new float2(lode.normal.x,lode.normal.z),(float2)a))*wide*.16f:0;
            tip=new Vector3(-shift,0,0);
            (double x,double z) Place(float u,float w) => (site.x+a.x*(u+shift)+b.x*w,site.z+a.y*(u+shift)+b.y*w);
            float Top(float u,float w) { var (x,z)=Place(u,w); return OceanWorld.IntactHeight(site.world,x,z,0)-site.height; }
            Color Paint(float u,float y,float w)
            {
                var (x,z)=Place(u,w);
                float depth=Top(u,w)-y, h=site.height+y;
                if(depth<0) return default;
                var p=new float3((float)(x-lode.x),h-lode.y,(float)(z-lode.z));
                float grain=.86f+.28f*Mathf.PerlinNoise(u*.9f+y*.13f+40,y*2.3f+w+90), bed=Mathf.PerlinNoise(3.1f,(y*26/deep+u*2.4f/wide+1.6f*Mathf.PerlinNoise(u*3/wide+9,y*3/deep+w*3/wide+7))+50);
                var rock=Color.Lerp(new Color(.33f,.335f,.33f),new Color(.45f,.43f,.39f),bed)*grain;
                if(lode.Holds(p,depth))
                {
                    float grade=lode.Grade(p,depth);
                    var ink=(Color)Ink[lode.ore];
                    return Color.Lerp(ink*.45f,ink,Mathf.Clamp01(.15f+1.3f*grade))*grain;
                }
                if(lode.form==Form.Sheet && Mathf.Abs(lode.Across(p,out float t))<t+.5f+.05f*wide*.1f && t>.05f) rock=Color.Lerp(rock,new Color(.50f,.24f,.11f)*grain,.6f*Mathf.Clamp01(1-depth/(deep*.35f)));
                float loose=Mathf.Max(wide*.006f,.8f);
                if(depth<loose) return Color.Lerp(new Color(.30f,.21f,.13f),new Color(.50f,.38f,.24f),depth/loose)*grain;
                return rock;
            }
            float mark=deep>400?100:10;
            Color Ruled(float u,float y)
            {
                float depth=Top(u,0)-y, edge=(u/wide+.5f)*wide;
                if(edge<wide*.030f && depth>0 && Mathf.Abs(depth/mark-Mathf.Round(depth/mark))*mark<deep*.0022f) return new Color(.96f,.95f,.9f);
                return Paint(u,y,0);
            }
            var block=new GameObject("Cut");
            block.transform.SetPositionAndRotation(at,turn);
            void Face(string name,int nx,int ny,Func<float,float,Vector3> point,Func<float,float,Color> colour,int px,int py)
            {
                var part=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
                part.transform.SetParent(block.transform,false);
                var v=new Vector3[(nx+1)*(ny+1)]; var uv=new Vector2[v.Length]; var tris=new List<int>();
                for(int j=0;j<=ny;j++) for(int i=0;i<=nx;i++)
                {
                    v[j*(nx+1)+i]=point(i/(float)nx,j/(float)ny); uv[j*(nx+1)+i]=new Vector2(i/(float)nx,j/(float)ny);
                    if(i==0||j==0) continue;
                    int k=j*(nx+1)+i;
                    tris.AddRange(new[]{k-nx-2,k-1,k,k-nx-2,k,k-nx-1});
                }
                var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,vertices=v,uv=uv,triangles=tris.ToArray()};
                mesh.RecalculateNormals();
                part.GetComponent<MeshFilter>().sharedMesh=mesh;
                var image=new Texture2D(px,py,TextureFormat.RGBA32,true){anisoLevel=8};
                var pixels=new Color[px*py];
                for(int j=0;j<py;j++) for(int i=0;i<px;i++) pixels[j*px+i]=colour((i+.5f)/px,(j+.5f)/py);
                image.SetPixels(pixels);
                image.Apply();
                var skin=new Material(shader);
                skin.SetTexture("_BaseMap",image);
                skin.SetFloat("_Smoothness",.12f);
                part.GetComponent<MeshRenderer>().sharedMaterial=skin;
            }
            // The body plunges, so take the slab through the outcrop itself.
            Face("Front",160,40,(s,t)=>{ float u=(s-.5f)*wide; return new Vector3(u,Mathf.Lerp(-deep,Top(u,0),t),0); },
                (s,t)=>{ float u=(s-.5f)*wide; return Ruled(u,Mathf.Lerp(-deep,Top(u,0),t)); },1536,Mathf.Clamp((int)(1536*deep/wide),256,1536));
            foreach(int side in new[]{1,-1})
                Face("Side",80,40,(s,t)=>{ float w=(side>0?s:1-s)*thick, u=side*wide*.5f; return new Vector3(u,Mathf.Lerp(-deep,Top(u,w),t),w); },
                    (s,t)=>{ float w=(side>0?s:1-s)*thick, u=side*wide*.5f; return Paint(u,Mathf.Lerp(-deep,Top(u,w),t),w); },640,768);
            var turf=OceanWorld.Biome(site.world)==1?new Color(.52f,.30f,.17f):new Color(.27f,.34f,.15f);
            Face("Land",160,80,(s,t)=>new Vector3((s-.5f)*wide,Top((s-.5f)*wide,t*thick),t*thick),(s,t)=>
            {
                float u=(s-.5f)*wide, w=t*thick, y=Top(u,w);
                var c=Paint(u,y-.05f,w);
                bool ore=lode.Holds(new float3((float)(Place(u,w).x-lode.x),site.height+y-.4f-lode.y,(float)(Place(u,w).z-lode.z)),.4f);
                return ore?c:Color.Lerp(turf,c,.25f)*(.8f+.4f*Mathf.PerlinNoise(u*.7f+50,w*.7f+50));
            },1024,512);
            // The rib itself, as the tile builder would stand it here.
            if(lode.form==Form.Sheet && lode.rise>0 && lode.half<4)
            {
                var stones=new ShoreBuilder.Geometry(streamed:true);
                uint state=Strata.Hash((uint)(lode.seed*16777216),7);
                for(float w=0;w<thick;w+=Mathf.Max(1.1f,lode.half*1.4f))
                {
                    float best=0, bu=0;
                    for(float u=-wide*.5f;u<wide*.5f;u+=.15f)
                    {
                        var (x,z)=Place(u,w);
                        var p=new float3((float)(x-lode.x),site.height+Top(u,w)-.2f-lode.y,(float)(z-lode.z));
                        if(math.abs(lode.Across(p,out float t))<t && t-math.abs(lode.Across(p,out _))>best) { best=t-math.abs(lode.Across(p,out _)); bu=u; }
                    }
                    if(best<=0) continue;
                    float tall=lode.rise*(.35f+1.1f*Strata.Draw(ref state));
                    stones.Shard(ref state,new Vector3(bu,Top(bu,w)+tall*.35f,w),Vector3.right*Mathf.Max(.25f,best),Vector3.up*tall*.65f,Vector3.forward*Mathf.Max(.8f,lode.half*.9f),10,.42f,1,0,0,Vector3.up,null);
                }
                if(stones.Count>0)
                {
                    var mesh=new Mesh();
                    stones.Fill(mesh);
                    var rib=new GameObject("Rib",typeof(MeshFilter),typeof(MeshRenderer));
                    rib.transform.SetParent(block.transform,false);
                    rib.GetComponent<MeshFilter>().sharedMesh=mesh;
                    var skin=new Material(shader);
                    skin.SetColor("_BaseColor",Color.Lerp(Ink[lode.ore],new Color(.6f,.5f,.4f),.25f));
                    skin.SetFloat("_Smoothness",.2f);
                    rib.GetComponent<MeshRenderer>().sharedMaterial=skin;
                }
            }
            // Volume above and below the land, by counting small cubes.
            int below=0,above=0;
            for(int i=0;i<90;i++) for(int j=0;j<(lode.form==Form.Pipe?45:90);j++) for(int k=0;k<90;k++)
            {
                float3 q=lode.form==Form.Sheet?default:new float3((i/45f-1)*lode.reach,(j/45f-1)*Mathf.Max(lode.half,lode.down),(k/45f-1)*lode.reach);
                if(lode.form==Form.Sheet)
                {
                    lode.Axes(out var e,out var d);
                    q=e*((i/45f-1)*lode.reach)+d*((j/45f-1)*lode.down);
                    float bend=-lode.Across(q,out float t);
                    if(k/90f*lode.half*1.2f>t) continue;
                    q+=lode.normal*bend;
                }
                else if(!lode.Holds(q,1)) continue;
                if(lode.y+q.y>OceanWorld.IntactHeight(site.world,lode.x+q.x,lode.z+q.z,60)) above++; else below++;
            }
            Say($"cut {site.label}: {wide:F0} m wide, {deep:F0} m deep. {100f*below/Math.Max(1,below+above):F1}% of the body lies below today's land and {100f*above/Math.Max(1,below+above):F1}% has worn away. A standing rib {lode.rise:F1} m high is {100*lode.rise/Math.Max(1,lode.down*Mathf.Abs(Mathf.Sin(Mathf.Acos(lode.normal.y)))):F1}% of its height");
            return block;
        }
    }
}
#endif
