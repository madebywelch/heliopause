using System;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    internal static class HomeCompost
    {
        // Six five-second stages. The fitting byte holds both the stage and
        // the number of pairs in this batch. Later deposits wait their turn.
        const int Pairs=25, Stages=6;
        internal static int Stage(byte state) => state==0?0:1+(state-1)/Pairs;
        static int Size(byte state) => state==0?0:1+(state-1)%Pairs;
        internal const int Portions=5;
        static int Litter(ItemStore tray) => tray.Holds(Tool.Cuttings)+tray.Holds(Tool.Cellarbread)/Portions;
        static int Available(ItemStore tray) => Math.Min(tray.Holds(Tool.Dung),Litter(tray));

        // Damp comes in with the dung. Only dry weights enter the ledger.
        internal static bool Warm(HomeSite site) => site.Anchor.World==0 && HomePower.Outside(site,BinarySystem.Time)>0;

        internal static string Status(HomeSite site,in HomeFitting f)
        {
            var tray=site.Lockers[f.Id];
            int ready=tray.Holds(Tool.Compost);
            if(Available(tray)==0)
            {
                if(ready>0) return $"Take {ready*6} g cured compost";
                if(Litter(tray)==0)
                {
                    if(tray.Empty) return "Add dung and dry cuttings";
                    if(tray.Holds(Tool.Cellarbread)>0) return $"Add {Portions-tray.Holds(Tool.Cellarbread)} more Cellarbread or dry cuttings";
                    return "Cut rooted Ribbon Sedge with F";
                }
                return "Add grazer dung";
            }
            if(!Warm(site)) return "Needs Vesper air above freezing";
            if(tray.Fits(Tool.Compost)<Math.Max(1,Size(f.State))) return "Make room for compost";
            return f.State==0?"Damp mix":$"Steaming    {(Stage(f.State)-1)*100/Stages}%";
        }

        internal static void Step(HomeSite site,bool attended,bool warm)
        {
            if(!attended || !warm) return;
            foreach(var (id,tray) in site.Lockers)
            {
                if(!tray.Bin) continue;
                var f=site.Fittings[id];
                int count=Size(f.State), have=Available(tray);
                if(have<count || Stage(f.State)>Stages) f.State=0;
                else if(tray.Fits(Tool.Compost)<Math.Max(count,1)) continue;
                else if(count==0) f.State=(byte)Math.Min(Math.Min(have,Pairs),tray.Fits(Tool.Compost));
                else if(Stage(f.State)<Stages) f.State+=Pairs;
                else
                {
                    // 5 g dung + 5 g litter yield 6 g crumbs. The rest leaves
                    // through the slats. Check the entire output before debiting.
                    for(int i=0;i<count;i++)
                    {
                        tray.Take(Tool.Dung);
                        if(!tray.Take(Tool.Cuttings))
                            for(int j=0;j<Portions;j++) tray.Take(Tool.Cellarbread);
                    }
                    tray.Put(Tool.Compost,count,-1);
                    f.State=0;
                }
                if(f.State==site.Fittings[id].State) continue;
                site.Fittings[id]=f;
                tray.Revision++;
            }
        }
    }

    internal sealed partial class HomeField
    {
        HearthSteam compostSteam;

        void DrawCompost()
        {
            foreach(var v in order)
            {
                if(!v.Root || v.Distance>80) continue;
                foreach(var (id,tray) in v.Site.Lockers)
                {
                    if(!tray.Bin || tray.Empty) continue;
                    var f=v.Site.Fittings[id];
                    int stage=HomeCompost.Stage(f.State);
                    bool cured=tray.Holds(Tool.Compost)>0 && stage==0;
                    float height=cured?.86f:1.1f-.035f*stage;
                    var at=v.Root.TransformPoint(f.Position+Vector3.up*.09f);
                    var turn=v.Root.rotation*f.Rotation;
                    var pose=Matrix4x4.TRS(at,turn,new Vector3(1,height,1));
                    var (mesh,mats)=HomeParts.Drawing(cured || stage>=5?Part.Humus:Part.Litter);
                    for(int i=0;i<mats.Length;i++) Graphics.RenderMesh(new RenderParams(mats[i]),mesh,i,pose);
                    if(stage==0 || v.Distance>40 || !HomeCompost.Warm(v.Site)) continue;
                    compostSteam??=new HearthSteam();
                    compostSteam.Draw(at+v.Root.up*(height*.56f),turn,.32f,0,id,BinarySystem.Time,new Vector3(.82f,.22f,0));
                }
            }
        }
    }
}
