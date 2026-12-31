using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Stakes for the soil hose are personal. They reserve neither land nor stock.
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
            if(!stake && (changes==terrain || Time.time<next)) return;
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

        RectInt strip;
        internal bool Selected => strip.width>0;
        internal bool Booked { get; private set; }
        internal HomeRefusal Surface { get; private set; }
        internal float Rise { get; private set; }
        internal Vector2 High, Low;
        bool cut, fill;
        internal bool Blade { get; private set; }
        internal bool Hand { get; private set; }
        internal string Guide => cut && fill?"Cut amber diamonds, fill blue crosses":cut?"Cut amber diamonds":"Fill blue crosses";
        HomeSite measured;
        Vector3 near,far;
        // Strip rejects a distant request at the first centre's height
        // before sampling. TestWork also checks each measured centre.
        internal bool InReach(HomeField field,int peer) =>
            HomeLedger.ReachesBed(field,peer,measured,Pair,near,far) &&
            (!Pair || near.y==far.y || field.Reaches(peer,measured,new Vector3(far.x,near.y,far.z)));
        int checkedAt=-1;
        internal bool Pair => strip.height==12;
        internal string Size => $"{strip.width} x {strip.height} m";
        internal int SectionPlates => strip.width*strip.height*4/9;
        internal Vector3 Start => new(strip.center.x,0,strip.y+Min(strip.height,6)/2f);

        // Long runs use paired 6 m sections. The last 3 m use two central
        // lanes. A short end turns those lanes across the site.
        internal void Select(Vector3 p)
        {
            RectInt next=default;
            if(Valid && p.x>=0 && p.z>=0 && p.x<Width && p.z<Length)
            {
                int x=(int)p.x/6*6, z=(int)p.z/6*6, width=Min(6,Width-x);
                if(width==6 && z/12*12+12<=Length) next=new RectInt(x,z/12*12,6,12);
                else next=new RectInt(x,z,width,Min(6,Length-z));
            }
            if(strip.Equals(next)) return;
            strip=next;
            Booked=false;
            Surface=HomeRefusal.None;
            Revision++;
        }

        // Check both halves, including an order a friend has just made.
        // Only sample the heights again after a new selection, home or terrain.
        internal void Check(HomeField field,HomeSite home)
        {
            var first=Section(home);
            var second=HomeLedger.Following(first);
            bool occupied=field.Ledger.Overlapping(home,first) || Pair && field.Ledger.Overlapping(home,second);
            // An unmatched cut leaves its reservation in place. Restore
            // the marks for the hand tool on just that section.
            bool hand=false;
            if(occupied)
                foreach(var (id,pad) in home.Pads)
                    if(pad.Pass==PadWork.ByHand && (Pair?pad.Partner>id:pad.Partner==0) && home.Fittings.TryGetValue(id,out var f) &&
                        f.X==first.X && f.Z==first.Z && f.Yaw==first.Yaw) { hand=true; break; }
            if(Booked!=occupied || measured!=home || Hand!=hand)
            {
                Booked=occupied;
                measured=home;
                Hand=hand;
                Revision++;
            }
            if(checkedAt==Revision) return;
            checkedAt=Revision;
            Blade=false;
            if(Booked && !Hand) { Surface=HomeRefusal.Room; return; }
            Surface=HomeLedger.MeasureBed(home,field,Pair,ref first,ref second,out var bottom,out var top);
            if(Surface==HomeRefusal.Water) return;
            (near,far)=(first.Position,second.Position);
            Rise=top.y-bottom.y;
            if(Surface!=HomeRefusal.Steep) return;
            Blade=!Booked && PadWork.CanPush(first,bottom,top) &&
                (first.State!=PadWork.Edge || !field.Ledger.Overlapping(home,first,true));
            Vector2 Mark(Vector3 point)
            {
                home.Plan(point,out var e,out var n);
                var p=Site.Local(e,n);
                // Keep the mark inside the stakes so even a corner is reachable.
                return new Vector2(Clamp(p.x,strip.x+.39f,strip.xMax-.39f),Clamp(p.y,strip.y+.39f,strip.yMax-.39f));
            }
            (High,Low)=(Mark(top),Mark(bottom));
            (cut,fill)=(top.y>Level+.03f,bottom.y<Level-.03f);
        }

        // Snap one origin and repeat the same grid stride for neighbouring
        // orders. Rounding each centre on its own can overlap a paid section.
        internal HomeFitting Section(HomeSite home)
        {
            Site.Plan(new Vector3(3,0,3),out double east,out double north);
            var origin=home.Local(east,north);
            var fitting=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            fitting.Set(new Vector3(origin.x,0,origin.y),Site.Anchor.Heading-home.Anchor.Heading);
            var turn=fitting.Rotation;
            Vector3 Step(float distance)
            {
                var shift=new HomeFitting();
                shift.Set(turn*Vector3.forward*distance,0);
                return shift.Position;
            }
            Vector3 Offset(float center)
            {
                int full=FloorToInt(center/6);
                return center-full*6<2?Step(6)*(full-1)+Step(4.5f):Step(6)*full;
            }
            var at=fitting.Position+Quaternion.Euler(0,90,0)*Offset(Start.x)+Offset(Start.z);
            fitting.State=SectionPlates switch { 4=>PadWork.Corner,8=>PadWork.Edge,_=>(byte)0 };
            fitting.Set(at,fitting.Yaw*HomeFitting.Turn+(strip.height==3 && strip.width==6?90:0));
            return fitting;
        }

        // The marks are above the grass. Aiming at one should work the
        // soil under it, even when the sight line hits the ground beyond.
        internal const float Flag=.56f, Sight=.32f;
        internal Vector3 FlagAt(Vector2 p) => new(p.x,Ground(p)+Flag,p.y);
        internal bool Hit(HomeField field,Ray ray,float distance,out Vector3 mark)
        {
            mark=default;
            if(Surface!=HomeRefusal.Steep) return false;
            field.Locate(Site,out var at,out var facing);
            bool Near(Vector2 p,out Vector3 point)
            {
                point=at+facing*FlagAt(p);
                float along=Vector3.Dot(point-ray.origin,ray.direction);
                return along>0 && along<distance && (point-ray.GetPoint(along)).sqrMagnitude<Sight*Sight;
            }
            return cut && Near(High,out mark) || fill && Near(Low,out mark);
        }

        static readonly Color Blue=new(.14f,.74f,1);
        internal void Trace(RobotYard.Light lines)
        {
            Func<Vector2,float> ground=Ground;
            void Edge(int x,int z,int i,int j,bool outer)
            {
                float diff=.5f*(height[x,z]+height[i,j])-Level;
                Color tint=!Valid || diff>.04f?HomeField.Amber:diff<-.04f?Blue:HomeField.Lamplight;
                if(Selected)
                {
                    int a=strip.x*2,b=strip.y*2,c=strip.xMax*2,d=strip.yMax*2;
                    if(x>=a && z>=b && i<=c && j<=d && (x==i && (x==a || x==c) || z==j && (z==b || z==d)))
                    {
                        tint=Booked?new Color(.16f,.24f,.35f):Surface!=HomeRefusal.None?HomeField.Amber:new Color(.06f,1,.45f);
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
            if(Surface!=HomeRefusal.Steep) return;
            float Above(Vector2 p) => FlagAt(p).y;
            var side=Vector2.right*.3f;
            var up=Vector2.up*.3f;
            if(cut)
            {
                for(int d=-1;d<=1;d+=2)
                {
                    lines.Line(High+side*d,High+up,.055f,.045f,HomeField.Amber*.48f,Above);
                    lines.Line(High+side*d,High-up,.055f,.045f,HomeField.Amber*.48f,Above);
                }
            }
            if(fill)
            {
                lines.Line(Low-side,Low+side,.065f,.045f,Blue*.6f,Above);
                lines.Line(Low-up,Low+up,.065f,.045f,Blue*.6f,Above);
            }
        }
    }

    internal sealed partial class HomeBuild
    {
        PadSurvey survey;
        bool dragging;
        internal bool DrawingSurvey => Active && Paving && survey!=null;
        internal PadSurvey Grade { get; private set; }
        internal string SurveySize => survey.Selected?survey.Size:$"{survey.Width} x {survey.Length} m";
        internal int SurveyKg => survey.Selected?survey.SectionPlates*Items.KitKg:survey.Kg;

        HomeSite SurveyYard(PadSurvey plan)
        {
            Field.Locate(plan.Site,out var at,out var facing);
            var home=Yard(at+facing*plan.Start);
            if(home==draft) home.Anchor=plan.Site.Anchor;
            return home;
        }

        // The host always measures again when the pilot clicks.
        void OrderStrip(HomeSite home,bool blade)
        {
            var fitting=survey.Section(home);
            home.Plan(fitting.Position,out double e,out double n);
            if(!Field.Ground(home.Anchor.World,e,n,out float y)) { Refuse(HomeRefusal.Water); return; }
            fitting.Y=(short)RoundToInt((y-home.Anchor.Level)/HomeFitting.Step);
            var edit=new HomeEdit { Action=survey.Pair?HomeAction.Strip:HomeAction.Section, Kind=HomeKind.Pad, Peer=game.FreightPeer, Site=home.Id,
                Anchor=home.Anchor, Revision=home.Revision, Spot=fitting, State=(byte)(blade?1:0) };
            var no=Send(edit);
            if(no!=HomeRefusal.None) return;
            if(home==draft) draft=null;
            if(!Guest) game.CrewNotice(blade?$"Blade queued. Keep the {survey.Size} strip clear":Served(home,fitting,out _,out _)?$"{survey.Size} queued. Takes {survey.SectionPlates} crates":"Section marked. Set a robot nearby");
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
            Price=default;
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
            bool canGrade=false, blocked=false, distant=false;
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
                // A temporary crate stack can already stand over the next
                // section. Its footprint is clear once the crew moves on.
                bool ground=Earth(ray,out var under) || under.collider && Field.Robotic(under.collider,out var robot,out _) && robot==null;
                survey.Select(!dragging && !Wheel.Open && ground?Field.Into(survey.Site,under.point):-Vector3.one);
                if(survey.Selected)
                {
                    var home=SurveyYard(survey);
                    survey.Check(Field,home);
                    // The pilot can move while the same bed stays selected.
                    distant=!survey.Booked && survey.Surface!=HomeRefusal.Water && !survey.InReach(Field,game.FreightPeer);
                    if(survey.Blade)
                    {
                        var target=survey.Section(home);
                        blocked=!home.BladeRoom(target,survey.Pair);
                        canGrade=!blocked && HomeLedger.HasBlade(home,target,survey.Pair);
                    }
                    if(!survey.Booked && !spent && !Busy && k.Down(Act.Place))
                    {
                        if(distant) Refuse(HomeRefusal.Reach);
                        else OrderStrip(home,canGrade && k.Held(Act.Run));
                    }
                }
            }
            Card=game.Creative?$"{(survey.Selected?"Landing strip":survey.Name+" survey")}    {SurveySize}":survey.Selected?$"Landing strip    {SurveySize}    {survey.SectionPlates} plates    {SurveyKg:N0} kg":
                $"{survey.Name} survey    {SurveySize}    {survey.Plates} plates    {SurveyKg:N0} kg";
            Note=Grade==null?"Click a corner to mark the full size, or drag right and ahead in 3 m steps":
                !survey.Valid?"Water or missing ground inside the outline. Clear it and choose dry land.":
                survey.Surface==HomeRefusal.Steep?$"Rise {CeilToInt(survey.Rise*100)} cm    Limit {RoundToInt(PadWork.Uneven*100)} cm    {survey.Guide}":
                survey.Surface==HomeRefusal.Water?"This section needs dry ground":
                survey.Selected?$"{survey.Name} survey    {survey.Width} x {survey.Length} m    Soil hose    R level":
                $"Amber cut {survey.Cut:F1} m³     Blue fill {survey.Fill:F1} m³     Level {survey.Level:F2} m";
            Keys=Grade==null?$"T {(survey.Width==15?"Dray survey":"6 m pad")}     Wheel turn     Hold Q parts":
                dragging?"Let go to pin the survey":
                survey.Selected && survey.Hand && survey.Surface==HomeRefusal.Steep?"Finish with the soil hose    R level    Hold left button on a mark":
                survey.Booked?"Already marked. Aim at another section     T clear survey":
                distant?"Move closer to the middle of this section     T clear survey":
                canGrade?"Shift + click    Grade and pave      Soil hose    R level":
                blocked?"No blade clearance beside the adjoining pad    Soil hose    R level":
                survey.Blade?"Set robots nearby for grading     Soil hose    R level     T clear":
                survey.Surface==HomeRefusal.Steep?"Soil hose    R level    Hold left button on a mark     T clear survey":
                survey.Surface==HomeRefusal.Water?"Aim at another section     T clear survey":
                survey.Selected?"Click to order this section     T clear survey":
                (survey.Valid?"Soil hose    R level    Aim inside to order a section     ":"")+"T clear survey";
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
            Grade.Measure(Field,false);
            if(!DrawingSurvey && Grade.Selected)
            {
                if(!Grade.Valid) Grade.Select(-Vector3.one);
                else Grade.Check(Field,SurveyYard(Grade));
            }
            Field.ShowSurvey(Grade,at,facing);
        }
    }
}
