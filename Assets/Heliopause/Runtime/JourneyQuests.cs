using System;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Bit positions in the journey and the crew's home history. Append only.
    internal enum Quest { Iron, Room, Furnace, Graphite, Power, Steel, SeatOrCanister, Lamp, Oil }

    internal static class QuestBits
    {
        internal const int Seat=1<<(int)Quest.SeatOrCanister;
        internal const int Personal=Seat | 1<<(int)Quest.Iron | 1<<(int)Quest.Graphite | 1<<(int)Quest.Lamp;
        internal const int Oil=1<<(int)Quest.Oil;
        internal const int Workshop=Seat | Oil | 1<<(int)Quest.Room | 1<<(int)Quest.Furnace | 1<<(int)Quest.Power | 1<<(int)Quest.Steel;

        internal static int Acquisition(Tool item)
        {
            if(item==Stuff.Item(Matter.Iron)) return 1<<(int)Quest.Iron;
            if(item==Stuff.Item(Matter.Graphite)) return 1<<(int)Quest.Graphite;
            if(item==Tool.Lamp) return 1<<(int)Quest.Lamp;
            return item==Tool.Canister?Seat:0;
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
        internal event Action<Quest> QuestCompleted;

        void CheckPack()
        {
            if(personalQuests==QuestBits.Personal) return;
            foreach(var slot in Pack.Store.Slots)
                if(!slot.Empty) personalQuests|=QuestBits.Acquisition(slot.Item);
        }

        internal void BeginQuests(JourneyRecord saved)
        {
            questsKept=false;
            QuestResultUntil=0;
            QuestPin=saved!=null && (uint)saved.PinnedQuest<=(uint)Quest.Oil?(Quest)saved.PinnedQuest:Quest.Iron;
            QuestsHidden=saved?.QuestsHidden==true;
            personalQuests=(saved?.PersonalQuests??0)&QuestBits.Personal;
            Home.Ledger.Workshop|=(saved?.WorkshopQuests??0)&QuestBits.Workshop;
            // Old Learned includes ore flown straight into a box. Only the
            // printer's collected tools prove a past acquisition on their own.
            if(saved is { HasQuestHistory:false, Learned:not null })
                foreach(int item in saved.Learned)
                    if(item==(int)Tool.Lamp || item==(int)Tool.Canister)
                        personalQuests|=QuestBits.Acquisition((Tool)item);
            Pack.Store.Changed=CheckPack;
            CheckPack();
            announcedQuests=CompletedQuests;
            if(Crew is { Active:true, IsHost:false })
            {
                // The first host reply may precede restoration of the visiting ship.
                progress=Crew.Get<CrewAttributes>()?.Confirmed??default;
                personalQuests|=progress.Paid&PilotProgress.Iron;
            }
            else
            {
                progress=saved?.Attributes??default;
                progress.Earn(CompletedQuests);
            }
            AdvanceQuestPin();
        }

        // Only the first eight are guided. Later quests are chosen in the list.
        void AdvanceQuestPin()
        {
            if(QuestsHidden || QuestPin>=Quest.Lamp || !QuestDone(QuestPin)) return;
            for(var next=QuestPin+1;next<=Quest.Lamp;next++)
                if(!QuestDone(next))
                {
                    QuestPin=next;
                    return;
                }
        }

        internal void QuietPackQuests() => announcedQuests|=personalQuests;

        internal void CaptureQuests(JourneyRecord state)
        {
            state.HasQuestHistory=true;
            state.PinnedQuest=(int)QuestPin;
            state.QuestsHidden=QuestsHidden;
            state.PersonalQuests=personalQuests;
            state.WorkshopQuests=Home.Ledger.Workshop;
            state.Attributes=progress;
            if(Crew is not { Active:true, IsHost:false }) state.Attributes.Earn(CompletedQuests);
        }

        internal void HearWorkshop(int bits,bool replay)
        {
            Home.Ledger.Workshop|=bits;
            if(replay) announcedQuests|=bits;
        }

        // Deliver after the transaction, never from inside a store or ledger edit.
        void AnnounceQuests()
        {
            if(Crew is not { Active:true, IsHost:false } && progress.Earn(CompletedQuests))
                AttributesChanged?.Invoke();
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
            for(var quest=Quest.Iron;quest<=Quest.Oil;quest++)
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

        internal void CheckWorkshop(HomeSite site,bool restoring=false)
        {
            site.QuestLedger=this;
            if(site.Rooms.Count>0) Workshop|=1<<(int)Quest.Room;
            bool table=false,chair=false;
            foreach(var fitting in site.Fittings.Values)
            {
                if(fitting.Kind==HomeKind.Table) table=true;
                if(fitting.Kind==HomeKind.Chair) chair=true;
                if(fitting.Kind!=HomeKind.Furnace) continue;
                if(!site.Lockers.TryGetValue(fitting.Id,out var tray)) continue;
                // Observe the accepted store, including crew transfers, before
                // a hot furnace has a chance to consume its first load.
                if(tray.Changed==null)
                {
                    void CheckIron()
                    {
                        if(tray.Holds(Stuff.Item(Matter.Iron))>0) Workshop|=1<<(int)Quest.Furnace;
                    }
                    tray.Changed=CheckIron;
                    CheckIron();
                }
                CheckPower(site);
                if(!restoring || !site.Furnaces.TryGetValue(fitting.Id,out var fire)) continue;
                Workshop|=fire.PastMelts;
                if(fire.State.Recipe==Smelt.Row(Matter.Iron)) Workshop|=1<<(int)Quest.Furnace;
                for(int i=Furnace.Half;i<tray.Slots.Length;i++)
                    if(tray.Slots[i].Item==Tool.Steel && !tray.Slots[i].Empty)
                        Workshop|=1<<(int)Quest.Furnace | 1<<(int)Quest.Power | 1<<(int)Quest.Steel;
            }
            if(table && chair) Workshop|=QuestBits.Seat;
        }
    }
}
