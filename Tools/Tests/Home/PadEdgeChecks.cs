using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class HomeChecks
    {
        static HomeLedger Paved(Hill hill,float yaw,out HomeSite site)
        {
            var ledger=new HomeLedger();
            ledger.Provision(0);
            var first=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            first.Set(Vector3.zero,yaw);
            var edit=new HomeEdit { Kind=HomeKind.Pad, Anchor=Anchor(hill.Level), Spot=first };
            Quiet(ledger.Commit(edit,hill,out site)==HomeRefusal.None,"first ordinary pad");
            Quiet(!site.PadEdge(new(3,0),true,out _),"an empty reservation has no edge");
            for(int i=0;i<PadWork.Plates;i++) ledger.Lay(site,1,i);
            return ledger;
        }

        static HomeEdit JoinPad(HomeSite site,Hill hill,Vector2 at,bool rim)
        {
            Quiet(site.PadEdge(at,rim,out var next),"the square finds a finished edge");
            var edit=new HomeEdit { Site=site.Id, Revision=site.Revision, Kind=HomeKind.Pad, Fitting=next.Id };
            next.Id=0;
            site.Plan(next.Position,out var east,out var north);
            hill.Ground(site.Anchor.World,east,north,out var y);
            next.Y=(short)Mathf.RoundToInt((y-site.Anchor.Level)/HomeFitting.Step);
            edit.Spot=next;
            using var reader=new BinaryReader(new MemoryStream(CrewHomes.Encode(edit)));
            reader.ReadByte();
            Quiet(CrewHomes.Decode(reader,out var heard) && heard.Spot.Equals(next) && heard.Fitting==edit.Fitting,"the guest sends the displayed square");
            return heard;
        }

        public static void PadEdges()
        {
            var yard=new BuilderYard { Ship=new Vector3(2,0,-1) };
            var plan=new HomeLedger();
            var home=plan.Create(Anchor(20),0);
            var edge=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground, State=PadWork.Edge };
            edge.Set(Vector3.zero,90);
            Check(plan.TestFit(home,edge,0,yard)==HomeRefusal.Ship,"a ship covers the end of a turned half pad without a scene");
            yard.Ship=new Vector3(2,0,-4);
            Check(plan.TestFit(home,edge,0,yard)==HomeRefusal.None,"moving the ship clear frees the same half pad");

            var hill=new Hill { Drop=.08f };
            var ledger=Paved(hill,0,out var site);
            var edit=JoinPad(site,hill,new(6.65f,.4f),false);
            Check(edit.Spot.X==120 && edit.Spot.Z==0 && edit.Fitting==1,"a dragged square closes the gap and the sideways drift");
            Check(!site.PadEdge(new(8,0),false,out _) && !site.PadEdge(new(5,0),true,out _),"moving away frees the square");
            void Refusal(HomeRefusal no)
            {
                var preview=ledger.TestFit(site,edit.Spot,0,hill,edit.Fitting);
                var host=ledger.Commit(edit,hill,out _);
                Check(preview==no && host==no && site.Pads.Count==1,$"preview and host refuse {no} together ({preview}, {host})");
            }
            hill.Drop=.5f;
            Refusal(HomeRefusal.Loose);
            edit=JoinPad(site,hill,new(3,0),true);
            Refusal(HomeRefusal.Steep);
            hill.Drop=20;
            edit=JoinPad(site,hill,new(3,0),true);
            Refusal(HomeRefusal.Water);
            hill.Drop=-.12f;
            edit=JoinPad(site,hill,new(3,0),true);
            Refusal(HomeRefusal.Steep);
            hill.Drop=.08f;
            edit=JoinPad(site,hill,new(3,0),true);
            hill.Paving=HomeRefusal.Tree;
            Refusal(HomeRefusal.Tree);
            hill.Paving=HomeRefusal.None;
            site.Pads[1].Laid=1;
            Check(ledger.Commit(edit,hill,out _)==HomeRefusal.Changed && !site.PadEdge(new(3,0),true,out _),"an unfinished or lost edge cannot take a stale order");
            site.Pads[1].Laid=ushort.MaxValue;
            Check(ledger.Commit(edit,hill,out _)==HomeRefusal.None,"adjacent ordinary pad");
            float step=site.Pads[2].Face(site.Fittings[2],new(3,0))-site.Pads[1].Face(site.Fittings[1],new(3,0));
            Check(Mathf.Abs(step)<.001f,$"the second face meets the first across an 8 cm drop, step {step:F4} m");
            Check(ledger.Commit(edit,hill,out _)==HomeRefusal.PadOverlap,"two people cannot claim one edge");

            var survey=new PadSurvey { Width=15, Length=30, Valid=true };
            survey.Site.Anchor=site.Anchor;
            survey.Site.Anchor.East=-3;
            survey.Site.Anchor.North=3;
            survey.Select(new(3,0,3));
            var strip=survey.Section(site);
            Check(survey.Pair && strip.Z==120 && strip.X==0 && survey.SectionPlates==32 &&
                ledger.Commit(new HomeEdit { Action=HomeAction.Strip, Site=site.Id, Kind=HomeKind.Pad, Spot=strip },hill,out _)==HomeRefusal.None,
                "a pinned survey still reserves two complete sections");
            survey.Select(new(13,0,3));
            Check(!survey.Pair && survey.Section(site).State==PadWork.Edge && survey.SectionPlates==8,"a narrow survey edge still takes eight plates");

            hill=new Hill();
            ledger=Paved(hill,0,out site);
            foreach(var end in new[]{new Vector2(3,0),new Vector2(0,3),new Vector2(3,6)})
            {
                edit=JoinPad(site,hill,end,true);
                var answer=ledger.Commit(edit,hill,out _);
                Quiet(answer==HomeRefusal.None,$"fill the last square from edge {edit.Fitting}, {answer}");
                for(int i=0;i<PadWork.Plates;i++) ledger.Lay(site,(ushort)site.Pads.Count,i);
            }
            Check(site.Pads.Count==4 && site.Fittings[4].Position==new Vector3(6,0,6),"the fourth square can join two finished edges");

            float maxGap=0,maxRise=0,maxSpacing=0;
            hill=new Hill { Slope=.04f };
            for(int turn=0;turn<24;turn++)
                for(int side=0;side<4;side++)
                {
                    float yaw=turn*HomeFitting.Turn;
                    ledger=Paved(hill,yaw,out site);
                    float heading=yaw+90*side;
                    edit=JoinPad(site,hill,PadWork.Turned(new(.2f,2.9f),heading),true);
                    var drag=JoinPad(site,hill,PadWork.Turned(new(-.45f,6.8f),heading),false);
                    Quiet(edit.Spot.Equals(drag.Spot) && edit.Spot.Yaw==turn,"aim and drag agree on heading and centre");
                    Quiet(ledger.TestFit(site,edit.Spot,0,hill,edit.Fitting)==HomeRefusal.None && ledger.Commit(edit,hill,out _)==HomeRefusal.None,"the host accepts the preview");
                    int stock=ledger.Stock(0);
                    for(int i=0;i<PadWork.Plates;i++)
                    {
                        Quiet(ledger.Fetch(site,hill),"one crate per plate");
                        ledger.Lay(site,2,i);
                    }
                    Quiet(stock-ledger.Stock(0)==PadWork.Plates*Items.KitKg,"one square costs sixteen crates");
                    site.Pads[1].Side=(byte)side;
                    site.Pads[2].Side=(byte)((side+2)%4);
                    HomeRecord.Restore(HomeRecord.Capture(ledger,0),ledger,0,hill);
                    site=ledger.Sites[0];
                    var a=site.Fittings[1];
                    var b=site.Fittings[2];
                    Quiet(site.Pads[2].Full && b.Yaw==a.Yaw && b.Position==edit.Spot.Position,"Continue restores the accepted fitting");
                    // Adjacent visible rows should have exactly the same spacing
                    // across a fitting boundary as within one fitting.
                    var last=site.Pads[1].Place(a,12);
                    var previous=site.Pads[1].Place(a,8);
                    var across=site.Pads[2].Place(b,15);
                    var error=across-last-(last-previous);
                    maxSpacing=Mathf.Max(maxSpacing,new Vector2(error.x,error.z).magnitude);
                    for(int i=0;i<=PadWork.Row;i++)
                    {
                        var one=site.Pads[1].PlateGrid(a,i,PadWork.Row);
                        var two=site.Pads[2].PlateGrid(b,PadWork.Row-i,PadWork.Row);
                        maxGap=Mathf.Max(maxGap,Vector2.Distance(one,two));
                        maxRise=Mathf.Max(maxRise,Mathf.Abs(site.Pads[1].Face(a,one)-site.Pads[2].Face(b,two)));
                    }
                }
            Check(maxGap<.00001f && maxRise<.00051f,$"96 rotated joins after Continue, max seam {maxGap:F6} m horizontal, {maxRise:F6} m vertical");
            Check(maxSpacing<.00001f,$"maximum difference in rendered plate centre spacing {maxSpacing:F6} m");
            Debug.Log("PASS pad edges completed");
        }
    }
}
