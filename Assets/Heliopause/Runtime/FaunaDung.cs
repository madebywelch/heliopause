using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    [Serializable]
    internal struct DungPat
    {
        internal const int Grams=5, Capacity=256;
        public long id;
        public double east,north;
        public int units;
        public float dry,rain;

        internal bool Valid => id!=0 && Place.Valid(0,east,north) && units is >0 and <=100 &&
            dry is >=0 and <=1 && rain is >=0 and <1;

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
            FaunaKinds.Ledgehorn=>50, FaunaKinds.Ferndiver=>16, _=>0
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

        internal int PatIndex(long id)
        {
            for(int i=0;i<Dung.Count;i++) if(Dung[i].id==id) return i;
            return -1;
        }

        bool AimDung(RaycastHit hit)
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
            if(aimedPat.id==0) return false;
            patHit=hit;
            Prompt=Pack.Store.Fits(Tool.Dung)<aimedPat.units?"Pack full":
                $"E   Pick up {(aimedPat.dry>.7f?"dry":"fresh")} dung   /   {aimedPat.units*DungPat.Grams} g";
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
            return true;
        }
    }

    public sealed partial class FaunaField
    {
        void Digest(ref Animal a,float chewed)
        {
            ref readonly var p=ref a.pose;
            if(chewed>0) a.forageGrams+=DungPat.Eaten(p.Species,chewed);
            if(p.Rest<.95f || p.Speed>.05f || p.Act!=FaunaAct.Lie || a.forageGrams<8*DungPat.Grams) return;
            int units=DungPat.Portion(a.forageGrams);
            a.forageGrams%=8*DungPat.Grams;
            var bed=new Place(0,p.East-p.Direction.x*p.Scale*.7,p.North-p.Direction.y*p.Scale*.7,0);
            if(!TryFloor(bed.East,bed.North,out float y) || Depth(bed.East,bed.North,y)>=0) return;
            var pat=new DungPat{id=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0),east=bed.East,north=bed.North,units=units};
            if(game.Crew?.Get<CrewDung>() is {} net) net.Drop(pat);
            else if(game.Dung.Count<DungPat.Capacity) game.Dung.Add(pat);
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
                if(!draw || d>28*28 || !TryFloor(pat.east,z,out float y) || Depth(pat.east,z,y)>=0) continue;
                var normal=Vector3.up;
                if(TryFloor(pat.east+.1,z,out float right) && TryFloor(pat.east,z+.1,out float front))
                    normal=new Vector3(y-right,.1f,y-front).normalized;
                float size=Mathf.Pow(pat.units/8f,1f/3)*(1-.35f*pat.rain);
                var pose=Matrix4x4.TRS(inverse*Relative(pat.east,z,y),inverse*Quaternion.FromToRotation(Vector3.up,normal)*
                    Quaternion.Euler(0,pat.id%360,0),new Vector3(1,1-.23f*pat.dry,.86f)*size);
                var (mesh,finish)=game.Tools.Real(Inventory.Tool.Dung);
                patFinish.SetColor("_BaseColor",Color.Lerp(new Color32(55,36,21,255),new Color32(145,110,69,255),pat.dry));
                patFinish.SetFloat("_Smoothness",.43f-.36f*pat.dry);
                Graphics.RenderMesh(new RenderParams(finish[0]){layer=Sightlines.Landscape,matProps=patFinish},mesh,0,pose);
                Graphics.RenderMesh(new RenderParams(finish[1]){layer=Sightlines.Landscape},mesh,1,pose);
            }
        }
    }
}
