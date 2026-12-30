using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    [Serializable]
    internal partial struct KeeperTray
    {
        internal enum Action : byte { None, Gather, Set, Fill, Recover, Sleep, Load }
        internal const int Full=3, Windrow=15;
        public uint town;
        public int door,count,picked; // One-based door, zero when packed. One bit per windrow.
        public double sunrise;
        public FounderBed founders;

        internal bool Valid => door is >=0 and <=10 && count is >=0 and <=Full && (door!=0 || count==0) &&
            picked is >=0 and <1024 && double.IsFinite(sunrise) && founders.Valid(door) && founders.Matches(town);
        internal bool Shed(int i,double now) => now>=sunrise || (picked & (1<<i))==0;

        // The rolled plate and any remaining skins come back together.
        internal bool Exchange(Action action,ItemStore pack,bool commit)
        {
            switch(action)
            {
                case Action.Set:
                case Action.Fill:
                    var cost=action==Action.Set?Tool.Aluminium:Tool.PaneSkin;
                    return commit?pack.Take(cost):pack.Holds(cost)>0;
                case Action.Gather:
                    if(pack.Fits(Tool.PaneSkin)<Windrow) return false;
                    if(commit) pack.Put(Tool.PaneSkin,Windrow,-1,Inventory.BeltSize);
                    return true;
                case Action.Recover:
                    int slot=pack.Room(Tool.Aluminium,Inventory.BeltSize);
                    if(slot<0 || pack.Fits(Tool.PaneSkin)<count+(pack.Slots[slot].Empty?Items.Of(Tool.PaneSkin).Limit:0)) return false;
                    if(commit)
                    {
                        pack.Add(Tool.Aluminium,Inventory.BeltSize);
                        pack.Put(Tool.PaneSkin,count,-1,Inventory.BeltSize);
                    }
                    return true;
                default: return false;
            }
        }

        internal bool Change(LifeTown home,int i,Action action,double now)
        {
            if((founders.sealedBed || founders.claim.Held) && action!=Action.Gather || !home.Alive || (uint)i>=home.Mouths.Length) return false;
            town=home.Seed;
            switch(action)
            {
                case Action.Gather when Shed(i,now):
                    if(picked==0 || now>=sunrise)
                    {
                        picked=0;
                        double r=RadiusOf(Ochre);
                        sunrise=now+WorldClimate.DayAt(Ochre,home.East/r,home.North/r,home.Height,now).Sunrise;
                    }
                    picked|=1<<i;
                    return true;
                case Action.Set when door==0:
                    door=i+1;
                    return true;
                case Action.Fill when door==i+1 && count<Full:
                    count++;
                    return true;
                case Action.Recover when door==i+1:
                    door=count=0;
                    return true;
                default: return false;
            }
        }
    }

    public sealed partial class Expedition
    {
        internal readonly Dictionary<uint,KeeperTray> Trays=new();
        internal KeeperTray[] SaveTrays()
        {
            var result=new KeeperTray[Trays.Count];
            Trays.Values.CopyTo(result,0);
            return result;
        }

        internal void RestoreTrays(KeeperTray[] saved)
        {
            Trays.Clear();
            if(saved==null) return;
            foreach(var entry in saved)
            {
                if(!entry.Valid) continue;
                var tray=entry;
                if(tray.founders.sealedBed && !tray.founders.claim.Held) tray.founders.Claim(tray.town);
                Trays[tray.town]=tray;
            }
        }

        RaycastHit trayHit;
        LifeTown trayTown;
        int trayMouth;
        KeeperTray.Action trayAction;

        bool AimTray(RaycastHit hit)
        {
            if(World!=Ochre || !Outside || Pack.Held!=Tool.None || Pack.Open || Home?.Carried!=null ||
                !GroundBed.Terrain(hit.collider) || Fauna==null) return false;
            var point=Rotation*hit.point;
            if(!Fauna.Colonies.TrayTarget(Latitude*Radius+point.x,SurfaceAngle*Radius+point.z,
                out trayTown,out trayMouth,out trayAction,out string line)) return false;
            trayHit=hit;
            Trays.TryGetValue(trayTown.Seed,out var tray);
            if(tray.founders.sealedBed && trayAction==KeeperTray.Action.None && tray.door==trayMouth+1)
            {
                string issue=DroverIssue(true);
                if(issue==null && !tray.Exchange(KeeperTray.Action.Recover,Pack.Store,false)) issue="Make room for tray and skins";
                if(issue==null) trayAction=KeeperTray.Action.Load;
                Prompt=issue ?? "E   Load sealed Cellarers onto Drover and take tray";
                return true;
            }
            if(trayAction==KeeperTray.Action.Fill && Hands.RunButtonHeld)
                trayAction=KeeperTray.Action.Recover;
            if(trayAction is not (KeeperTray.Action.None or KeeperTray.Action.Sleep) && !tray.Exchange(trayAction,Pack.Store,false))
            {
                line=trayAction==KeeperTray.Action.Set?"Tray needs 1 aluminium":"Pack full";
                trayAction=KeeperTray.Action.None;
            }
            Prompt=tray.founders.sealedBed ? line : line+trayTown.Opening(BinarySystem.Time);
            return true;
        }

        void HandleTray()
        {
            var (town,i,action)=(trayTown,trayMouth,trayAction);
            if(action==KeeperTray.Action.None) return;
            string id=Trays.GetValueOrDefault(town.Seed).founders.id;
            var point=trayHit.point;
            Tools.Touch.Begin(trayHit);
            Tools.Touch.Then(()=>
            {
                if(action==KeeperTray.Action.Load) StowFounders(town,i,id,point);
                else if(Crew?.Get<CrewTrays>() is {} net) net.Use(town,i,action);
                else UseTray(town,i,action);
            });
        }

        internal bool UseTray(LifeTown town,int i,KeeperTray.Action action)
        {
            Trays.TryGetValue(town.Seed,out var before);
            var next=before;
            if(!next.Change(town,i,action,BinarySystem.Time) || !before.Exchange(action,Pack.Store,true)) return false;
            Trays[town.Seed]=next;
            Fauna?.Colonies.TapTray(town,i,action);
            return true;
        }
    }

    internal sealed partial class LifeTown
    {
        internal int Column => (int)Math.Floor(East/Block);
        internal int Row => (int)Math.Floor(North/(Turn/Rows));
        double forecast,opens;
        bool foundOpening;

        internal string Opening(double now)
        {
            if(Awake(now)) return "";
            if(now<forecast || now>=opens || !foundOpening && now-forecast>3600)
            {
                forecast=now;
                double r=RadiusOf(Home);
                double step=WorldClimate.DayAt(Home,East/r,North/r,Height,now).Length/96;
                opens=now+step;
                for(int i=1;i<192 && !Awake(opens);i++) opens+=step;
                foundOpening=Awake(opens);
                double low=opens-step;
                while(foundOpening && opens-low>15)
                {
                    double mid=(low+opens)*.5;
                    if(Awake(mid)) opens=mid;
                    else low=mid;
                }
            }
            if(!foundOpening) return "   /   Closed until milder weather";
            int minutes=(int)Math.Ceiling((opens-now)/60);
            return $"   /   Closed, opens in {minutes/60}h {minutes%60}m";
        }
    }
}
