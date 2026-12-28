using System;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A new journey begins with little and always at the same place on Vesper.
    public sealed partial class Expedition
    {
        // What the ship may carry on such a journey, in kilograms of goods.
        internal const float PoorLoad=1000;
        // A furnace and the post for the cable that feeds it, and a lamp over them.
        const int PoorStock=180;
        internal bool Poor { get; private set; }

        internal void Equip(bool poor)
        {
            Poor=poor;
            if(!poor) return;
            var pack=Pack.Store;
            pack.Clear();
            // In the order in which they are needed. On a controller R1 goes from one to the next, but not past the builder.
            foreach(var tool in new[]{Tool.Mover,Tool.Kit,Tool.Builder,Tool.Cartridge}) pack.Add(ItemStack.Of(tool));
            Pack.Stow();
            Stores.Clear();
            Home.Ledger.Provision(FreightPeer,PoorStock);
            clues=0;
            // What the ship saw as she came down. From the ground nobody would know which way to turn.
            // What it is he learns when he holds a piece of it.
            foreach(var (_,latitude,longitude) in LandingSite.Showings(LandingSite.Current))
                Map.AddPlace(OceanWorld.World,latitude,longitude,Unknown,PlaceKind.Ore);
        }
        internal const string Unknown="Unknown ore";
        internal void NameFinds(string ore)
        {
            if(!Poor) return;
            foreach(var (name,latitude,longitude) in LandingSite.Showings(null)) if(name==ore) Map.NamePlace(0,latitude,longitude,Unknown,ore);
        }

        // Said once, when he sees the cabin for the first time.
        void Begin() => Notify("The red rock ahead is iron, for your earth mover. Your map shows three unknown ores.",10);
    }

    public readonly partial struct LandingSite
    {
        // The number of the place where every new journey begins.
        internal const uint First=0x0F1257;

        // Red rocks of iron stand in the windscreen, 43 m away. The nearest unknown ore is graphite, 260 m from the
        // ship, for without it iron gives no steel and nobody gets on. Quartz lies 600 m away and copper 300
        // behind it, all on Vesper. Found with the ore files of the game over 1.8 million places, chosen by
        // pictures and by playing the first hours. The first that the ship can stand on is
        // taken, for if the land ever changes a little, the next ones have iron in sight as well.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly (int east,int north)[] firsts={ (15824,18600), (3636,-39132), (59028,-5204) };
        // Where the other three come out of the ground, in metres from the ship at each of these places. Each spot has
        // hardly any soil over a metre and a half of ore or more, as far as there is one near.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly (string name,int east,int north)[][] finds=
        {
            new[]{ ("Copper",-21,-905), ("Quartz",-44,-597), ("Graphite",-233,163) },
            new[]{ ("Copper",422,143), ("Quartz",361,-504), ("Graphite",787,85) },
            new[]{ ("Copper",-103,-358), ("Quartz",626,-82), ("Graphite",168,896) }
        };
        internal (string name,int east,int north)[] Finds
        {
            get
            {
                for(int i=0;i<firsts.Length;i++) if(World==0 && firsts[i].east==East && firsts[i].north==North) return finds[i];
                return Array.Empty<(string,int,int)>();
            }
        }

        // The same as places on the globe, of one beginning or of all of them.
        internal static System.Collections.Generic.IEnumerable<(string name,double latitude,double longitude)> Showings(LandingSite? at)
        {
            for(int i=0;i<firsts.Length;i++)
            {
                if(at is { } here && (here.World!=0 || here.East!=firsts[i].east || here.North!=firsts[i].north)) continue;
                foreach(var (name,east,north) in finds[i]) yield return (name,(firsts[i].east+east)/OceanWorld.RadiusOf(0),(firsts[i].north+north)/OceanWorld.RadiusOf(0));
            }
        }

        static bool Beginning(out LandingSite site)
        {
            site=default;
            if(OceanWorld.World!=0) return false;
            foreach(var (east,north) in firsts) if(Appraise(east,north,out site,out _)) return true;
            Debug.LogWarning("No first place is fit to land on. The journey begins anywhere.");
            return false;
        }
    }

    public static partial class Journey
    {
        // The flight that a new one replaces stays beside it with its date, for whoever clicked too fast.
        const string Former="Journey before ";
        static void Keep()
        {
            string root=Root, file=root==null?null:Path.Combine(root,"Journey.sav");
            if(file==null || !File.Exists(file)) return;
            try { File.Copy(file,Path.Combine(root,Former+DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss",System.Globalization.CultureInfo.InvariantCulture)+".sav"),true); }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException) { Debug.LogWarning("The former flight could not be kept. "+error.Message); }
        }
    }
}
