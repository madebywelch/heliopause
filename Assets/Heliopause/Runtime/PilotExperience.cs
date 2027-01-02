using System;

namespace Heliopause
{
    internal enum Experience : byte { Quest, Ore, Smelt, Build, Craft, Landing }

    internal static class Rewards
    {
        // Keep thresholds cumulative so excess carries.
        static readonly int[] Levels={0,40,240,330,400,460,690};
        internal const int OreLimit=24, MetalLimit=24, CraftLimit=40, Craft=5, Landing=10;
        internal const double SiteDistance=1000;
        internal static readonly int[] Batch={6,3,1}, Structure={8,4};
        internal static int QuestXP(Quest q) => q switch
        {
            Quest.Copper or Quest.Canister or Quest.Oil or Quest.Seat=>15,
            Quest.Ridge=>60, Quest.Linger or Quest.SuitWorkshop=>80, Quest.Vacuum=>190,
            _=>40
        };
        internal static int Threshold(int level) => level<Levels.Length?Levels[level]:Levels[^1]+200*(level-Levels.Length+1);
        internal static int Level(int xp)
        {
            int level=0;
            while(level<5*PilotProgress.Max && xp>=Threshold(level+1)) level++;
            return level;
        }
        internal static readonly int Known;
        static Rewards()
        {
            foreach(var quest in QuestBits.Order) Known|=1<<(int)quest;
        }
    }

    internal partial struct PilotProgress
    {
        public int Format, XP, Built, OreXP, MetalXP, CraftXP;
        public int Sites;
        public LandingSiteXP Start, First, Second;
        // Two bits per ore and metal. Changing tools or reloading never resets a run.
        public long Ores, Metals, Tools, Fittings;
        internal const int Max=4;
        internal readonly int Level => Rewards.Level(XP);
        internal readonly int Free => Level-Spent;
        internal readonly bool Valid => Format==0 ?
            XP==0 && (Paid&~(Iron|Steel))==0 && InRange(2) && Spent<=((Paid&Iron)!=0?1:0)+((Paid&Steel)!=0?1:0) :
            Format==1 && XP>=0 && XP<=Rewards.Threshold(Max*5) && (Paid&~Rewards.Known)==0 &&
            (uint)OreXP<=Rewards.OreLimit && (uint)MetalXP<=Rewards.MetalLimit &&
            (uint)CraftXP<=Rewards.CraftLimit && (uint)Sites<=3 && InRange(Max) && Free>=0;
        readonly bool InRange(int max) => (uint)Strength<=max && (uint)Running<=max && (uint)Fortitude<=max &&
            (uint)Breathing<=max && (uint)Reach<=max;

        internal void Upgrade(int completed)
        {
            if(Format!=0) return;
            Format=1;
            int legacy=((Paid&Iron)!=0?1:0)+((Paid&Steel)!=0?1:0);
            XP=Rewards.Threshold(legacy+Spent);
            Strength*=2;
            Running*=2;
            Fortitude*=2;
            Breathing*=2;
            Reach*=2;
            if(legacy>0) Paid|=completed&Rewards.Known;
        }

        internal bool Earn(int quests)
        {
            Upgrade(quests);
            int added=quests&Rewards.Known&~Paid;
            if(added==0) return false;
            Paid|=added;
            foreach(var quest in QuestBits.Order)
                if((added&1<<(int)quest)!=0) Credit(Rewards.QuestXP(quest));
            return true;
        }

        void Credit(int amount) => XP=Math.Min(Rewards.Threshold(Max*5),XP+amount);

        bool Batch(int id,ref long counts,ref int total,int limit)
        {
            int shift=2*id;
            int count=(int)(counts>>shift&3);
            if(count>=Rewards.Batch.Length || total>=limit) return false;
            int amount=Math.Min(Rewards.Batch[count],limit-total);
            counts+=1L<<shift;
            total+=amount;
            Credit(amount);
            return true;
        }

        internal bool Land(int world,double latitude,double longitude)
        {
            if(Sites>=3 || (uint)world>=OceanWorld.WorldCount || !double.IsFinite(latitude) || !double.IsFinite(longitude)) return false;
            var site=new LandingSiteXP { World=world, Latitude=latitude, Longitude=longitude };
            if(Sites==0) { Start=site; Sites++; return false; }
            if(Start.Near(site) || Sites==2 && First.Near(site)) return false;
            if(Sites++==1) First=site;
            else Second=site;
            Credit(Rewards.Landing);
            return true;
        }

        internal bool Award(Experience source,int id)
        {
            Upgrade(0);
            switch(source)
            {
                case Experience.Ore when id>=(int)Matter.Quartz && id<=(int)Matter.Diamond && Smelt.Uses((Matter)id):
                    return Batch(id,ref Ores,ref OreXP,Rewards.OreLimit);
                case Experience.Smelt when id>0 && id<=(int)Substance.Alloy:
                    return Batch(id,ref Metals,ref MetalXP,Rewards.MetalLimit);
                case Experience.Build when id>0 && id<=(int)HomeKind.FieldDoor:
                    if((Built&1<<id)!=0 || (Built&(Built-1))!=0) return false;
                    Credit(Rewards.Structure[Built==0?0:1]);
                    Built|=1<<id;
                    return true;
                case Experience.Craft when CraftXP<Rewards.CraftLimit:
                    if(id>=256 && id<320 && (HomeRecipe.Known((HomeKind)(id-256)) || Print.SavedRow(id)>0))
                    {
                        long bit=1L<<(id-256);
                        if((Fittings&bit)!=0) return false;
                        Fittings|=bit;
                    }
                    else if(id>0 && id<64 && Print.SavedRow(id)>0)
                    {
                        if((Tools&(1L<<id))!=0) return false;
                        Tools|=1L<<id;
                    }
                    else return false;
                    CraftXP+=Rewards.Craft;
                    Credit(Rewards.Craft);
                    return true;
                default: return false;
            }
        }
    }

    [Serializable]
    internal struct LandingSiteXP
    {
        public int World;
        public double Latitude, Longitude;
        internal readonly bool Near(LandingSiteXP other)
        {
            if(World!=other.World) return false;
            double a=Math.Sin((Latitude-other.Latitude)*.5), b=Math.Sin((Longitude-other.Longitude)*.5);
            double limit=Math.Sin(.5*Rewards.SiteDistance/OceanWorld.RadiusOf(World));
            return a*a+Math.Cos(Latitude)*Math.Cos(other.Latitude)*b*b<limit*limit;
        }
    }

    internal sealed partial class HomeLedger
    {
        internal Action<int,Experience,int> Reward;
    }

    internal struct ExperienceReceipt
    {
        int xp,quests;
        float lastAward;
        string action;
        bool multipleActions;
        internal string Line { get; private set; }
        internal int StartLevel { get; private set; }
        internal int Points { get; private set; }
        internal readonly string LevelLine => $"Level {StartLevel+Points}    +{Points} {(Points==1?"point":"points")} in Attributes";

        internal void Add(PilotProgress before,PilotProgress after,Experience source,float now,bool visible)
        {
            // An overlapping level change outlasts the shorter XP merge window.
            if(!visible || Points==0) StartLevel=before.Level;
            Points=after.Level-StartLevel;
            if(!visible || now-lastAward>=.4f)
            {
                xp=quests=0;
                action=null;
                multipleActions=false;
            }
            lastAward=now;
            xp+=after.XP-before.XP;
            quests|=after.Paid&~before.Paid;
            string cause=source switch
            {
                Experience.Ore=>"Mining", Experience.Build=>"Building", Experience.Smelt=>"Smelting",
                Experience.Craft=>"First craft", Experience.Landing=>"First landing", _=>null
            };
            if(cause!=null)
            {
                multipleActions|=action!=null && action!=cause;
                action=cause;
            }
            Line=$"+{xp} XP   {Reason()}";
        }

        readonly string Reason()
        {
            if(multipleActions) return "Several actions";
            if(quests==0) return action??"Quest";
            bool several=(quests&(quests-1))!=0;
            if(action!=null) return action+(several?" + quests":" + quest");
            if(several) return "Quests";
            foreach(var quest in QuestBits.Order)
                if((quests&1<<(int)quest)!=0) return QuestBits.Name(quest);
            return "Quest";
        }
    }

    public sealed partial class Expedition
    {
        internal PilotProgress Attributes => progress;
        internal ExperienceReceipt Receipt;
        internal float ExperienceLeft;
        // The craft page and other windows can cover a whole level-up.
        // Spend the receipt's time only while the player can see it.
        internal void PaintedExperience()
        {
            ExperienceLeft-=UnityEngine.Time.unscaledDeltaTime;
        }
        internal bool LevelUp => Receipt.Points>0;
        internal int LevelBeforeNotice => Receipt.StartLevel;

        internal void Reward(int peer,Experience source,int id)
        {
            if(Creative || Crew is { Active:true, IsHost:false }) return;
            if(peer>0 && Crew is not { Active:true }) return;
            if(peer>0)
            {
                Crew.Get<CrewAttributes>().Award(peer,source,id);
                return;
            }
            var before=progress;
            if(progress.Award(source,id)) ShowExperience(before,source);
        }

        bool wasLanded;
        void CheckLanding()
        {
            bool landed=FreightLanded;
            if(landed && !wasLanded && !Creative)
            {
                var before=progress;
                if(progress.Land(OceanWorld.World,Latitude,SurfaceAngle)) ShowExperience(before,Experience.Landing);
            }
            wasLanded=landed;
        }

        void ShowExperience(PilotProgress before,Experience source)
        {
            if(progress.XP<=before.XP) return;
            Receipt.Add(before,progress,source,UnityEngine.Time.unscaledTime,ExperienceLeft>0);
            if(sounds) sounds.ExperienceEarned(progress.Level>before.Level);
            ExperienceLeft=LevelUp?4:2;
            AttributesChanged?.Invoke();
        }
    }
}
