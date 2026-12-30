using System;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    internal static class KeeperSupply
    {
        // The mouth fitting travels in HomeCode and CrewHomes. Bit 0 is Flora's
        // wick, bits 1..5 hold grams, bits 6..7 count sealed 10 ml measures.
        internal const int Ration=30;
        const int Measure=10;
        internal static int Skins(HomeFitting bed) => (bed.State>>1)&31;
        internal static void SetSkins(ref HomeFitting bed,int grams) => bed.State=(byte)((bed.State&~62)|(grams<<1));
        static int Water(HomeFitting bed) => (bed.State>>6)*Measure;

        internal static void Read(HomeSite site,ushort mouth,ref KeeperNursery.Readings bed)
        {
            bed.DrinkingWater=null;
            bed.SkinGrams=null;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.SandBed || !HomeShape.Host(f,out var cell) || cell!=mouth) continue;
                if(Skins(f)>Ration) return;
                bed.DrinkingWater=Water(f)>0;
                bed.SkinGrams=Skins(f);
                return;
            }
        }

        internal static string Prompt(HomeFitting bed) =>
            $"{Water(bed)} ml rainwater    {Skins(bed)} g skins    F   "+(Skins(bed)>0?"Return to lockers":$"Reserve {Ration} from lockers");

        // Preflight the entire transfer before changing any locker revision.
        internal static HomeRefusal Stock(HomeSite site,ref HomeFitting bed,int amount)
        {
            int grams=Skins(bed);
            if(amount==0 || amount!=(grams==0?Ration:-grams)) return HomeRefusal.Changed;
            bool load=amount>0;
            int left=Math.Abs(amount), available=0;
            foreach(var pair in site.Lockers)
                if(site.Fittings[pair.Key].Kind==HomeKind.Locker)
                    available+=load?pair.Value.Holds(Tool.PaneSkin):pair.Value.Fits(Tool.PaneSkin);
            if(available<left) return load?HomeRefusal.Stock:HomeRefusal.LockerFull;

            foreach(var pair in site.Lockers)
            {
                if(site.Fittings[pair.Key].Kind!=HomeKind.Locker) continue;
                var store=pair.Value;
                if(load)
                {
                    for(int i=0;i<store.Slots.Length && left>0;i++)
                        if(store.Slots[i].Item==Tool.PaneSkin) left-=store.Draw(i,left);
                }
                else left-=store.Put(Tool.PaneSkin,left,-1);
                if(left==0) break;
            }
            SetSkins(ref bed,grams+amount);
            return HomeRefusal.None;
        }

        // ReliefOutlet.Budget uses 5 mm/h at full rain on Vesper. Each mouth
        // catches runoff from 4 m² of its own 9 m² roof. Only sealed measures persist.
        internal static bool Catch(HomeSite site,float rain,float outside,float seconds,ref float runoff)
        {
            if(site.Anchor.World!=0 || !(outside>0) || !(rain>0 && rain<=1) || !(seconds>0 && float.IsFinite(seconds))) return false;
            runoff+=rain*5000*4*seconds/3600;
            if(runoff<Measure) return false;
            int measures=(int)Math.Min(3,runoff/Measure);
            runoff%=Measure;
            System.Collections.Generic.List<ushort> wet=null;
            foreach(var bed in site.Fittings.Values)
            {
                if(bed.Kind!=HomeKind.SandBed || Water(bed)==3*Measure || !HomeShape.Host(bed,out var cell) ||
                   !site.Cells.TryGetValue(cell,out var room) || site.Air.At(room) is not { Exposed:false }) continue;
                (wet??=new()).Add(bed.Id);
            }
            if(wet==null) return false;
            foreach(var id in wet)
            {
                var bed=site.Fittings[id];
                bed.State=(byte)((bed.State&63)|(Math.Min(3,(bed.State>>6)+measures)<<6));
                site.Fittings[id]=bed;
            }
            return true;
        }
    }

    internal sealed partial class HomeLedger
    {
        // Only loose skins can return to lockers. Once mixed into the covered
        // starter, the ration travels with the case through sleep and relocation.
        internal bool FeedStarter(HomeSite site,ref FounderCargo cargo)
        {
            if(!cargo.Awake || cargo.site!=site.Id || cargo.feedSeconds!=0 ||
               !site.Fittings.TryGetValue(cargo.fitting,out var mouth) || mouth.Kind!=HomeKind.SandBed ||
               KeeperSupply.Skins(mouth)!=KeeperSupply.Ration) return false;
            cargo.feedSeconds=FounderCargo.RationSeconds;
            Mix(site,mouth,KeeperSupply.Ration);
            return true;
        }

        internal void FeedYoung(HomeSite site,ref FounderCargo cargo)
        {
            const int portion=KeeperSupply.Ration/2;
            if(!cargo.Awake || cargo.site!=site.Id || cargo.feedSeconds<=0 || cargo.youngFeedSeconds!=0 ||
               !site.Fittings.TryGetValue(cargo.tray,out var tray) || tray.Kind!=HomeKind.SandBed ||
               KeeperSupply.Skins(tray) is <portion or >KeeperSupply.Ration) return;
            cargo.youngFeedSeconds=FounderCargo.RationSeconds;
            Mix(site,tray,portion);
        }

        void Mix(HomeSite site,HomeFitting pan,int grams)
        {
            KeeperSupply.SetSkins(ref pan,KeeperSupply.Skins(pan)-grams);
            site.Fittings[pan.Id]=pan;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.SetState, Kind=HomeKind.SandBed,
                Fitting=pan.Id, State=pan.State });
        }

        internal void CollectRain(HomeSite site,float rain,float outside,float seconds,ref float runoff)
        {
            if(!KeeperSupply.Catch(site,rain,outside,seconds,ref runoff)) return;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.SetState, Kind=HomeKind.SandBed });
        }
    }
}
