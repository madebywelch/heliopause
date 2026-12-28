#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Counted meetings on three worlds. Nothing here knows how an animal sees,
    // so an older build can run the same trials and be compared.
    public static partial class RunChecks
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        // The wind at the ground, in metres a second towards the east and north.
        static void Blow(Expedition game,Vector2 wind)
        {
            var air=game.weather.Airflow;
            object now=air.Conditions;
            now.GetType().GetField("SurfaceWind",Any).SetValue(now,new Vector3(wind.x,0,wind.y));
            typeof(Squall).GetProperty("Conditions",Any).SetValue(air,now);
        }

        static void Crouch(Expedition game,bool low) =>
            typeof(Footing).GetField("stance",Any).SetValue(game.Feet,low?1f:0f);

        static Vector2 Toward(float angle) => new(Mathf.Sin(angle),Mathf.Cos(angle));
        static float Middle(List<float> list) { list.Sort(); return list.Count==0?float.NaN:list[list.Count/2]; }

        // One grazer alone, and a person who keeps to one side of it while he
        // closes in at the pace of the suit.
        [EcologyCheck]
        static void Stalks(Expedition game)
        {
            const int tries=10;
            string[] sides={"behind","side","front"};
            for(int species=0;species<3;species++)
            {
                using var plain=new Plain(game,species);
                var field=plain.Field;
                FaunaField.Director=(herd,now)=>new HerdPlan{Herd=herd,Species=species,Seats=1,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
                for(int side=0;side<3;side++)
                foreach(bool low in new[]{false,true})
                foreach(bool scent in new[]{false,true})
                {
                    var random=new System.Random(700+species);
                    List<float> looks=new(),leaves=new();
                    int touched=0;
                    for(int k=0;k<tries;k++)
                    {
                        field.Fresh();
                        Crouch(game,low);
                        plain.Person(-300,0);
                        Blow(game,Vector2.zero);
                        field.Put(910,species,0,plain.East,plain.North,6.28f*(float)random.NextDouble(),k%2==0,.35f+.03f*k,-1);
                        for(int i=0;i<(12+k)/Step;i++) Advance(field,910);
                        float pace=low?1.45f:2.65f,d=Mathf.Min(65,1.5f*FaunaTemper.Of(species).Look),look=0,leave=0;
                        float Wanted() => Mathf.Atan2(field[0].Direction.x,field[0].Direction.y)+(side==0?Mathf.PI:side==1?(k%2==0?1:-1)*Mathf.PI/2:0);
                        float at=Wanted();
                        while(d>1.5f && leave==0)
                        {
                            float turn=Mathf.Clamp(Mathf.DeltaAngle(at*Mathf.Rad2Deg,Wanted()*Mathf.Rad2Deg)*Mathf.Deg2Rad*d,-.6f*pace*Step,.6f*pace*Step);
                            at+=turn/d;
                            d-=Mathf.Sqrt(pace*pace*Step*Step-turn*turn);
                            var from=Toward(at);
                            Blow(game,from*(scent?-4:4));
                            plain.Person(field[0].East-plain.East+from.x*d,field[0].North-plain.North+from.y*d);
                            Advance(field,910);
                            if(look==0 && field[0].Notice!=Vector2.zero) look=d;
                            if(field[0].Running || field[0].Act==FaunaAct.Ring) leave=d;
                        }
                        looks.Add(look);
                        leaves.Add(leave);
                        if(leave==0) touched++;
                    }
                    Debug.Log(FormattableString.Invariant($"SIGHT person {OceanWorld.Name(species)} {FaunaBuild.All[species].Name} {sides[side],-6} {(low?"crouched":"upright "),-8} {(scent?"wind carries scent":"wind in his face  ")}: looks up at {Middle(looks):F1} m, leaves at {Middle(leaves):F1} m ({leaves[0]:F1} to {leaves[^1]:F1}), {touched} of {tries} touched"));
                }
                FaunaField.Director=null;
            }
            Crouch(game,false);
        }

        // Her mark stands with one other a little way off. She begins at the same
        // distance, in front of it or behind it, without any wind.
        [EcologyCheck]
        static void Ambushes(Expedition game)
        {
            const int tries=40;
            for(int species=0;species<3;species++)
            foreach(bool front in new[]{false,true})
            {
                using var plain=new Plain(game,species);
                var field=plain.Field;
                FaunaField.Director=(herd,now)=>herd==77?null:new HerdPlan{Herd=herd,Species=species,Seats=2,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
                Blow(game,Vector2.zero);
                var random=new System.Random(800+species);
                int kills=0,rushes=0,seen=0;
                List<float> noticed=new(),sprung=new();
                for(int k=0;k<tries;k++)
                {
                    field.Fresh();
                    plain.Person(-300,0);
                    float heading=6.28f*(float)random.NextDouble();
                    field.Put(911,species,0,plain.East,plain.North,heading,false,.5f,-1);
                    var far=Toward(heading+1.57f)*13;
                    field.Put(911,species,1,plain.East+far.x,plain.North+far.y,heading,true,.4f,-1);
                    for(int i=0;i<10/Step;i++) Advance(field,911);
                    var p=field[Find(field,FaunaPopulation.Identity(911,0,0))];
                    float way=Mathf.Atan2(p.Direction.x,p.Direction.y)+(front?0:Mathf.PI);
                    var at=Toward(way)*24;
                    uint hunter=field.Put(77,FaunaPopulation.Riftstalker,0,p.East+at.x,p.North+at.y,way+Mathf.PI,false,.45f,-1,hungry:true);
                    float look=0,spring=0;
                    for(int i=0;i<150/Step;i++)
                    {
                        Advance(field,911,77);
                        int h=Find(field,hunter);
                        if(h<0) break;
                        float near=float.MaxValue;
                        bool ran=false;
                        for(int j=0;j<field.Count;j++)
                        {
                            if(j==h) continue;
                            near=Mathf.Min(near,Vector2.Distance(default,new Vector2((float)(field[j].East-field[h].East),(float)(field[j].North-field[h].North))));
                            ran|=field[j].Running;
                        }
                        if(spring==0 && field[h].Hunt==HuntPhase.Pursuing) spring=near;
                        if(look==0 && ran) look=near;
                        if(look>0 && spring==0 || field.PredationCount>0 || spring>0 && field[h].Hunt==HuntPhase.Retreating) break;
                    }
                    if(look>0 && spring==0) seen++;
                    if(spring>0) { rushes++; sprung.Add(spring); }
                    if(look>0) noticed.Add(look);
                    if(field.PredationCount>0) kills++;
                }
                Debug.Log(FormattableString.Invariant($"SIGHT hunter {OceanWorld.Name(species)} {FaunaBuild.All[species].Name} from {(front?"the front":"behind   ")}: {tries} hunts, seen in time {seen}, rushes {rushes} from {Middle(sprung):F1} m, they run at {Middle(noticed):F1} m, kills {kills}"));
                FaunaField.Director=null;
            }
        }

        // One stands at the edge and is the only one that can see the person. The
        // others stand in a string behind it, the last two out of earshot. He stands a
        // little to one side of its nose, for a brief moment or for good.
        [EcologyCheck]
        static void Witness(Expedition game)
        {
            const int tries=40;
            float[] place={0,15,20,25,30,35,45,80,90};
            foreach(bool brief in new[]{false,true})
            for(int species=0;species<3;species++)
            {
                using var plain=new Plain(game,species);
                var field=plain.Field;
                var temper=FaunaTemper.Of(species);
                FaunaField.Director=(herd,now)=>new HerdPlan{Herd=herd,Species=species,Seats=9,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East+25,North=plain.North};
                Blow(game,Vector2.zero);
                var random=new System.Random(900+species);
                var spread=new List<float>[place.Length];
                for(int i=0;i<place.Length;i++) spread[i]=new();
                List<float> last=new();
                int ran=0,alone=0,all=0;
                for(int k=0;k<tries;k++)
                {
                    field.Fresh();
                    plain.Person(-300,0);
                    for(int i=0;i<place.Length;i++)
                        field.Put(912,species,i,plain.East+place[i],plain.North+2*(float)random.NextDouble(),i==0?-1.57f:6.28f*(float)random.NextDouble(),i==2,.3f+.04f*i,-1);
                    for(int i=0;i<20;i++) Advance(field,912);
                    int one=Find(field,FaunaPopulation.Identity(912,0,0));
                    var nose=Toward(Mathf.Atan2(field[one].Direction.x,field[one].Direction.y)+.6f)*.25f*temper.Leave;
                    double x=field[one].East-plain.East+nose.x,z=field[one].North-plain.North+nose.y;
                    var first=new Dictionary<uint,float>();
                    for(int i=0;i<8/Step;i++)
                    {
                        if(!brief || i<14) plain.Person(x,z); else plain.Person(-300,0);
                        Advance(field,912);
                        for(int j=0;j<field.Count;j++) if(field[j].Running && !first.ContainsKey(field[j].Id)) first[field[j].Id]=i*Step;
                    }
                    if(first.Count==0) continue;
                    float zero=first.Values.Min();
                    ran+=first.Count;
                    if(first.Count==1) alone++;
                    if(first.Count==place.Length) all++;
                    last.Add(first.Values.Max()-zero);
                    for(int i=0;i<place.Length;i++) if(first.TryGetValue(FaunaPopulation.Identity(912,i,0),out float t)) spread[i].Add(t-zero);
                }
                Debug.Log(FormattableString.Invariant($"SIGHT alarm {(brief?"false":"real ")} {OceanWorld.Name(species)} {FaunaBuild.All[species].Name}: {ran/(float)tries:F1} of {place.Length} run, only the witness in {alone}, everybody in {all} of {tries}, the last after {Middle(last):F2} s (worst {(last.Count>0?last[^1]:0):F2}); ")+
                    string.Join(", ",place.Select((p,i)=>FormattableString.Invariant($"{p:F0} m {Middle(spread[i]):F2} s x{spread[i].Count}"))));
                FaunaField.Director=null;
            }
        }

        // Someone picks one at the edge of a herd of eight that faces inwards and
        // keeps to its tail, the wind in his face. The patient one crouches, holds
        // still for up to eight seconds when a head turns to him, and creeps on. The last
        // walks up on his feet.
        [EcologyCheck]
        static void Herds(Expedition game)
        {
            const int tries=32;
            string[] manners={"crouched, steady","crouched, patient","upright"};
            // Heads turn by the clock, so it starts at the same moment every time.
            double epoch=BinarySystem.Time;
            BinarySystem.Reset(0);
            // Where the first head turned to one on his feet when every animal saw all round.
            float[] before={38.5f,13.1f,50.6f,23.3f};
            for(int species=0;species<4;species++)
            for(int manner=0;manner<3;manner++)
            {
                using var plain=new Plain(game,species);
                var field=plain.Field;
                FaunaField.Director=(herd,now)=>new HerdPlan{Herd=herd,Species=species,Seats=8,Season=LifeSeason.Plenty,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
                List<float> closest=new(),looks=new(),runs=new();
                int five=0,touched=0,red=0,honest=0;
                float pace=manner<2?1.45f:2.65f;
                for(int k=0;k<tries;k++)
                {
                    field.Fresh();
                    Crouch(game,manner<2);
                    plain.Person(-300,0);
                    Blow(game,Vector2.zero);
                    uint herd=(uint)(1100+k);
                    Family(field,herd,species,plain.East,plain.North,8,1);
                    for(int i=0;i<(20+k)/Step;i++) Advance(field,herd);
                    int best=-1;
                    float score=float.MinValue;
                    for(int i=0;i<field.Count;i++)
                    {
                        var out_=new Vector2((float)(field[i].East-plain.East),(float)(field[i].North-plain.North));
                        float fit=out_.magnitude/12-Vector2.Dot(out_.normalized,field[i].Direction);
                        if(field[i].Maturity>=1 && fit>score) (score,best)=(fit,i);
                    }
                    uint mark=field[best].Id;
                    float start=manner<2?35:1.3f*FaunaTemper.Of(species).Look,near=99,look=0,run=0,held=0;
                    double x=field[best].East-plain.East-field[best].Direction.x*start,z=field[best].North-plain.North-field[best].Direction.y*start;
                    for(int i=0;i<(manner==1?240:90)/Step;i++)
                    {
                        int m=Find(field,mark);
                        if(m<0) break;
                        var p=field[m];
                        var to=new Vector2((float)(p.East-plain.East-x),(float)(p.North-plain.North-z));
                        float d=to.magnitude;
                        near=Mathf.Min(near,d);
                        bool any=false,stared=false;
                        for(int j=0;j<field.Count;j++)
                        {
                            any|=field[j].Running || field[j].Act==FaunaAct.Ring;
                            stared|=field[j].Notice!=Vector2.zero;
                            if(field.Mood(j)<1) continue;
                            red++;
                            if(field.Saw(j)) honest++;
                        }
                        if(stared && look==0) look=d;
                        if(any) run=d;
                        if(any || d<1.7f) break;
                        // Round towards its tail as he closes in.
                        Vector2 here=-to/d,side=new(here.y,-here.x);
                        float turn=Mathf.Clamp(Mathf.Atan2(here.x*p.Direction.y-here.y*p.Direction.x,-Vector2.Dot(here,p.Direction)),-.5f,.5f);
                        var go=(to/d+side*turn*1.2f).normalized*(pace*Step);
                        held=!stared?0:held>9?0:held+Step;
                        if(manner!=1 || held is 0 or >8) (x,z)=(x+go.x,z+go.y);
                        Blow(game,here*4);
                        plain.Person(x,z);
                        Advance(field,herd);
                    }
                    closest.Add(near);
                    if(near<5) five++;
                    if(near<1.7f) touched++;
                    if(look>0) looks.Add(look);
                    if(run>0) runs.Add(run);
                }
                Debug.Log(FormattableString.Invariant($"SIGHT herd {FaunaBuild.All[species].Name} {manners[manner]}: closest median {Middle(closest):F1} m, within 5 m in {five} of {tries}, touched {touched}, first head turns at {Middle(looks):F1} m, they run in {runs.Count} at {Middle(runs):F1} m, of {red} red looks {100*honest/Math.Max(1,red)}% have him in their eyes"));
                FaunaField.Director=null;
                string name=FaunaBuild.All[species].Name;
                // The Tidecrown is the wary one, and hardly anyone gets so near to a herd of them.
                if(manner==1 && species!=2) Expect(4*five>=tries,$"a patient person gets within 5 m of a {name} in its herd {five} times in {tries}");
                if(manner==2) Expect(Middle(looks)>.85f*before[species] && touched==0,FormattableString.Invariant($"one on his feet is seen by a {name} herd at {Middle(looks):F1} m and touches none"));
                Expect(honest>=.8f*red,$"{honest} of {red} {name} marked red have him in their eyes");
            }
            BinarySystem.Reset(epoch);
            Crouch(game,false);
        }
    }

    public sealed partial class FaunaField
    {
        // Has it had the person or the hunter in its eyes within the last seconds?
        internal bool Saw(int index) => animals[index].mind.known>0 || animals[index].mind.hunted>0;
    }
}
#endif
