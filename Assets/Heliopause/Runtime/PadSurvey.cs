using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Stakes for the earth mover are personal. They reserve neither land nor stock.
    // HomeSite supplies the same planet coordinates as a pad, without a ledger entry.
    internal sealed class PadSurvey
    {
        internal readonly HomeSite Site=new();
        internal int Width, Length;
        internal int Plates => RoundToInt(Width*Length/(Step*Step));
        internal int Kg => Plates*Items.KitKg;
        internal string Name => (Width,Length) switch { (15,30)=>"Kestrel", (18,39)=>"Dray", _=>"Custom" };
        internal float Level, Cut, Fill;
        internal bool Valid;
        internal int Revision;
        int across, along;
        (int changes,int shown) terrain;
        float next;
        readonly float[,] height=new float[13,27]; // One reading at every corner of an 18 x 39 m field of plates.
        const float Step=PadWork.Plate;

        internal bool Inside(double east,double north)
        {
            if(!Valid || Site.Anchor.World!=OceanWorld.World) return false;
            var p=Site.Local(east,north);
            return p.x>=0 && p.y>=0 && p.x<=Width && p.y<=Length;
        }

        internal void Measure(IHomeWorld field,bool stake)
        {
            var world=GroundLedger.Current;
            var changes=(world?.changes??0,world?.shown??0);
            if(!stake && (!Valid || changes==terrain || Time.time<next)) return;
            terrain=changes;
            next=Time.time+.5f;
            Revision++;
            across=RoundToInt(Width/Step);
            along=RoundToInt(Length/Step);
            // Each plate contributes a quarter of its area to each of its corners.
            float Area(int x,int z) => Step*Step*(x==0 || x==across?.5f:1)*(z==0 || z==along?.5f:1);
            double total=0;
            Valid=true;
            for(int x=0;x<=across;x++) for(int z=0;z<=along;z++)
            {
                Site.Plan(new Vector3(x*Step,0,z*Step),out double e,out double n);
                if(!field.Ground(Site.Anchor.World,e,n,out float y) || !float.IsFinite(y) || y<.25f)
                {
                    Valid=false;
                    y=Site.Anchor.Level;
                }
                height[x,z]=y;
                total+=(double)y*Area(x,z);
            }
            // Once pinned, edits change the remaining work, never the target.
            if(stake) Level=(float)(total/(Width*Length));
            Cut=Fill=0;
            for(int x=0;x<=across;x++) for(int z=0;z<=along;z++)
            {
                float volume=(height[x,z]-Level)*Area(x,z);
                if(volume>0) Cut+=volume; else Fill-=volume;
            }
        }

        // Interpolate the survey rather than casting into the world at every vertex.
        float Ground(Vector2 p)
        {
            float x=p.x/Step,z=p.y/Step;
            int i=Min((int)x,across-1),j=Min((int)z,along-1);
            return Lerp(Lerp(height[i,j],height[i+1,j],x-i),Lerp(height[i,j+1],height[i+1,j+1],x-i),z-j)-Site.Anchor.Level;
        }

        Vector2Int strip=new(-1,-1);
        internal bool Selected => strip.x>=0;
        internal Vector3 Start => new(strip.x*6+3,0,strip.y*12+3);

        internal void Select(Vector3 p)
        {
            var next=Valid && p.x>=0 && p.z>=0 && p.x<Width/6*6 && p.z<Length/12*12?
                new Vector2Int(FloorToInt(p.x/6),FloorToInt(p.z/12)):new Vector2Int(-1,-1);
            if(strip==next) return;
            strip=next;
            Revision++;
        }

        internal void Trace(RobotYard.Light lines)
        {
            Func<Vector2,float> ground=Ground;
            void Edge(int x,int z,int i,int j,bool outer)
            {
                float diff=.5f*(height[x,z]+height[i,j])-Level;
                Color tint=!Valid || diff>.04f?HomeField.Amber:diff<-.04f?new Color(.14f,.74f,1):HomeField.Lamplight;
                if(Selected)
                {
                    int a=strip.x*4,b=strip.y*8;
                    if(x>=a && z>=b && i<=a+4 && j<=b+8 && (x==i && (x==a || x==a+4) || z==j && (z==b || z==b+8)))
                    {
                        tint=new Color(.06f,1,.45f);
                        outer=true;
                    }
                }
                lines.Line(new Vector2(x,z)*Step,new Vector2(i,j)*Step,outer?.09f:.05f,outer?.13f:0,tint*(outer?.72f:.36f),ground);
            }
            for(int x=0;x<=across;x++) for(int z=0;z<=along;z++)
            {
                if(x<across && z%2==0) Edge(x,z,x+1,z,z==0 || z==along);
                if(z<along && x%2==0) Edge(x,z,x,z+1,x==0 || x==across);
            }
        }
    }

    internal sealed partial class HomeBuild
    {
        PadSurvey survey;
        bool dragging;
        internal bool DrawingSurvey => Active && Paving && survey!=null;
        internal PadSurvey Grade { get; private set; }
        const int StripKg=2*PadWork.Plates*Items.KitKg;
        internal string SurveySize => survey.Selected?"6 x 12 m":$"{survey.Width} x {survey.Length} m";
        internal int SurveyKg => survey.Selected?StripKg:survey.Kg;

        // The second click names a highlighted 6 x 12 m strip inside the
        // stakes. Nothing is ordered by the click that set the first corner.
        void OrderStrip()
        {
            var start=survey.Start;
            Field.Locate(survey.Site,out var at,out var facing);
            var home=Yard(at+facing*start);
            if(home==draft) home.Anchor=survey.Site.Anchor;
            var local=Field.Into(home,at+facing*start);
            home.Plan(local,out double e,out double n);
            if(!Field.Ground(home.Anchor.World,e,n,out float y)) { Refuse(HomeRefusal.Water); return; }
            local.y=y-home.Anchor.Level;
            var fitting=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            fitting.Set(local,survey.Site.Anchor.Heading-home.Anchor.Heading);
            var edit=new HomeEdit { Action=HomeAction.Strip, Kind=HomeKind.Pad, Peer=game.FreightPeer, Site=home.Id,
                Anchor=home.Anchor, Revision=home.Revision, Spot=fitting };
            var no=Send(edit);
            if(no!=HomeRefusal.None) return;
            if(home==draft) draft=null;
            if(!Guest) game.CrewNotice(Served(home,fitting,out _)?"Two sections queued. Each takes 16 crates":"Two sections marked. Set the robots nearby");
            Grade=survey=null;
            spent=true;
        }

        bool SurveyPad(Hands k,Ray ray)
        {
            if(!Wheel.Open && !dragging && k.Down(Act.NextPlace))
            {
                if(Grade!=null || survey?.Width==18) survey=null;
                else survey=survey==null?new PadSurvey { Width=15, Length=30 }:new PadSurvey { Width=18, Length=39 };
                Grade=null;
                game.SwitchSound(survey!=null);
            }
            if(survey==null) return false;
            Why=HomeRefusal.None;
            Cost=0;
            Stock=Ledger.Stock(game.FreightPeer);
            if(Grade==null)
            {
                AimPad(k,ray);
                Aimed=set;
                if(!spent && !Wheel.Open && set && k.Down(Act.Place))
                {
                    site.Plan(cornerSeen,out double e,out double n);
                    survey.Site.Anchor=new HomeAnchor { World=OceanWorld.World, East=e, North=n,
                        Level=site.Anchor.Level+cornerSeen.y, Heading=Repeat(site.Anchor.Heading+spot.Yaw*HomeFitting.Turn,360) };
                    survey.Measure(Field,true);
                    Grade=survey;
                    dragging=true;
                    game.SwitchSound(true);
                }
            }
            if(Grade!=null)
            {
                site=null;
                Aimed=set=false;
                dragging&=k.Held(Act.Place) && !Wheel.Open;
                if(dragging)
                {
                    Field.Locate(survey.Site,out var at,out var facing);
                    var back=Quaternion.Inverse(facing);
                    var from=back*(ray.origin-at);
                    var way=back*ray.direction;
                    var p=Earth(ray,out var hit)?back*(hit.point-at):from+way*Max(0,-from.y/Min(-.02f,way.y));
                    if(p.x>3 && p.z>3)
                    {
                        int w=3*Clamp(RoundToInt(p.x/3),2,6), d=3*Clamp(RoundToInt(p.z/3),2,13);
                        if((w,d)!=(survey.Width,survey.Length))
                        {
                            (survey.Width,survey.Length)=(w,d);
                            survey.Measure(Field,true);
                        }
                    }
                }
                survey.Measure(Field,false);
                survey.Select(!dragging && !Wheel.Open && Earth(ray,out var ground)?Field.Into(survey.Site,ground.point):-Vector3.one);
                if(survey.Selected && !spent && !Busy && k.Down(Act.Place))
                {
                    OrderStrip();
                    if(survey==null) { Card=Note=Keys=""; return true; }
                }
            }
            Card=survey.Selected?$"Landing strip    {SurveySize}    {2*PadWork.Plates} plates    {SurveyKg:N0} kg":
                $"{survey.Name} survey    {SurveySize}    {survey.Plates} plates    {SurveyKg:N0} kg";
            Note=Grade==null?"Click a corner to mark the full size, or drag right and ahead in 3 m steps":
                !survey.Valid?"Water or missing ground inside the outline. Clear it and choose dry land.":
                survey.Selected?$"{survey.Name} survey    {survey.Width} x {survey.Length} m    Earth mover    R level":
                $"Amber cut {survey.Cut:F1} m³     Blue fill {survey.Fill:F1} m³     Level {survey.Level:F2} m";
            Keys=Grade==null?$"T {(survey.Width==15?"Dray survey":"6 m pad")}     Wheel turn     Hold Q parts":
                dragging?"Let go to pin the survey":survey.Selected?"Click to order the green strip in two stages     T clear survey":
                (survey.Valid?"Earth mover    R level    "+(survey.Length>=12?"Aim inside to order a strip     ":""):"")+"T clear survey";
            return true;
        }

        void ShowSurvey()
        {
            if(Grade==null) return;
            if(game.InOrbit || Grade.Site.Anchor.World!=OceanWorld.World)
            {
                Grade=survey=null;
                dragging=false;
                return;
            }
            if(!(DrawingSurvey && !Wheel.Open) && game.Cutter?.Ready!=true) return;
            Field.Locate(Grade.Site,out var at,out var facing);
            if((game.eyes.transform.position-at).sqrMagnitude>120*120) return;
            if(!DrawingSurvey) Grade.Select(-Vector3.one);
            Grade.Measure(Field,false);
            Field.ShowSurvey(Grade,at,facing);
        }
    }
}
