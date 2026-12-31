using System;
using System.Globalization;
using System.IO;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    public static partial class Journey
    {
        internal static bool FirstHour(Expedition game) => owner==game && Times.FirstHour;
        internal static void NoteLoss(Expedition game) => Times.Lost(game);

        // When a new journey came to each thing for the first time, in plain words in a small
        // text beside the save. It never leaves this machine and holds nothing else.
        [AutoStaticsCleanup]
        static partial class Times
        {
            internal const string File="Journey times.txt";
            // The numbers are bits in the save, so new ones go to the end.
            enum First { Ore, Shelter, Furnace, Bar, Print, Plug, Box, Ship, Power }
            const float Every=1, Patience=180, Step=2.5f;

            static bool on, dead;
            static double played;
            internal static bool FirstHour => on && played<3600;
            static int firsts, stir;
            static float look;
            // Since when nothing has moved, and where that was.
            static double still;
            static Vector3 stood;
            static string idle;

            internal static void Start(bool poor)
            {
                on=poor;
                played=still=0;
                firsts=stir=0;
                look=0;
                dead=false;
                idle=null;
                if(on) Write($"{(System.IO.File.Exists(Where)?"\n":"")}New journey, {Clock}\n",false);
            }

            internal static void Resume(JourneyRecord data,bool ashore)
            {
                on=data.Poor;
                if(!on) return;
                // A pilot who was lost has played on since the save he comes back to.
                played=ashore?Math.Max(played,data.Played):data.Played;
                firsts=ashore?firsts|data.Firsts:data.Firsts;
                still=played;
                stir=0;
                dead=false;
                idle=null;
                Write(ashore?"Back at the last landing":$"Continued, {Clock}");
            }

            internal static void Capture(JourneyRecord state)
            {
                if(on) (state.Played,state.Firsts)=(played,firsts);
            }

            internal static void Lost(Expedition game)
            {
                if(!on || dead || owner!=game) return;
                dead=true;
                Write("Died: "+(game.Air<=0?"no air left in the suit":string.IsNullOrEmpty(game.damage.Fault)?"the ship was lost":"the ship was lost, "+game.damage.Fault.ToLowerInvariant()));
            }

            internal static void Tick(Expedition game,float dt)
            {
                if(!on) return;
                played+=dt;
                if((look-=dt)>0) return;
                look=Every;
                foreach(var item in game.Goods.Held)
                    if(Stuff.IsOre(item)) { Note(First.Ore,"First ore, "+Items.Of(item).Name.ToLowerInvariant()); break; }
                int edits=0;
                string work=game.Goods.Own is { Running:true, Recipe:>0 } print?"the printer made "+Items.Of(Print.Table[print.Recipe-1].Makes).Name.ToLowerInvariant():null;
                foreach(var site in game.Home.Ledger.Sites)
                {
                    edits+=site.Revision;
                    if(site.Parts.Count>0) Note(First.Shelter,"First shelter");
                    if(site.Cable.Plugged) Note(First.Plug,"The ship is plugged into the home");
                    foreach(var (id,store) in site.Lockers)
                    {
                        if(!site.Fittings.TryGetValue(id,out var thing) || thing.Kind!=HomeKind.Furnace) continue;
                        edits+=store.Slots.Length; // Setting one up is a deed.
                        Note(First.Furnace,"First furnace");
                        if(site.Power.Now.Ship+site.Power.Now.Sun+site.Power.Now.Wind>=1 || site.Power.Now.Draining>=1) Note(First.Power,"The home with the furnace has power");
                        for(int i=Furnace.Half;i<store.Slots.Length;i++)
                            if(Stuff.IsMaterial(store.Slots[i].Item)) Note(First.Bar,"First bar, "+Items.Of(store.Slots[i].Item).Name.ToLowerInvariant());
                        if(site.Furnaces.TryGetValue(id,out var fire) && fire.State is { Running:true, Recipe:>0 })
                            work="the furnace made "+Items.Of(Stuff.Item(Furnace.Row(fire.State).Makes)).Name.ToLowerInvariant();
                    }
                }
                foreach(var item in game.Goods.Held) if(Stuff.IsMaterial(item)) Note(First.Bar,"First bar, "+Items.Of(item).Name.ToLowerInvariant());
                // Somebody who waits at the printer takes it within the second.
                foreach(var row in Print.Table)
                    if(row.Makes!=Inventory.Tool.Cartridge && System.Linq.Enumerable.Contains(game.Goods.Held,row.Makes)) { Note(First.Print,"First print, "+Items.Of(row.Makes).Name.ToLowerInvariant()); break; }
                if(game.Goods.Own is { Finished:true } done) Note(First.Print,"First print, "+Items.Of(Print.Table[done.Recipe-1].Makes).Name.ToLowerInvariant());
                for(int i=0;i<game.Manifest.Capacity;i++)
                {
                    if(game.Manifest[i] is not { Own:true } box) continue;
                    edits+=box.Filled;
                    if(box.Filled>=Shipment.Most) Note(First.Box,"First box full");
                }
                float load=game.Mass.LoadKg;
                if(load>=.95f*Expedition.PoorLoad) Note(First.Ship,$"The ship is full, {load:0} kg");
                Wait(game,edits+game.Pack.Store.Revision+game.Stores.Revision,work);
            }

            // Nobody walks, flies, digs, builds or moves goods.
            static void Wait(Expedition game,int deeds,string work)
            {
                var at=game.transform.position;
                bool rests=deeds==stir && game.PilotSpeed<.5f && (at-stood).sqrMagnitude<Step*Step;
                stir=deeds;
                if(rests)
                {
                    if(played-still>=Patience) idle??=work ?? "nothing worked";
                    return;
                }
                if(idle!=null) Write($"Waited {(played-still)/60:0} minutes, from {Span(still)}, while {idle}");
                still=played;
                stood=at;
                idle=null;
            }

            static void Note(First what,string words)
            {
                int bit=1<<(int)what;
                if((firsts&bit)!=0) return;
                firsts|=bit;
                Write(words);
            }

            static string Where => Root is string root?Path.Combine(root,File):null;
            static string Clock => DateTime.Now.ToString("dddd d MMMM yyyy, HH:mm",CultureInfo.InvariantCulture);
            static string Span(double seconds) => TimeSpan.FromSeconds(seconds).ToString(@"h\:mm\:ss",CultureInfo.InvariantCulture);

            // A disk that says no must never cost anybody the flight.
            static void Write(string words,bool timed=true)
            {
                if(Where is not string path) return;
                try { System.IO.File.AppendAllText(path,(timed?$"{Span(played)}  {words}  ({DateTime.Now:HH:mm})":words)+"\n"); }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException) { Debug.LogWarning("The journey times could not be written. "+error.Message); on=false; }
            }
        }
    }
}
