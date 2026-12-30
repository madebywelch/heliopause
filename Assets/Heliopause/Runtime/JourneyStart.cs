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
        // A furnace and the post for the cable that feeds it, with 10 blocks left.
        const int PoorStock=180;
        // One of each part with a pair of builders takes 95 steel plus six frames.
        internal static int FreeBars(Tool item) => item==Tool.Steel?95+6*HomeShape.FrameKg:Stuff.Bars;
        internal static readonly Tool[] FreeGoods={Tool.Steel,Tool.Glass,Tool.Aluminium,Tool.Wire,Tool.Carbon,Tool.Cells,Tool.Circuits,Tool.Alloy};
        internal bool Poor { get; private set; }

        internal void Equip(bool poor)
        {
            Poor=poor;
            if(!poor)
            {
                // Nothing is melted in a free flight, and most parts take bars.
                foreach(var item in FreeGoods) Stores.Put(item,FreeBars(item)-Stores.Holds(item),-1);
                return;
            }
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
            foreach(var (name,latitude,longitude) in LandingSite.Showings(null)) if(name==ore) Map.NameOre(latitude,longitude,ore);
        }

        // Aim at the surveyed outcrop only if the scanned body passes through
        // that column. The centre of a dipping sheet can be tens of metres away.
        internal bool RevealOre(in Lode body,in Place origin,float radius,out double east,out double north)
        {
            east=body.x;
            north=body.z;
            if(!Poor || origin.World!=0 || !float.IsFinite(radius) || radius<=0 ||
                body.ore is not (Matter.Copper or Matter.Quartz or Matter.Graphite) || !(body.show>0 && body.rich>0)) return false;
            bool InRange(double x,double z) => x*x+z*z<=(double)radius*radius;
            if(!InRange(east-origin.East,north-origin.North)) return false;
            string ore=Crafting.Plain(body.ore);
            double size=OceanWorld.RadiusOf(0);
            foreach(var (name,latitude,longitude) in LandingSite.Showings(null))
            {
                if(name!=ore) continue;
                double x=Math.Round(latitude*size), z=Math.Round(longitude*size);
                if(!InRange(x-origin.East,z-origin.North) || Math.Abs(x-east)>body.Girth || Math.Abs(z-north)>body.Girth) continue;
                float top=OceanWorld.IntactHeight(0,x,z,0)-body.y;
                for(float depth=.5f;depth<=6;depth+=.5f)
                {
                    if(!body.Holds(new((float)(x-east),top-depth,(float)(z-north)),depth)) continue;
                    if(!Map.NameOre(latitude,longitude,name)) return false;
                    east=x;
                    north=z;
                    return true;
                }
            }
            return false;
        }

        // Said once, when he sees the cabin for the first time.
        void Begin() => Notify(Poor && Map.SurfacePinCount(0)>0
            ? "The red rock ahead is iron. Press M and choose Find ore to follow another deposit."
            : "Looking for ore? Press M and choose Find ore.",10);
    }

    public readonly partial struct LandingSite
    {
        // The number of the place where every new journey begins.
        internal const uint First=0x0F1257;

        // Surveyed iron in sight of the helm, then ore at the three map
        // pins. The earlier sites are under water on the new Vesper. Keep
        // each set so a returning pilot can still identify the old marks.
        readonly struct Start
        {
            internal readonly int East,North;
            internal readonly (string name,int east,int north)[] Marks;

            internal Start(int east,int north,(int x,int z) copper,(int x,int z) quartz,(int x,int z) graphite)
            {
                (East,North)=(east,north);
                Marks=new[]{ ("Copper",copper.x,copper.z), ("Quartz",quartz.x,quartz.z), ("Graphite",graphite.x,graphite.z) };
            }
        }

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] original={
            new(15824,18600,(-21,-905),(-44,-597),(-233,163)),
            new(3636,-39132,(422,143),(361,-504),(787,85)),
            new(59028,-5204,(-103,-358),(626,-82),(168,896))
        };
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] uplands={
            new(-20640,-64364,(-45,-423),(-434,260),(-250,-139)),
            new(7460,46996,(512,-560),(-601,7),(343,-853)),
            new(-35940,-44488,(562,-384),(-110,-144),(762,-350))
        };
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly Start[] spurs={
            new(-49972,37708,(740,-404),(-9,374),(-1561,2146)),
            new(-49608,26348,(738,994),(-244,-299),(1010,108))
        };
        static Start[] Starts=>!OceanWorld.Highland(0)?original:ReliefMap.Revision==2?spurs:uplands;
        internal (string name,int east,int north)[] Finds
        {
            get
            {
                foreach(var site in Starts) if(World==0 && site.East==East && site.North==North) return site.Marks;
                return Array.Empty<(string,int,int)>();
            }
        }

        // The same as places on the globe, of one beginning or of all of them.
        internal static System.Collections.Generic.IEnumerable<(string name,double latitude,double longitude)> Showings(LandingSite? at)
        {
            foreach(var site in Starts)
            {
                if(at is { } here && (here.World!=0 || site.East!=here.East || here.North!=site.North)) continue;
                foreach(var (name,east,north) in site.Marks) yield return (name,(site.East+east)/OceanWorld.RadiusOf(0),(site.North+north)/OceanWorld.RadiusOf(0));
            }
        }

        static bool Beginning(out LandingSite site)
        {
            site=default;
            if(OceanWorld.World!=0) return false;
            foreach(var start in Starts) if(Appraise(start.East,start.North,out site,out _)) return true;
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
