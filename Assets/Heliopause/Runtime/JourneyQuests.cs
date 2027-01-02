using System;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Bit positions in the journey and the crew's home history. Append only.
    internal enum Quest { Iron, Room, Furnace, Graphite, Power, Steel, Seat, Lamp, Oil, Canister, Copper,
        Ridge, Linger, SuitWorkshop, Vacuum, Orbit, Nose, Horizon, Breath }

    internal static class QuestBits
    {
        // The list follows the route, independently of saved bit positions.
        internal static readonly Quest[] Route={ Quest.Iron, Quest.Room, Quest.Furnace, Quest.Graphite,
            Quest.Power, Quest.Steel, Quest.Lamp, Quest.Copper, Quest.Canister, Quest.Oil, Quest.Seat,
            Quest.Ridge, Quest.Linger, Quest.SuitWorkshop, Quest.Vacuum, Quest.Orbit, Quest.Nose, Quest.Horizon, Quest.Breath };

        // Enable each outing with its card and completion rule. They can ship in any order.
        internal static bool Available(Quest quest) => quest switch
        {
            Quest.Ridge=>true,
            Quest.Linger=>true,
            Quest.SuitWorkshop=>true,
            Quest.Vacuum=>true,
            Quest.Orbit=>true,
            Quest.Nose=>true,
            Quest.Horizon=>true,
            Quest.Breath=>true,
            _=>(uint)quest<=(uint)Quest.Copper
        };
        internal static readonly Quest[] Order=Array.FindAll(Route,Available);

        // The list needs only titles. Resolving a plan also surveys the workshop and stores.
        internal static string Name(Quest quest) => quest switch
        {
            Quest.Iron=>"First iron",
            Quest.Room=>"Your first building",
            Quest.Furnace=>"A furnace at home",
            Quest.Graphite=>"Find graphite",
            Quest.Power=>"Power the furnace",
            Quest.Steel=>"First steel",
            Quest.Canister=>"Oil canister",
            Quest.Seat=>"Table and chair",
            Quest.Lamp=>"A light to carry",
            Quest.Copper=>"Copper by air",
            Quest.Oil=>"Oil at home",
            Quest.Ridge=>"How high can I land?",
            Quest.Linger=>"Long enough to linger",
            Quest.SuitWorkshop=>"A workshop for suits",
            Quest.Vacuum=>"Dressed for vacuum",
            Quest.Orbit=>"Let go of thrust",
            Quest.Nose=>"Over the nose",
            Quest.Horizon=>"A second horizon",
            Quest.Breath=>"Breath on Lumen",
            _=>throw new ArgumentOutOfRangeException(nameof(quest))
        };
        internal static bool Optional(Quest q) => q is Quest.Copper or Quest.Seat or Quest.Canister or Quest.Oil || q>=Quest.Ridge;
        internal const int Canister=1<<(int)Quest.Canister;
        internal const int Seat=1<<(int)Quest.Seat;
        internal const int PackItems=Canister | 1<<(int)Quest.Iron | 1<<(int)Quest.Graphite | 1<<(int)Quest.Lamp;
        // The haul counts this pilot's pack and hold. The installed printer serves everyone.
        internal const int Personal=PackItems | 1<<(int)Quest.Ridge | 1<<(int)Quest.Linger | 1<<(int)Quest.Vacuum |
            1<<(int)Quest.Orbit | 1<<(int)Quest.Nose | 1<<(int)Quest.Horizon | 1<<(int)Quest.Breath;
        internal const int Oil=1<<(int)Quest.Oil;
        internal const int Copper=1<<(int)Quest.Copper;
        internal const int Workshop=Copper | Seat | Oil | 1<<(int)Quest.Room | 1<<(int)Quest.Furnace | 1<<(int)Quest.Power | 1<<(int)Quest.Steel |
            1<<(int)Quest.SuitWorkshop;

        internal static int Acquisition(Tool item)
        {
            if(item==Stuff.Item(Matter.Iron)) return 1<<(int)Quest.Iron;
            if(item==Stuff.Item(Matter.Graphite)) return 1<<(int)Quest.Graphite;
            if(item==Tool.Canister) return Canister;
            if(item==Tool.Lamp) return 1<<(int)Quest.Lamp;
            return 0;
        }
    }

    public sealed partial class Expedition
    {
        // Keep the canister separate from the table and chair. Only the latter
        // travel to another pilot, even if this pilot got the canister first.
        int personalQuests, announcedQuests;
        bool questsKept;
        int CompletedQuests => personalQuests | (Home?.Ledger.Workshop??0);
        internal bool QuestDone(Quest quest) => (CompletedQuests & 1<<(int)quest)!=0;
        // One receipt covers the whole crew. Nobody records whose hands did it.
        internal bool CrewQuest(Quest quest) => InCrew && QuestDone(quest) && (personalQuests & 1<<(int)quest)==0;
        bool InCrew => Crew is { Active:true } && (!Crew.IsHost || Crew.Pilots.Length>1);
        internal string QuestTick(Quest quest) => !InCrew?"Done":CrewQuest(quest)?"Crew":"You";
        internal event Action<Quest> QuestCompleted;

        void CheckPack()
        {
            if((personalQuests & QuestBits.PackItems)==QuestBits.PackItems) return;
            foreach(var slot in Pack.Store.Slots)
            {
                if(slot.Empty) continue;
                personalQuests|=QuestBits.Acquisition(slot.Item);
            }
        }

        internal void BeginQuests(JourneyRecord saved)
        {
            questsKept=false;
            ExperienceLeft=0;
            Receipt=default;
            Home.Ledger.Reward=Reward;
            wasLanded=false;
            lumenWalk=saved?.LumenWalk==true;
            lumenSearch=default;
            sawSwift=saved?.SawSwift==true;
            QuestPin=saved!=null && QuestBits.Available((Quest)saved.PinnedQuest)?(Quest)saved.PinnedQuest:Quest.Iron;
            QuestResultUntil=0;
            QuestsHidden=saved?.QuestsHidden==true;
            ManualOrePin=saved?.ManualOrePin==true && saved.PinnedQuest==(int)QuestPin &&
                QuestPin is Quest.Iron or Quest.Graphite;
            personalQuests=(saved?.PersonalQuests??0)&(QuestBits.Personal|QuestBits.Seat);
            Home.Ledger.Workshop|=(saved?.WorkshopQuests??0)&QuestBits.Workshop;
            // Old Learned includes ore flown straight into a box. Only collected
            // printer tools prove acquisition without a quest history.
            if(saved is { HasQuestHistory:false, Learned:not null })
            {
                if(Array.IndexOf(saved.Learned,(int)Tool.Lamp)>=0) personalQuests|=1<<(int)Quest.Lamp;
                if(Array.IndexOf(saved.Learned,(int)Tool.Canister)>=0) personalQuests|=QuestBits.Seat;
            }
            // Preserve both ticks for the returning pilot without sharing an
            // old personal canister with guests as a completed dining set.
            if(saved is { SplitQuests:false } && ((personalQuests|saved.WorkshopQuests)&QuestBits.Seat)!=0)
            {
                personalQuests|=QuestBits.Seat|QuestBits.Canister;
                if(!QuestsHidden && QuestPin==Quest.Seat && !QuestDone(Quest.Lamp)) QuestPin=Quest.Lamp;
            }
            Pack.Store.Changed=CheckPack;
            CheckPack();
            announcedQuests=CompletedQuests;
            if(Crew is { Active:true, IsHost:false })
            {
                // The first host reply may precede restoration of the visiting ship.
                progress=Crew.Get<CrewAttributes>()?.Confirmed??default;
                personalQuests|=progress.Paid&QuestBits.Personal;
            }
            else
            {
                progress=saved?.Attributes??default;
                progress.Earn(CompletedQuests);
            }
            AdvanceQuestPin();
        }

        internal void AdvanceQuestPin()
        {
            if(!QuestDone(QuestPin)) return;
            ManualOrePin=false;
            if(QuestsHidden || QuestBits.Optional(QuestPin)) return;
            for(int i=Array.IndexOf(QuestBits.Order,QuestPin)+1;i<QuestBits.Order.Length;i++)
            {
                var next=QuestBits.Order[i];
                if(QuestBits.Optional(next)) break;
                if(QuestDone(next)) continue;
                QuestPin=next;
                return;
            }
        }

        internal void QuietPackQuests() => announcedQuests|=personalQuests;

        internal void CaptureQuests(JourneyRecord state)
        {
            state.HasQuestHistory=true;
            state.SplitQuests=true;
            state.SawSwift=sawSwift;
            state.PinnedQuest=(int)QuestPin;
            state.QuestsHidden=QuestsHidden;
            state.ManualOrePin=ManualOrePin && !QuestDone(QuestPin);
            state.PersonalQuests=personalQuests;
            state.LumenWalk=lumenWalk;
            state.WorkshopQuests=Home.Ledger.Workshop;
            state.Attributes=progress;
            if(Crew is not { Active:true, IsHost:false }) state.Attributes.Earn(CompletedQuests);
        }

        internal void HearWorkshop(int bits,bool replay)
        {
            Home.Ledger.Workshop|=bits;
            if(replay) announcedQuests|=bits;
        }

        // Remember the chosen landing through coasting, gear changes and automatic braking.
        HomeSite landingHome;
        void TrackHomeLanding()
        {
            if(Seat!=Station.Helm || !LandingApproach || hands.Climb>0 || hands.Go!=0 || hands.Side!=0)
                landingHome=null;
            else if(landingHome==null && (SoftSink || hands.Climb<0))
                landingHome=Home.NearestOwn(HomeCable.Length);
        }

        internal bool AboveVesper => InOrbit && Path.World==0 && !Route.Active && Crew?.Visiting!=true;
        internal bool CoastingPath => AboveVesper && !Debris.Anchored && Path.OrbitSafe;
        internal bool GuidingOrbit => QuestPin==Quest.Orbit && !QuestsHidden && !QuestDone(Quest.Orbit) &&
            Seat==Station.Helm && Crew?.Visiting!=true && OceanWorld.World==0 && !Route.Active;

        // Deliver after the transaction, never from inside a store or ledger edit.
        void AnnounceQuests()
        {
            TrackHomeLanding();
            CheckSuitHaul();
            if(!QuestDone(Quest.Nose) && !Lost && Hull==ShipType.Swift && Crew?.Visiting!=true)
            {
                if(!sawSwift && LookingAtSwift && !ChangingSeat && !Halted && !Reading && !Map.Open && !QuestsOpen && !Pack.Open)
                    sawSwift=true;
                if(sawSwift && !Walk.Floating && !Outside && !DoorOpen && Outfits.Suited(Outfit) && !OnSuit && (RefillingSuit || Air>=99))
                    personalQuests|=1<<(int)Quest.Nose;
            }
            if(!QuestDone(Quest.Ridge) && AtRidge() && LookingBack())
                personalQuests|=1<<(int)Quest.Ridge;
            TrackLumen();
            if(!QuestDone(Quest.Orbit) && !Lost && !EngineOn && EngineSpool==0 && CoastingPath)
                personalQuests|=1<<(int)Quest.Orbit;
            if(outfit==Outfit.Field && suitSeconds>=SuitCapacity && ObservedHull==ShipType.Swift && !Outside && !Lost)
                personalQuests|=1<<(int)Quest.Vacuum;
            if(Goods.Own.Finished && Goods.Own.Recipe==Print.Row(Tool.Canister))
                personalQuests|=QuestBits.Canister;
            if(Crew is { Active:true, IsHost:false })
                Crew.Get<CrewAttributes>().Report(personalQuests&QuestBits.Personal);
            else
            {
                CheckLanding();
                var before=progress;
                if(progress.Earn(CompletedQuests)) ShowExperience(before,Experience.Quest);
            }
            int added=CompletedQuests & ~announcedQuests;
            if(Lost && !questsKept)
            {
                questsKept=true;
                if(Crew is { Active:true }) Crew.KeepLostQuests();
                else Journey.KeepLostQuests(this);
            }
            // Give the display one frame to claim the tick. If no card was
            // painted, the next update can move on without waiting for it.
            if((added & 1<<(int)QuestPin)==0 && UnityEngine.Time.unscaledTime>=QuestResultUntil)
                AdvanceQuestPin();
            if(added==0) return;
            announcedQuests|=added;
            foreach(var quest in QuestBits.Order)
                if((added & 1<<(int)quest)!=0) QuestCompleted?.Invoke(quest);
        }
    }

    public sealed partial class CrewSession
    {
        internal void KeepLostQuests()
        {
            if(coming==null) Journey.KeepLostQuests(game,notes,seed);
        }
    }

    public static partial class Journey
    {
        internal static void KeepLostQuests(Expedition game)
        {
            if(owner==game) KeepLostQuests(game,store,seed);
        }

        // Keep the safe checkpoint intact. Quest receipts and permanent choices survive the loss.
        internal static void KeepLostQuests(Expedition game,JourneyStore shelf,uint session)
        {
            if(shelf?.Latest is not JourneyRecord saved || saved.Seed!=session) return;
            var next=saved.Copy();
            game.CaptureQuests(next);
            if(game.Crew is { Active:true, IsHost:true }) game.Crew.CaptureGuestAttributes(next);
            else if(next.PersonalQuests==saved.PersonalQuests && next.WorkshopQuests==saved.WorkshopQuests &&
                next.Attributes.Equals(saved.Attributes)) return;
            if(!shelf.Write(next)) game.CrewNotice(shelf.Problem);
        }
    }

    internal sealed partial class HomeSite
    {
        // Only accepted sites point to the ledger. Previews never earn ticks.
        internal HomeLedger QuestLedger;
    }

    internal sealed partial class HomeLedger
    {
        internal int Workshop;

        // Called with an installed furnace, even while it is idle.
        internal void CheckPower(HomeSite site)
        {
            if((Workshop & 1<<(int)Quest.Power)==0 && !HomeField.Cold(site))
                Workshop|=1<<(int)Quest.Power;
        }

        internal void CheckRoom(HomeSite site)
        {
            if(site.Rooms.Count==0 || (Workshop & 1<<(int)Quest.Room)!=0) return;
            if(site.Power.Dark)
                foreach(var part in site.Parts.Values) if(part.Kind==HomeKind.FieldDoor) return;
            Workshop|=1<<(int)Quest.Room;
        }

        internal void CheckSuitPrinter(HomeSite site)
        {
            if((Workshop & 1<<(int)Quest.SuitWorkshop)!=0 || !site.Power.PanelsPowered || HomeField.Cold(site)) return;
            foreach(var printer in site.Printers.Values)
                if(!printer.State.Starved)
                {
                    Workshop|=1<<(int)Quest.SuitWorkshop;
                    return;
                }
        }

        internal void CheckWorkshop(HomeSite site,bool restoring=false)
        {
            site.QuestLedger=this;
            CheckRoom(site);
            CheckSuitPrinter(site);
            bool table=false,chair=false;
            foreach(var fitting in site.Fittings.Values)
            {
                if(fitting.Kind==HomeKind.Table) table=true;
                if(fitting.Kind==HomeKind.Chair) chair=true;
                if(fitting.Kind!=HomeKind.Furnace) continue;
                Workshop|=1<<(int)Quest.Furnace;
                CheckPower(site);
                if(!restoring || !site.Furnaces.TryGetValue(fitting.Id,out var fire) ||
                    !site.Lockers.TryGetValue(fitting.Id,out var tray)) continue;
                Workshop|=fire.PastMelts;
                for(int i=Furnace.Half;i<tray.Slots.Length;i++)
                    if(tray.Slots[i].Item==Tool.Steel && !tray.Slots[i].Empty)
                        Workshop|=1<<(int)Quest.Power | 1<<(int)Quest.Steel;
            }
            if(table && chair) Workshop|=QuestBits.Seat;
        }
    }
}
