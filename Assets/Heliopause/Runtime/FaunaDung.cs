using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    [Serializable]
    internal struct DungPat
    {
        internal const int Grams=5, Capacity=FaunaHistory.Capacity;
        public long id;
        public double east,north;
        public int units;
        public float dry,rain;
        public bool pellets; // Older saves know only pats

        internal bool Valid => id!=0 && Place.Valid(0,east,north) && units is >0 and <=100 &&
            dry is >=0 and <=1 && rain is >=0 and <1;

        internal static int Index(List<DungPat> pats,long id)
        {
            for(int i=0;i<pats.Count;i++) if(pats[i].id==id) return i;
            return -1;
        }

        internal (int,int,int) Area => FaunaHistory.Area(0,east,north);

        internal bool Drop(List<DungPat> pats,bool preview=false)
        {
            if(pats.Count>=Capacity)
            {
                int i=FaunaHistory.Replace(pats,p=>p.Area,Area,renew:false);
                if(i<0) return false;
                if(!preview) pats.RemoveAt(i);
            }
            if(!preview) pats.Add(this);
            return true;
        }

        internal double Distance(double x,double z)
        {
            double dx=east-x,dz=CrewMortality.LongitudeDelta(0,north-z);
            return dx*dx+dz*dz;
        }

        // Wild rations are 1/24 of the managed daily ration. Budget six
        // minutes of actual chewing per ration at the herd's appetite pace.
        internal static float Eaten(int species,float seconds) => seconds*(species switch
        {
            FaunaKinds.Reedhart=>96, FaunaKinds.Frostback=>167,
            FaunaKinds.Ledgehorn=>50, FaunaKinds.Ferndiver=>16,
            FaunaKinds.Stonepip=>2, FaunaKinds.Lowmane=>10, _=>0
        })*(1000f/(24*360));

        // A quarter passes undigested. Only half of that reaches a bed.
        internal static int Portion(float grams) => Mathf.Clamp((int)(grams/(8*Grams)),0,100);

        internal bool Weather(float seconds,float sun,float shower)
        {
            dry=Mathf.Clamp01(dry+seconds*(Mathf.Max(0,sun)*(1-shower)/180-shower/60));
            rain+=seconds*shower/300;
            return rain>=1;
        }
    }

    public sealed partial class Expedition
    {
        internal readonly List<DungPat> Dung=new();
        DungPat aimedPat;
        RaycastHit patHit;

        internal void RestoreDung(DungPat[] saved)
        {
            Dung.Clear();
            if(saved==null) return;
            foreach(var pat in saved)
            {
                if(Dung.Count>=DungPat.Capacity) break;
                if(pat.Valid && PatIndex(pat.id)<0) Dung.Add(pat);
            }
        }

        internal int PatIndex(long id) => DungPat.Index(Dung,id);

        // False where there is no room for more. Then whoever ate keeps it.
        internal bool LeaveDung(DungPat pat)
        {
            pat.id=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0);
            return Crew?.Get<CrewDung>() is {} net ? net.Drop(pat) : pat.Drop(Dung);
        }

        bool AimDung(RaycastHit hit,bool pelletsOnly=false)
        {
            if(Dung.Count==0 || World!=0 || !Outside || Pack.Held!=Tool.None || Pack.Open || Home?.Carried!=null ||
                !GroundBed.Terrain(hit.collider) || weather.GetComponent<FloraField>().InHand(out _)) return false;
            var point=Rotation*hit.point;
            double best=.32*.32;
            aimedPat=default;
            foreach(var pat in Dung)
            {
                double d=pat.Distance(Latitude*Radius+point.x,SurfaceAngle*Radius+point.z);
                if(d>=best) continue;
                best=d;
                aimedPat=pat;
            }
            if(aimedPat.id==0 || pelletsOnly && !aimedPat.pellets) return false;
            patHit=hit;
            Prompt=Pack.Store.Fits(Tool.Dung)<aimedPat.units?"Pack full":
                $"E   Pick up {(aimedPat.dry>.7f?"dry":"fresh")} {(aimedPat.pellets?"pellets":"dung")}   /   {aimedPat.units*DungPat.Grams} g";
            return true;
        }

        void HandleDung()
        {
            var pat=aimedPat;
            if(Pack.Store.Fits(Tool.Dung)<pat.units) return;
            Tools.Touch.Begin(patHit);
            Tools.Touch.Then(()=>
            {
                if(PatIndex(pat.id)<0 || Pack.Store.Fits(Tool.Dung)<pat.units) return;
                if(Crew?.Get<CrewDung>() is {} net) net.Pick(pat);
                else TakePat(pat.id,Pack.Store);
            });
        }

        internal bool TakePat(long id,ItemStore pack)
        {
            int i=PatIndex(id);
            if(i<0) return false;
            var pat=Dung[i];
            if(pack!=null)
            {
                if(pack.Fits(Tool.Dung)<pat.units) return false;
                pack.Put(Tool.Dung,pat.units,-1,Inventory.BeltSize);
            }
            Dung.RemoveAt(i);
            if(pack!=null && sounds) sounds.PatLift(pat);
            return true;
        }
    }

    public sealed partial class FaunaField
    {
        void Digest(ref Animal a,float chewed,float dt)
        {
            ref readonly var p=ref a.pose;
            if(chewed>0) a.forageGrams+=DungPat.Eaten(p.Species,chewed);
            if(a.dungWait>0 && (a.dungWait-=dt)>0) return;
            if(p.Rest<.95f || p.Speed>.05f || p.Act!=FaunaAct.Lie || a.forageGrams<8*DungPat.Grams) return;
            a.dungWait=5;
            var bed=new Place(0,p.East-p.Direction.x*p.Scale*.7,p.North-p.Direction.y*p.Scale*.7,0);
            if(!TryFloor(bed.East,bed.North,out float y) || Depth(bed.East,bed.North,y)>=0) return;
            int units=DungPat.Portion(a.forageGrams);
            if(game.LeaveDung(new DungPat{east=bed.East,north=bed.North,units=units}))
                a.forageGrams-=units*8*DungPat.Grams;
        }

        internal bool WildTuft((int,int,int) site,out float size)
        {
            size=0;
            return flora && flora.WildTuft(site,out size);
        }

        // A handful of droppings in a loose heap, 10 g of them dry.
        static Mesh pellets;
        static Mesh Pellets()
        {
            if(pellets) return pellets;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            var random=new System.Random(5);
            float Any(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            for(int i=0;i<26;i++)
            {
                bool top=i>=17;
                float turn=i*2.4f,out_=top?Any(0,.034f):.012f+.066f*Mathf.Sqrt(i/17f)*Any(.75f,1.2f);
                Rubble.Lump(points,normals,faces,new Vector3(out_*Mathf.Sin(turn),top?.034f-.2f*out_:.015f,out_*Mathf.Cos(turn)),
                    Quaternion.Euler(Any(-14,14),Any(0,360),0),new Vector3(.0105f,.0095f,.0165f)*Any(.85f,1.15f),0,i);
            }
            pellets=new Mesh{name="Stonepip pellets",hideFlags=HideFlags.HideAndDontSave};
            pellets.SetVertices(points);
            pellets.SetNormals(normals);
            pellets.SetTriangles(faces,0);
            return pellets;
        }

        float patTime;
        readonly MaterialPropertyBlock patFinish=new();
        internal void PastureFloor(float dt,bool draw)
        {
            if(game.Dung.Count==0) return;
            patTime+=dt;
            float elapsed=patTime>=5?patTime:0;
            if(elapsed>0) patTime=0;
            if(!draw && elapsed==0) return;
            var net=game.Crew?.Get<CrewDung>();
            for(int i=game.Dung.Count-1;i>=0;i--)
            {
                var pat=game.Dung[i];
                double z=LifeLand.Nearest(pat.north,eyeZ);
                float d=DistanceSq(pat.east-eyeX,z-eyeZ);
                if(d>340*340) continue;
                if(elapsed>0 && (net==null || net.Local))
                {
                    var old=pat;
                    bool gone=pat.Weather(elapsed,game.Sun.Direction.y,game.weather.LocalAir.Rain);
                    if(gone || old.dry!=pat.dry || old.rain!=pat.rain)
                    {
                        if(net!=null) net.Expose(pat);
                        else if(gone) game.Dung.RemoveAt(i);
                        else game.Dung[i]=pat;
                        if(gone) continue;
                    }
                }
                if(draw && d<=28*28) DrawPat(pat,z,d);
            }
        }

        internal void DrawPat(DungPat pat,double z,float d)
        {
            if(!TryFloor(pat.east,z,out float y) || Depth(pat.east,z,y)>=0) return;
            var normal=Vector3.up;
            if(TryFloor(pat.east+.1,z,out float right) && TryFloor(pat.east,z+.1,out float front))
                normal=new Vector3(y-right,.1f,y-front).normalized;
            float size=Mathf.Pow(pat.units/(pat.pellets?2f:8f),1f/3);
            // The sun takes a little of its height. Rain takes it down to a stain of fibre.
            var pose=Matrix4x4.TRS(inverse*Relative(pat.east,z,y),inverse*Quaternion.FromToRotation(Vector3.up,normal)*
                Quaternion.Euler(0,pat.id%360,0),new Vector3(1-.1f*pat.rain,(1-.12f*pat.dry)*(1-.6f*pat.rain),1-.1f*pat.rain)*size);
            var finish=game.Tools.Real(Inventory.Tool.Dung).finish;
            patFinish.SetVector("_State",new Vector4(pat.dry,pat.rain,game.weather.LocalAir.Rain,pat.pellets?0:1));
            bool near=d<DungForm.Near*DungForm.Near*size*size;
            var body=new RenderParams(finish[0]){layer=Sightlines.Landscape,matProps=patFinish,receiveShadows=true,
                shadowCastingMode=near?ShadowCastingMode.On:ShadowCastingMode.Off};
            var mesh=pat.pellets?Pellets():DungForm.Heap((int)((ulong)pat.id/360%DungForm.Shapes),near);
            if(!mesh) return;
            Graphics.RenderMesh(body,mesh,0,pose);
            if(pat.pellets || !near) return;
            body.material=finish[1];
            Graphics.RenderMesh(body,mesh,1,pose);
        }

        void LowmaneFloor(ref Animal a,float dt,bool draw)
        {
            ref var heap=ref a.dung;
            ref readonly var p=ref a.pose;
            if(heap.units==0 && heap.grams<4*DungPat.Grams) return;
            if(dt>0)
            {
                heap.frozen=game.weather.Snow?.Air.Celsius<=0;
                if(heap.units>0 && (heap.fade+=dt/(heap.frozen?1800:600))>=1)
                {
                    heap.units=heap.seeds=0;
                    heap.fade=0;
                }
                if(heap.units==0 && heap.grams>=4*DungPat.Grams && !p.Running && p.Speed<.1f)
                {
                    var at=new Place(2,p.East-p.Direction.x*p.Scale*1.35,p.North-p.Direction.y*p.Scale*1.35,0);
                    if(TryFloor(at.East,at.North,out float y) && Depth(at.East,at.North,y)<0)
                        heap.Drop(at);
                }
            }
            if(!draw || heap.units==0) return;
            double z=LifeLand.Nearest(heap.north,eyeZ);
            float d=DistanceSq(heap.east-eyeX,z-eyeZ);
            if(d<=28*28) DrawPat(heap.Pat(p.Id),z,d);
        }
    }

    // One recent heap per live Lowmane, like the bites held for this encounter.
    // A quarter of actual dry intake passes through. Keep the rest for the next drop.
    internal struct LowmaneDung
    {
        internal bool frozen;
        internal float grams,fade;
        internal int swallowed,seeds,units;
        internal double east,north;

        internal void Eat(float seconds,int pits)
        {
            grams+=DungPat.Eaten(FaunaKinds.Lowmane,seconds);
            swallowed+=pits;
        }

        internal void Drop(Place at)
        {
            east=at.East;
            north=at.North;
            units=Math.Min(100,(int)(grams/(4*DungPat.Grams)));
            float used=units*4*DungPat.Grams;
            seeds=units<100?swallowed:(int)(swallowed*used/grams);
            grams-=used;
            swallowed-=seeds;
        }

        internal DungPat Pat(uint id) => new()
        {
            id=id,east=east,north=north,units=units,dry=frozen?1:0,rain=fade
        };
    }

    // Stonepips dig for the roots that sedge has laid by. What a burrow has eaten
    // comes back as pellets at one of its mouths, an eighth of it by weight.
    internal sealed partial class ColonyField
    {
        // Dry grams that a full tuft can spare. They grow again within a round.
        // The crown, the shoots and whatever somebody planted are left alone.
        const float BiteSeconds=7.3f,SpareRoots=8,RootReach=.55f;
        const int LeastPellets=2,MostPellets=4;
        readonly Dictionary<(int,int,int),(float grams,double when)> dug=new();
        readonly List<(int,int,int)> healed=new();

        static float Missing((float grams,double when) hole,double now) =>
            Mathf.Max(0,hole.grams-(float)(Math.Max(0,now-hole.when)*(SpareRoots/LifeClock.RoundSeconds)));

        // Everybody sees the same town. In a crew one of them keeps its books.
        bool Books => World==0 && game.Crew?.Get<CrewDung>() is not {Local:false};

        // It comes up on its haunches with what it has found, if there was anything.
        void Dig(Town t,in Pip p,double now)
        {
            if(!Books) return;
            float eaten=PullRoots(t.east+p.at.x,t.north+p.at.y,DungPat.Eaten(FaunaKinds.Stonepip,BiteSeconds),now);
            t.gut[p.burrow]=Mathf.Min(8*DungPat.Grams*MostPellets,t.gut[p.burrow]+eaten);
        }

        internal float PullRoots(double e,double n,float wanted,double now)
        {
            const int rows=FloraField.GrassRows;
            const double spacing=FloraField.GrassSide/(double)rows;
            int col=(int)Math.Floor(e/spacing),row=(int)Math.Floor(n/spacing);
            float got=0;
            for(int j=row-2;j<=row+2;j++)
            for(int i=col-2;i<=col+2 && got<wanted;i++)
            {
                int x=(int)Math.Floor(i/(double)rows),z=(int)Math.Floor(j/(double)rows);
                var site=(x,z,i-x*rows+(j-z*rows)*rows);
                FloraField.SedgePoint(site,out double re,out double rn);
                if((re-e)*(re-e)+(rn-n)*(rn-n)>RootReach*RootReach || !field.WildTuft(site,out float size)) continue;
                float gone=dug.TryGetValue(site,out var hole)?Missing(hole,now):0;
                float bite=Mathf.Min(wanted-got,SpareRoots*size-gone);
                if(bite<=0) continue;
                got+=bite;
                dug[site]=(gone+bite,now);
            }
            return got;
        }

        // One mouth of each burrow is the place for it. As long as the last heap
        // lies there, no second one is made.
        void Relieve(Town t,in Pip p,double now)
        {
            int door=Door(t,p.burrow,0),units=DungPat.Portion(t.gut[p.burrow]);
            if(units<LeastPellets || t.lost[door] || p.at!=t.hole[door] || !Books) return;
            for(uint trial=0;trial<6;trial++)
            {
                var at=t.hole[door]+Bearing(Tau*Roll(t.key,350+(uint)p.burrow,trial))*.62f;
                double e=t.east+at.x,n=t.north+at.y;
                if(!Dry(e,n,out _,out _)) continue;
                foreach(var pat in game.Dung) if(pat.Distance(e,n)<.3*.3) return;
                if(game.LeaveDung(new DungPat{east=e,north=n,units=units,pellets=true})) t.gut[p.burrow]-=units*8*DungPat.Grams;
                break;
            }
            foreach(var (site,hole) in dug) if(Missing(hole,now)<=0) healed.Add(site);
            foreach(var site in healed) dug.Remove(site);
            healed.Clear();
        }
    }
}
