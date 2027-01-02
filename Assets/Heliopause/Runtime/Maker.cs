using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // What a machine shows of itself. Everything that moves, glows and grows is
    // drawn from this alone, so a friend sees the same machine at the same work.
    internal struct MakerState
    {
        internal const byte Printer=0, Furnace=1, HomePrinter=2;
        internal byte Kind;
        internal byte Recipe;   // Row in Print.Table or Smelt.Table, counted from one. Zero is nothing.
        internal float Done;    // From 0 to 1. A finished thing lies in the tray at 1 until somebody takes it.
        internal bool Running, Starved;
        // What it gets of all that it could take, from 0 to 1. Fire and stream go with it.
        internal float Heat;
        // The canister that stands on it and pays with its oil: the grams left in it and one. Zero is none.
        internal ushort Can;
        internal byte WirePercent; // Furnace display only. The host keeps the exact bath.
        internal readonly bool Waiting => Kind==HomePrinter && Recipe!=0 && !Running && Done==0;
        internal readonly bool Finished => Recipe!=0 && Done>=1 && !Running;
        internal readonly bool Valid => Kind<=HomePrinter && WirePercent<100 && (Kind==Furnace || WirePercent==0) && Done is >=0 and <=1 && (Can==0 || Can<=ItemStack.OilCapacity+1 && Recipe>0 && Recipe<=Print.Table.Length && Kind==Printer && Print.Table[Recipe-1].OilGrams>0) &&
            (Recipe==0 || (Kind==Furnace?Recipe<=Smelt.Table.Length:Kind==HomePrinter?Print.AtHome(Recipe):Print.Aboard(Recipe)));
        // The same to the eye. Whoever watches runs the work on by himself in between.
        internal readonly bool Same(in MakerState o) => Kind==o.Kind && Recipe==o.Recipe && Running==o.Running && Starved==o.Starved && Can==o.Can && WirePercent==o.WirePercent && Math.Abs(Done-o.Done)<.004f && Math.Abs(Heat-o.Heat)<.04f;

        internal readonly void Write(BinaryWriter w)
        {
            w.Write(Kind); w.Write(Recipe); w.Write(Done);
            w.Write((byte)((Running?1:0)|(Starved?2:0)|(int)(Math.Clamp(Heat,0,1)*31+.5f)<<2)); w.Write(Can);
            if(Kind==Furnace) w.Write(WirePercent);
        }
        internal static bool Read(BinaryReader r,out MakerState state)
        {
            state=new MakerState { Kind=r.ReadByte(), Recipe=r.ReadByte(), Done=r.ReadSingle() };
            byte flags=r.ReadByte();
            (state.Running,state.Starved,state.Heat)=((flags&1)!=0,(flags&2)!=0,(flags>>2)/31f);
            state.Can=r.ReadUInt16();
            if(state.Kind==Furnace) state.WirePercent=r.ReadByte();
            return state.Valid && flags<128;
        }
    }

    [Serializable]
    internal struct MakerRecord
    {
        public int Ore; // Smelt.SaveKey, zero when idle.
        public int Operator;
        public float Done, Grade;
        // Parts of a bar in the bath by material, and of a lump in the hopper by ore.
        public float[] Bath, Left;
    }

    // A furnace. Its store has ore in the first half and bars in the second. It
    // knows what it can make from what lies in it, whoever put it where.
    internal sealed class Furnace
    {
        // The most it takes. With less it melts as much slower, and below Least hardly at all.
        internal const float KW=20, Least=1;
        internal const int Half=ItemStore.Locker/2;
        internal int Operator; // Last pilot to supply the input tray.
        internal MakerState State=new() { Kind=MakerState.Furnace };
        // There was no room for the last bars.
        internal bool Full { get; private set; }
        float grade;
        readonly float[] bath=new float[Stuff.Kinds], left=new float[Stuff.Ores];

        internal static ref readonly Smelt Row(in MakerState state) => ref Smelt.Table[Math.Max(0,state.Recipe-1)];
        ref float Left(Matter ore) => ref left[(int)ore-(int)Matter.Quartz];

        // A row that everything lies here for, or zero. The metal with the fewest bars in the tray has its turn,
        // a few bars at a time, so whoever waits has some of each soon and not all of one first.
        const int Lead=4;
        int former=-1;
        internal int Next(ItemStore store)
        {
            int best=-1, least=int.MaxValue;
            for(int i=0;i<Smelt.Table.Length;i++)
            {
                ref readonly var row=ref Smelt.Table[i];
                if(store.Holds(row.Input)<row.Batch || Lacks(store,i)>=0 || !row.Charcoal && !Spare(store,i)) continue;
                int made=store.Holds(Stuff.Item(Smelt.Table[i].Makes))-(i==former?Lead-1:0);
                if(made<least) (best,least)=(i,made);
            }
            return best+1;
        }

        // Quartz and graphite are not melted away while a better metal still needs them.
        bool Spare(ItemStore store,int row)
        {
            var ore=Smelt.Table[row].Main;
            float needed=1-Left(ore);
            for(int i=0;i<row;i++)
            {
                if(Lacks(store,i)>=0) continue;
                foreach(var part in Smelt.Table[i].With) if(part.Ore==ore || part.Or==ore) needed+=part.Share*store.Holds(Smelt.Table[i].Input);
            }
            return store.Holds(Stuff.Item(ore))>=needed-1e-3f;
        }

        // Which additive of a row is missing, or less than zero.
        internal int Lacks(ItemStore store,int row)
        {
            var with=Smelt.Table[row].With;
            for(int i=0;i<with.Length;i++) if(Source(store,with[i])==Matter.Air) return i;
            return -1;
        }
        Matter Source(ItemStore store,in Smelt.Part part)
        {
            foreach(var ore in new[]{part.Ore,part.Or})
                if(ore!=Matter.Air && (Left(ore)>=part.Share-1e-4f || store.Holds(Stuff.Item(ore))>0)) return ore;
            return Matter.Air;
        }

        // Somebody is still putting things in, and the first of them is not melted
        // away on its own. Nobody does while the home is alone.
        const float Pause=4;
        int seen=-1;
        // A dedicated server may run many historical steps in one Unity frame.
        internal double? ServerTime;
        double since=double.NegativeInfinity;
        bool Calm(ItemStore store)
        {
            double now=ServerTime??Time.time;
            if(seen!=store.Revision) { since=seen<0?double.NegativeInfinity:now; seen=store.Revision; }
            return now-since>=Pause;
        }

        internal bool Busy(ItemStore store,bool live) => State.Recipe!=0?State.Done<1 || Fits(store):(!live || Calm(store)) && Next(store)!=0;

        // What it would still take to melt everything in here, a little too much rather than too little.
        internal double Due(ItemStore store)
        {
            double sum=State.Recipe!=0?(1-State.Done)*Row(State).KWh:0;
            foreach(var row in Smelt.Table) sum+=store.Holds(row.Input)/row.Batch*row.KWh;
            return sum;
        }

        // A long step can exhaust an additive or fill the drawer. Run the same
        // batch choices on a private copy before drawing from the battery.
        Furnace preview;
        ItemStore tray;
        internal double SleepingKW { get; private set; }
        internal double Request(ItemStore store,double seconds)
        {
            if(seconds<=0) return KW;
            double budget=KW*seconds/3600;
            if(State.Recipe!=0 && (1-State.Done)*Row(State).KWh>=budget) return SleepingKW=KW;
            preview??=new Furnace();
            tray??=new ItemStore(store.Slots.Length);
            store.Slots.CopyTo(tray.Slots,0);
            tray.Open=store.Open;
            tray.Reserved=store.Reserved;
            preview.State=State;
            preview.grade=grade;
            preview.former=former;
            bath.CopyTo(preview.bath,0);
            left.CopyTo(preview.left,0);
            double unused=preview.Run(tray,budget,false,false);
            return SleepingKW=(budget-unused)*3600/seconds;
        }

        // Seconds until all of it is melted, as fast as it goes now. Zero when it does not go.
        internal double Left(ItemStore store) => State.Running && !State.Starved && State.Heat>0?Due(store)*3600/(KW*State.Heat):0;

        bool Start(ItemStore store)
        {
            int next=Next(store);
            if(next==0) return false;
            ref readonly var row=ref Smelt.Table[next-1];
            foreach(var part in row.With)
            {
                var ore=Source(store,part);
                ref float rest=ref Left(ore);
                if(rest<part.Share-1e-4f) { store.Take(Stuff.Item(ore)); rest+=1; }
                rest=Math.Max(0,rest-part.Share);
            }
            grade=(float)store.Spent(row.Input);
            // Next checked the full batch. Draw whole stacks before splitting the last one.
            int remaining=row.Batch;
            for(int i=store.Slots.Length-1;i>=0 && remaining>0;i--)
                if(store.Slots[i].Item==row.Input) remaining-=store.Draw(i,remaining);
            State.Recipe=(byte)next;
            State.Done=0;
            former=next-1;
            seen=store.Revision;
            return true;
        }

        // Puts a charge that is not melted yet back into the empty tray as the whole lumps that went in.
        // The pause gives somebody the time to take them out before they slide down again.
        internal void Unload(ItemStore store)
        {
            if(State.Recipe==0 || State.Done>=1) return;
            ref readonly var row=ref Row(State);
            if(row.Charcoal) store.Put(row.Input,row.Batch,-1);
            else store.Add(Stuff.Lump(row.Main,grade));
            foreach(var part in row.With)
            {
                // The rest of the lump tells which of two ores went in.
                var ore=part.Or!=Matter.Air && Left(part.Ore)<=0 && Left(part.Or)>0?part.Or:part.Ore;
                ref float rest=ref Left(ore);
                rest+=part.Share;
                if(rest<1-1e-4f) continue;
                // Nobody kept its grade. Good ore gives what the table says.
                store.Add(Stuff.Lump(ore,.6f));
                rest=Math.Max(0,rest-1);
            }
            State=new() { Kind=MakerState.Furnace };
            UpdateWire();
            (seen,since)=(store.Revision,Time.time);
        }

        static int WholeBars(float rest,in Smelt row,float grade) => (int)(rest+row.Output(grade)+1e-4f);
        int Ready => WholeBars(bath[(int)Row(State).Makes],Row(State),grade);

        // Even the poorest Copper yields 0.75 Wire, so a second lump always finishes one.
        internal static int CopperForWire(Furnace oven,float grade)
        {
            ref readonly var row=ref Smelt.Table[Smelt.Row(Matter.Copper)-1];
            return WholeBars(oven?.bath[(int)Substance.Wire]??0,row,grade)>0?1:2;
        }

        internal int WirePercent => State.WirePercent;
        // Round down so a nearly full bath never promises a finished Wire.
        void UpdateWire() => State.WirePercent=(byte)Math.Clamp((int)(bath[(int)Substance.Wire]*100),0,99);
        // Include the fractional bar and the charge already removed from the tray.
        internal float InProcess(Substance bar) => bath[(int)bar]+
            (State.Recipe!=0 && Row(State).Makes==bar?Row(State).Output(grade):0);
        internal float Additive(Matter ore) => Left(ore);
        internal int Pending(Substance bar) => State.Recipe!=0 && Row(State).Makes==bar?Ready:0;
        bool Fits(ItemStore store)
        {
            var item=Stuff.Item(Row(State).Makes);
            int room=0;
            foreach(var s in store.Slots) room+=s.Empty?Stuff.Bars:s.Item==item?Stuff.Bars-s.Count:0;
            return room>=Ready;
        }

        // Works with so much energy and gives back what it did not need.
        internal double Run(ItemStore store,double kWh,bool thin,bool live,HomeLedger ledger=null)
        {
            Full=false;
            State.Starved=false;
            for(int guard=0;guard<4096;guard++)
            {
                // Busy still requests power for a ready tray. Draw the batch only when it can heat.
                if(State.Recipe==0 && (kWh<=0 || live && !Calm(store) || !Start(store))) { State.Running=false; return kWh; }
                if(State.Done<1)
                {
                    double all=Row(State).KWh, part=Math.Min((1-State.Done)*all,Math.Max(0,kWh));
                    if(part>0 && ledger!=null) ledger.Workshop|=1<<(int)Quest.Power;
                    kWh-=part;
                    State.Done=(float)Math.Min(1,State.Done+part/all);
                    if(State.Done<1-1e-6f) { State.Running=true; State.Starved=thin; return 0; }
                    State.Done=1;
                }
                if(!Fits(store)) { Full=true; State.Running=false; return kWh; }
                int bars=Ready;
                ref float melt=ref bath[(int)Row(State).Makes];
                // Ready rounds up within a tolerance. A negative trace would invalidate the entire saved pot.
                melt=Math.Max(0,melt+Row(State).Output(grade)-bars);
                UpdateWire();
                for(int i=0;i<bars;i++)
                    if(store.Add(Stuff.Item(Row(State).Makes),Half) && ledger!=null && Row(State).Makes==Substance.Steel)
                        ledger.Workshop|=1<<(int)Quest.Steel;
                if(bars>0) ledger?.Reward?.Invoke(Operator,Experience.Smelt,(int)Row(State).Makes);
                seen=store.Revision;
                State.Recipe=0;
                State.Done=0;
            }
            return kWh;
        }

        // Until delivery the whole bar stays in its saved slot. Only the wait
        // starts over on Continue. All floor fittings share this home's circuit.
        const double Interval=2;
        double elapsed;
        internal void Deliver(HomeSite site,ItemStore store,double seconds)
        {
            if(seconds<=0) { elapsed=0; return; }
            elapsed+=seconds;
            while(elapsed>=Interval)
            {
                if(!Pass(site,store)) { elapsed=0; break; }
                elapsed-=Interval;
            }
        }

        bool Pass(HomeSite site,ItemStore store)
        {
            for(int i=0;i<store.Slots.Length;i++)
            {
                var item=store.Slots[i].Item;
                if(!Stuff.IsMaterial(item)) continue;
                ItemStore to=null;
                int target=-1;
                bool requested=false;
                foreach(var f in site.Fittings.Values)
                {
                    if(f.Kind!=HomeKind.Printer || !site.Lockers.TryGetValue(f.Id,out var printer)) continue;
                    var state=Benches.State(site,f.Id);
                    if(state.Running) continue;
                    int slot=printer.Room(item);
                    if(slot<0) continue;
                    bool need=false;
                    if(state.Waiting)
                    {
                        foreach(var (what,count) in Print.Table[state.Recipe-1].Cost)
                            if(Stuff.Item(what)==item) need=printer.Holds(item)<count;
                        if(!need) continue;
                    }
                    if(to==null || (need!=requested?need:printer.Kg<to.Kg)) (to,target,requested)=(printer,slot,need);
                }
                if(to==null) continue;
                // A delivery is not somebody filling the hopper. Keep Calm's pause for hand edits only.
                bool known=seen==store.Revision;
                if(!Items.Move(store,i,store.Revision,to,target,to.Revision,1)) continue;
                if(known) seen=store.Revision;
                return true;
            }
            return false;
        }

        // A validated bath remainder proves a finished melt. Both steel
        // recipes yield at least one whole bar even at the lowest grade.
        internal int PastMelts
        {
            get
            {
                if(bath[(int)Substance.Steel]>0) return 1<<(int)Quest.Power | 1<<(int)Quest.Steel;
                return State.Done>0 || Array.Exists(bath,x=>x>0)?1<<(int)Quest.Power:0;
            }
        }

        internal bool HasContents => State.Recipe!=0 || Array.Exists(left,x=>x>0) || Array.Exists(bath,x=>x>0);

        internal MakerRecord Capture() => new() { Operator=Operator, Ore=State.Recipe==0?0:Row(State).SaveKey, Done=State.Done, Grade=grade, Bath=(float[])bath.Clone(), Left=(float[])left.Clone() };
        internal void Restore(in MakerRecord saved)
        {
            int recipe=Smelt.SavedRow(saved.Ore);
            // Unity leaves out what an older save does not have.
            if(saved.Bath?.Length!=bath.Length || saved.Left?.Length!=left.Length || saved.Ore!=0 && recipe==0 ||
                !(saved.Done is >=0 and <=1) || !(saved.Grade is >=0 and <=Stuff.Richest)) return;
            foreach(float part in saved.Bath) if(!(part is >=0 and <1.01f)) return;
            foreach(float part in saved.Left) if(!(part is >=0 and <1.01f)) return;
            Operator=Math.Max(0,saved.Operator);
            State.Recipe=(byte)recipe;
            State.Done=State.Recipe==0?0:saved.Done;
            State.Running=State.Recipe!=0 && saved.Done<1;
            grade=saved.Grade;
            saved.Bath.CopyTo(bath,0);
            UpdateWire();
            saved.Left.CopyTo(left,0);
        }
    }

    // The large printer of a home and what it is at. Every machine follows the same state.
    internal sealed class Bench
    {
        internal MakerState State=new() { Kind=MakerState.HomePrinter };
    }

    internal static class Benches
    {
        // With less of what it wants than this it stands still.
        const float Least=.05f;

        internal static Bench Of(HomeSite site,ushort id)
        {
            if(!site.Printers.TryGetValue(id,out var bench)) site.Printers[id]=bench=new Bench();
            return bench;
        }

        // Once the tray is empty the work is over, whoever took it out.
        internal static MakerState State(HomeSite site,ushort id) =>
            site.Printers.TryGetValue(id,out var bench) && !(bench.State.Finished && site.Lockers.TryGetValue(id,out var tray) && Print.Table[bench.State.Recipe-1].OutputSlot(tray)<0)?
                bench.State:new MakerState { Kind=MakerState.HomePrinter };

        // The bars in a thing that is not ready.
        internal static HomeCost Paid(HomeSite site,ushort id) => State(site,id) is { Running:true, Recipe:>0 } state?Print.Table[state.Recipe-1].Price:default;

        internal const string Complete="Ready to print";
        internal static HomeCost Shortfall(ItemStore tray,in MakerState state) =>
            Print.Table[state.Recipe-1].Price.Beyond(HomeLedger.Bars(tray,null));

        internal static string Missing(ItemStore tray,in MakerState state)
        {
            ref readonly var row=ref Print.Table[state.Recipe-1];
            if(tray.Free(row.Makes)<0) return "Clear a place in the printer";
            var shortfall=Shortfall(tray,state);
            return shortfall.Kg>0?"Needs "+shortfall.Words:Complete;
        }

        // Only the tray stays with the machine when the pilot goes away.
        internal static void StartOrders(HomeSite site)
        {
            foreach(var pair in site.Printers)
            {
                ref var state=ref pair.Value.State;
                if(!state.Waiting) continue;
                var tray=site.Lockers[pair.Key];
                ref readonly var row=ref Print.Table[state.Recipe-1];
                if(row.Fitting!=HomeKind.None || row.Price.Short(HomeLedger.Bars(tray,null))!=HomeRefusal.None || tray.Free(row.Makes)<0) continue;
                HomeLedger.Shift(tray,null,default(HomeCost)-row.Price);
                state.Running=true;
            }
        }

        // In kW. For a long step in the past it is no more than the work needs.
        internal static double Load(HomeSite site,double seconds)
        {
            double sum=0;
            foreach(var bench in site.Printers.Values) if(bench.State.Running) sum+=Want(bench.State,seconds);
            return sum;
        }
        static double Want(in MakerState state,double seconds)
        {
            ref readonly var row=ref Print.Table[state.Recipe-1];
            return seconds>0?Math.Min(row.KW,(1-state.Done)*row.KWh*3600/seconds):row.KW;
        }

        // Works with its part of so much energy and gives back what it did not need.
        internal static double Run(HomeSite site,double kWh,double kW,float share,double seconds)
        {
            double left=kWh;
            foreach(var pair in site.Printers)
            {
                ref var state=ref pair.Value.State;
                if(!state.Running) continue;
                ref readonly var row=ref Print.Table[state.Recipe-1];
                double part=Math.Min((1-state.Done)*(double)row.KWh,kWh*Want(state,seconds)/kW);
                left-=part;
                state.Done=(float)Math.Min(1,state.Done+part/row.KWh);
                state.Heat=share;
                state.Starved=share<Least;
                if(state.Done<1-1e-6f) continue;
                state=new MakerState { Kind=MakerState.HomePrinter, Recipe=state.Recipe, Done=1 };
                // Deliveries pause during a print to keep the output slot free.
                site.Lockers[pair.Key].Add(row.Thing);
            }
            return left;
        }

        internal static void Restore(HomeSite site,ushort id,int makes,float done,bool waiting)
        {
            int row=Print.SavedRow(makes);
            if(!Print.AtHome(row) || !(done is >=0 and <=1)) return;
            Of(site,id).State=new MakerState { Kind=MakerState.HomePrinter, Recipe=(byte)row, Done=done, Running=done<1 && !(waiting && done==0) };
        }
    }

    // The furnaces and printers of one home share what its power gives them.
    internal static class Furnaces
    {
        internal static Furnace Of(HomeSite site,ushort id)
        {
            if(!site.Furnaces.TryGetValue(id,out var furnace)) site.Furnaces[id]=furnace=new Furnace();
            return furnace;
        }

        // In kW. For a long step in the past it is no more than the ore needs.
        internal static double Load(HomeSite site,double seconds=0)
        {
            double sum=Benches.Load(site,seconds);
            foreach(var f in site.Fittings.Values)
                if(f.Kind==HomeKind.Furnace && site.Lockers.TryGetValue(f.Id,out var store) && Of(site,f.Id) is var furnace && furnace.Busy(store,seconds<=0))
                    sum+=furnace.Request(store,seconds);
            return sum;
        }

        internal static void Run(HomeSite site,bool live,double seconds)
        {
            // Match Idle's instantaneous demand and Settle's average over a long step.
            double span=live?0:seconds;
            double kWh=site.Power.Heated(), flow=site.Power.Now.Heat, print=Benches.Load(site,span);
            if(print>0)
            {
                double all=Load(site,span), part=kWh*print/all;
                kWh+=Benches.Run(site,part,print,(float)Math.Clamp(flow/all,0,1),span)-part;
                flow*=1-print/all;
            }
            double demand=0;
            bool feed=false;
            foreach(var f in site.Fittings.Values)
                if(f.Kind==HomeKind.Printer) feed=true;
                else if(f.Kind==HomeKind.Furnace && site.Lockers.TryGetValue(f.Id,out var store) && Of(site,f.Id) is var oven && oven.Busy(store,live))
                    demand+=live?Furnace.KW:oven.SleepingKW;
            if(feed) site.QuestLedger?.CheckSuitPrinter(site);
            if(!feed || !site.Power.PanelsPowered) seconds=0;
            double share=demand>0?flow/demand:0;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.Furnace || !site.Lockers.TryGetValue(f.Id,out var store)) continue;
                var furnace=Of(site,f.Id);
                site.QuestLedger?.CheckPower(site);
                bool works=furnace.Busy(store,live);
                // A nearly finished melt must not strand another furnace's share.
                double want=works?(live?Furnace.KW:furnace.SleepingKW):0;
                double part=demand>0?kWh*want/demand:0;
                float each=(float)(share*want);
                double rest=furnace.Run(store,part,each<Furnace.Least,live,site.QuestLedger);
                furnace.State.Heat=works && furnace.State.Running?Math.Clamp(each/Furnace.KW,0,1):0;
                kWh-=part-rest;
                demand-=want;
                furnace.Deliver(site,store,seconds);
            }
            Benches.StartOrders(site);
        }
    }
}
