#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public static partial class RunChecks
    {
        // An animal sees with the head that is drawn. Pose the body of each one in a
        // living herd and lay a ruler along its nose.
        [EcologyCheck]
        static void Heads(Expedition game)
        {
            for(int species=0;species<=FaunaPopulation.Riftstalker;species++)
            {
                using var plain=new Plain(game,species==4?0:species);
                var field=plain.Field;
                var build=FaunaBuild.All[species];
                using var rig=new FaunaRig(build);
                rig.MeshAt(0);
                var bones=rig.Skeleton;
                Vector3 skull=Array.Find(bones,b=>b.Name=="head").Pivot,eye=Array.Find(bones,b=>b.Name=="eyeL").Pivot;
                FaunaField.Director=(herd,now)=>herd==77?null:new HerdPlan{Herd=herd,Species=species,Seats=7,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
                if(species==4) field.Put(77,species,0,plain.East,plain.North,1,false,.5f,-1,hungry:true);
                else Family(field,920,species,plain.East,plain.North);
                var bodies=new Dictionary<uint,FaunaMotion>();
                List<float> aside=new(),high=new();
                float widest=0;
                string worst="";
                for(int i=0;i<240/Step;i++)
                {
                    float t=i*Step;
                    // Someone walks up for the last minute, so that heads come up and turn.
                    if(t>170) plain.Person(Mathf.Max(20,90-1.4f*(t-170)),8);
                    Advance(field,920,77);
                    for(int j=0;j<field.Count;j++)
                    {
                        var p=field[j];
                        if(!bodies.TryGetValue(p.Id,out var body)) bodies[p.Id]=body=new FaunaMotion(bones,build,p.Id);
                        body.Advance(in p,t);
                        if(t<3) continue;
                        var nose=body.Posed("head",skull+Vector3.forward)-body.Posed("head",skull);
                        float drawn=Mathf.Atan2(nose.x,nose.z)*Mathf.Rad2Deg,off=Mathf.Abs(Mathf.DeltaAngle(drawn,p.Gaze.Turn));
                        aside.Add(off);
                        high.Add(Mathf.Abs(body.Posed("eyeL",eye).y*p.Scale-FaunaSight.Eye(in p)));
                        widest=Mathf.Max(widest,Mathf.Abs(drawn));
                        if(off>30 && worst=="") worst=$", first beyond 30 at {t:F1} s in {p.Act} {p.ActAge:F1}: drawn {drawn:F0}, seen {p.Gaze.Turn:F0}, attention {p.Attention:F2}, graze {p.Graze:F1}";
                    }
                }
                aside.Sort(); high.Sort();
                float At(List<float> list,float share) => list[(int)(share*(list.Count-1))];
                Expect(At(aside,.5f)<5 && At(aside,.95f)<16 && At(high,.5f)<.2f,FormattableString.Invariant(
                    $"{build.Name} sees where its drawn nose points: off by {At(aside,.5f):F1} degrees, 95% within {At(aside,.95f):F1}, heads turn up to {widest:F0}; eyes off by {At(high,.5f)*100:F0} cm in height, 95% within {At(high,.95f)*100:F0}{worst}"));
                FaunaField.Director=null;
            }
        }

        // The field of view as numbers: how much of the round, and what a lowered head costs.
        [EcologyCheck]
        static void Eyes()
        {
            var rows=new List<string>();
            foreach(int species in new[]{0,1,2,3,4,5,7})
            {
                var p=new FaunaContact{Species=species,Scale=1};
                p.Gaze.Facing=Vector2.up;
                int seen=0,still=0,grazing=0;
                float ahead=FaunaSight.See(in p,Vector2.up*10,1);
                for(int i=0;i<360;i++)
                {
                    var at=Toward((i+.5f)*Mathf.Deg2Rad)*10;
                    p.Gaze.Bow=0;
                    if(FaunaSight.See(in p,at,1)>0) seen++;
                    if(FaunaSight.See(in p,at,0)>.02f) still++;
                    p.Gaze.Bow=1;
                    if(FaunaSight.See(in p,at,1)>0) grazing++;
                }
                var sight=FaunaTemper.Of(species).Sight;
                rows.Add($"{FaunaBuild.All[species].Name} {seen}, {still} for what keeps still, {grazing} head down");
                Expect(Mathf.Abs(seen-2*sight.wide)<=2 && still<seen && ahead==1 && (species==4?seen<=180:seen is >=270 and <=320 && grazing<seen-30),$"{FaunaBuild.All[species].Name} takes in {seen} degrees");
            }
            Debug.Log("SIGHT fields in degrees: "+string.Join("; ",rows));
        }

        // Straight behind the nose there is nothing to see. Without a sound, a scent or
        // a touch he may come as close as he likes. Ahead of it he may not.
        [EcologyCheck]
        static void Blind(Expedition game)
        {
            foreach(int species in new[]{0,1,2,3,4})
            {
                using var plain=new Plain(game,species==4?0:species);
                var field=plain.Field;
                Blow(game,Vector2.zero);
                field.Put(921,species,0,plain.East,plain.North,.7f,false,.5f,-1);
                for(int i=0;i<40;i++) Advance(field,921);
                float behind=0,ahead=1,heard=1;
                for(float d=1.6f;d<.95f*FaunaTemper.Of(species).Leave;d+=.4f)
                {
                    for(int k=-2;k<=2;k++) behind=Mathf.Max(behind,field.Alarming(0,Mathf.PI+k*.1f,d,0,false));
                    ahead=Mathf.Min(ahead,field.Alarming(0,.4f,d,0,false));
                    heard=Mathf.Min(heard,field.Alarming(0,Mathf.PI,d,d*4/FaunaTemper.Of(species).Ear,false));
                }
                // Someone up on a wall is not at its heels.
                float wall=field.Alarming(0,Mathf.PI,.8f,1,false,12),touch=field.Alarming(0,Mathf.PI,.8f,0,false);
                Expect(wall==0 && touch>=1,$"{FaunaBuild.All[species].Name} minds a touch ({touch:F2}), not someone 12 m above it ({wall:F2})");
                Expect(behind==0 && ahead>=1 && heard>=1,$"{FaunaBuild.All[species].Name} knows nothing of a silent walker at its back ({behind:F2}), runs from him ahead ({ahead:F2}) and from a noise at its heels ({heard:F2})");
            }
        }

        // At one pace, distance and gaze a Lowmane runs from a walker who comes at it and
        // only watches one who goes past. The others run from both.
        [EcologyCheck]
        static void Passing(Expedition game)
        {
            foreach(int species in new[]{0,FaunaKinds.Lowmane})
            {
                bool lowmane=species==FaunaKinds.Lowmane;
                string name=FaunaBuild.All[species].Name;
                using var plain=new Plain(game,lowmane?2:species);
                var field=plain.Field;
                Blow(game,Vector2.zero);
                field.Put(923,species,0,plain.East,plain.North,.7f,false,.5f,-1);
                for(int i=0;i<40;i++) Advance(field,923);
                float at=.75f*FaunaTemper.Of(species).Leave;
                float direct=field.Meeting(0,at,0,2,0,0),past=field.Meeting(0,at,PI/2,2,0,0),away=field.Meeting(0,at,PI,2,0,0);
                Expect(direct>=1 && (lowmane?past>=FaunaField.Stare && past<1 && away<1:past>=1 && away>=1),
                    FormattableString.Invariant($"{name} at {at:F1} m: straight in {direct:F2}, past {past:F2}, away {away:F2}"));
                // Who stops is judged by the way he came. Who was never seen to walk counts as coming.
                float close=.55f*FaunaTemper.Of(species).Leave;
                float halted=field.Meeting(0,close,0,2,4,0),paused=field.Meeting(0,close,PI/2,2,4,0),first=field.Meeting(0,close,0,0,1,0);
                Expect(halted>=1 && first>=1 && (lowmane?paused>=FaunaField.Stare && paused<1:paused>=1),
                    FormattableString.Invariant($"{name} at {close:F1} m: stopped on the way in {halted:F2}, on the way past {paused:F2}, first seen standing {first:F2}"));
                float blind=field.Meeting(0,close,0,2,0,PI);
                Expect(blind==0,FormattableString.Invariant($"{name} does not see him come from behind ({blind:F2})"));
            }
            // The same with eyes, lines of sight and minds at work.
            using(var plain=new Plain(game,2))
            {
                const int species=FaunaKinds.Lowmane,tries=12;
                var field=plain.Field;
                FaunaField.Director=(herd,now)=>new HerdPlan{Herd=herd,Species=species,Seats=1,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
                var ran=new int[2];
                var looked=new int[2];
                foreach(int past in new[]{0,1})
                    for(int k=0;k<tries;k++)
                    {
                        field.Fresh();
                        plain.Person(-300,0);
                        Blow(game,Vector2.zero);
                        field.Put(924,species,0,plain.East,plain.North,.5f*k,k%2==0,.35f+.02f*k,-1);
                        for(int i=0;i<(12+k)/Step;i++) Advance(field,924);
                        var nose=field[0].Direction;
                        Vector2 ahead=nose.normalized,side=new(ahead.y,-ahead.x);
                        double e=field[0].East-plain.East,n=field[0].North-plain.North;
                        bool run=false,look=false;
                        for(float s=-45;s<(past==1?45:-3) && !run;s+=1.4f*Step)
                        {
                            var w=past==1?17*ahead+s*side:-s*ahead;
                            plain.Person(e+w.x,n+w.y);
                            Advance(field,924);
                            look|=field[0].Notice!=Vector2.zero;
                            run=field[0].Running;
                        }
                        if(run) ran[past]++;
                        if(look) looked[past]++;
                    }
                Expect(ran[0]==tries && ran[1]==0 && looked[1]>=tries/2,$"Lowmane, {tries} walks each: {ran[0]} run from one who walks in, {ran[1]} from one who passes at 17 m, {looked[1]} look at him");
            }
        }

        // One of a crew hides behind a bank close by and must not cloak another, who
        // walks in over the open ground.
        [EcologyCheck]
        static void Cloak(Expedition game)
        {
            for(int species=0;species<4;species++)
            {
                using var plain=new Plain(game,species);
                var field=plain.Field;
                var temper=FaunaTemper.Of(species);
                FaunaField.Director=(herd,now)=>new HerdPlan{Herd=herd,Species=species,Seats=1,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
                Blow(game,Vector2.zero);
                var leaves=new float[2];
                foreach(bool mate in new[]{false,true})
                {
                    var all=new List<float>();
                    for(int k=0;k<12;k++)
                    {
                        field.Fresh();
                        plain.Person(-300,0);
                        field.Put(922,species,0,plain.East,plain.North,0,k%2==0,.35f+.02f*k,-1);
                        for(int i=0;i<(12+k)/Step;i++) Advance(field,922);
                        float head=Atan2(field[0].Direction.x,field[0].Direction.y),hide=Min(16,.9f*temper.Leave),leave=0;
                        Vector2 there=Toward(head-.9f)*hide,way=Toward(head+.9f);
                        double be=field[0].East+.6*there.x,bn=field[0].North+.6*there.y;
                        OceanWorld.FloorProbe=(double x,double z,out float y)=>{ y=9+(mate && (x-be)*(x-be)+(z-bn)*(z-bn)<1.9*1.9?4:0); return true; };
                        for(float d=1.4f*temper.Look;d>1.6f && leave==0;d-=1.6f*Step)
                        {
                            plain.Person(field[0].East-plain.East+way.x*d,field[0].North-plain.North+way.y*d);
                            // He keeps the bank between them while it wanders.
                            var past=new Vector2((float)(be-field[0].East),(float)(bn-field[0].North)).normalized*(.4f*hide);
                            if(mate) field.Beside(new FaunaCue{Kind=FaunaCueKind.Person,East=be+past.x,North=bn+past.y,Height=10,Loud=.01f,Id=9});
                            Advance(field,922);
                            if(field[0].Running || field[0].Act==FaunaAct.Ring) leave=d;
                        }
                        all.Add(leave);
                    }
                    leaves[mate?1:0]=Middle(all);
                }
                Expect(leaves[1]>.85f*leaves[0],FormattableString.Invariant($"{FaunaBuild.All[species].Name} runs from a walker at {leaves[0]:F1} m, and at {leaves[1]:F1} m when his mate hides close by"));
                FaunaField.Director=null;
            }
        }

        // What all the senses of a full field cost in a tick, with a person in the
        // middle of it, a machine beside him and two hunters about.
        [EcologyCheck]
        static void Price(Expedition game)
        {
            using var plain=new Plain(game,0);
            var field=plain.Field;
            FaunaField.Director=(herd,now)=>herd is 77 or 78?null:new HerdPlan{Herd=herd,Species=0,Seats=12,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East+(herd%2==0?70:-70),North=plain.North+(herd<942?70:-70)};
            for(uint k=0;k<4;k++) Family(field,940+k,0,plain.East+(k%2==0?70:-70),plain.North+(k<2?70:-70),k<2?12:11,2);
            field.Put(77,FaunaPopulation.Riftstalker,0,plain.East+110,plain.North,4.7f,false,.5f,-1,hungry:true);
            field.Put(78,FaunaPopulation.Riftstalker,0,plain.East-110,plain.North,1.5f,false,.5f,-1,hungry:true);
            for(int i=0;i<100;i++) Advance(field,940,941,942,943,77,78);
            var spent=new List<double>();
            var parts=new double[4];
            for(int i=0;i<4000;i++)
            {
                plain.Person(20*Math.Sin(i*.003),20*Math.Cos(i*.003));
                Advance(field,940,941,942,943,77,78);
                spent.Add(field.SensePrice(Step,parts));
            }
            spent.Sort();
            Debug.Log(FormattableString.Invariant($"SIGHT price of the senses of {field.Count} animals: median {spent[2000]*1000:F1} us a tick, ninetieth {spent[3600]*1000:F1}, least tenth {spent[400]*1000:F1}, mean of senses {parts[0]/4:F1}, hunters {parts[1]/4:F1}, company {parts[2]/4:F1}, heads {parts[3]/4:F1}"));
            FaunaField.Director=null;
        }

        // The sketched herds and the living ones over the same forest, for a day's half hour.
        [EcologyCheck]
        static IEnumerator Woods(Expedition game)
        {
            int original=OceanWorld.World;
            double epoch=BinarySystem.Time;
            foreach(int world in new[]{0,2})
            {
                OceanWorld.World=world;
                game.enabled=false;
                foreach(var step in Visit(game,world,LifeStation.Feed,200)) yield return step;
                var plants=game.weather.GetComponent<FloraField>();
                int sketched=0,caught=0,living=0,stuck=0;
                for(int i=0;i<1500/Step;i++)
                {
                    BinarySystem.Advance(Step);
                    game.Fauna.Tick(Step,false);
                    if(i%4000==0) yield return null;
                    if(i%20!=0) continue;
                    game.Fauna.Trunks(plants,ref sketched,ref caught,ref living,ref stuck);
                }
                Expect(caught<=.002f*sketched && stuck<=.001f*living,$"{OceanWorld.Name(world)}: {caught} of {sketched} looks at a sketched figure and {stuck} of {living} at a living one find it in a trunk");
            }
            // Leave the ship where the other checks expect it.
            OceanWorld.World=original;
            BinarySystem.Reset(epoch);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            game.enabled=true;
        }
    }

    public sealed partial class FaunaField
    {
        // Someone who moves about: the one cue is written over, not called out again.
        internal void Beside(in FaunaCue cue) => heard[0]=cue;

        // How much a person there would mean to it: at an angle off its nose, so many
        // metres away, as loud as that, with a clear line between them.
        internal float Alarming(int index,float angle,float metres,float loud,bool known,float up=0)
        {
            ref var a=ref animals[index];
            a.pose.Gaze.Bow=a.pose.Gaze.Shut=0;
            var nose=a.pose.Gaze.Facing;
            var at=Bearing(Atan2(nose.x,nose.y)+angle)*metres;
            cueCount=1;
            cues[0]=new FaunaCue{Kind=FaunaCueKind.Person,East=a.pose.East+at.x,North=a.pose.North+at.y,Height=a.ground+up+1.5f,Loud=loud,Id=1};
            bearers[0]=new Bearer{reach=1,stir=1};
            (a.mind.cue,a.mind.seen,a.mind.known)=(1,true,known?1:0);
            return Level(in a,0,out _);
        }

        // What somebody means to it who has walked for so many seconds, at an angle off
        // the straight way in, to a place so far away, and then stood there. No sound.
        internal float Meeting(int index,float metres,float off,float walked,float stood,float angle)
        {
            ref var a=ref animals[index];
            a.pose.Gaze.Bow=a.pose.Gaze.Shut=0;
            var nose=a.pose.Gaze.Facing;
            float bearing=Atan2(nose.x,nose.y)+angle;
            var at=Bearing(bearing)*metres;
            var way=Bearing(bearing+PI+off)*1.4f;
            const float dt=.05f;
            known[0]=default;
            for(float t=-walked;t<=stood;t+=dt)
            {
                cueCount=0;
                var w=at+way*Min(t,0);
                Person(0,Relative(a.pose.East+w.x,a.pose.North+w.y,a.ground),false,FaunaCueKind.Person,1,dt);
            }
            cues[0].Loud=0;
            (a.mind.cue,a.mind.seen,a.mind.known)=(1,true,0);
            return Level(in a,0,out _);
        }

        internal double SensePrice(float dt,double[] parts)
        {
            double last=0;
            void Lap(int part) { double now=watch.Elapsed.TotalMilliseconds; parts[part]+=now-last; last=now; }
            watch.Restart();
            Sense(dt);
            Lap(0);
            PerceiveHunters(dt);
            Lap(1);
            herd.Prepare(this,dt);
            Lap(2);
            var beat=new FaunaBeat(LifeClock.Now,dt);
            for(int i=0;i<Count;i++) FaunaSight.Advance(ref animals[i].pose,animals[i].heading,Night,in beat);
            Lap(3);
            return last;
        }
        readonly System.Diagnostics.Stopwatch watch=new();

        internal void Trunks(FloraField plants,ref int sketched,ref int caught,ref int living,ref int stuck)
        {
            foreach(var b in troupes)
                for(int s=0;s<b.home.seats && !b.acts && b.known;s++)
                    if(b.alive[s] && b.firm[s]) { sketched++; if(plants.Stem(b.east[s],b.north[s],.3f*b.figure[s].Scale,out _,out _)) caught++; }
            for(int i=0;i<Count;i++) { living++; if(plants.Stem(animals[i].pose.East,animals[i].pose.North,.3f*animals[i].pose.Scale,out _,out _)) stuck++; }
        }
    }
}
#endif
