using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // One change to the ground of one world, as it is stored, sent and saved.
    // Hulls move the height of the land or part the ice. Tools and explosions
    // cut or fill a volume. Their first byte tells which of these took place.
    readonly struct GroundRecord
    {
        internal const int Most=GroundStroke.Bytes+3, Least=GroundChange.Bytes+1;
        internal readonly byte World;
        // A stroke of a hull can take the place of an older one. The owner of
        // the ground has chosen which, and nobody else works that out again.
        internal readonly ushort Slot;
        internal readonly GroundStroke Stroke;
        internal readonly GroundChange Change;
        internal bool Ice => Stroke.op==GroundStroke.Op.Fracture;
        internal bool Crash => Stroke.radius>0 && !Ice;

        internal GroundRecord(int world,int slot,in GroundStroke stroke) : this()
        {
            World=(byte)world;
            Slot=(ushort)slot;
            Stroke=stroke;
        }

        internal GroundRecord(int world,in GroundChange change) : this()
        {
            World=(byte)world;
            Change=change;
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(World);
            if(!Crash && !Ice) { Change.Write(w); return; }
            Stroke.Write(w);
            w.Write(Slot);
        }

        // Marks counts the hull strokes of each world so far, since a record can
        // only stand in for one that is known or come right after the last.
        internal static bool Read(BinaryReader r,int[] marks,out GroundRecord record)
        {
            record=default;
            int world=r.ReadByte();
            if(world>=WorldCount) return false;
            int kind=r.ReadByte()&15;
            r.BaseStream.Position--;
            if(kind<(int)GroundStroke.Op.Scar)
            {
                if(!GroundChange.Read(r,out var change) || !change.On(world)) return false;
                record=new GroundRecord(world,change);
                return true;
            }
            var stroke=GroundStroke.Read(r,world);
            int slot=r.ReadUInt16();
            if(stroke.op==GroundStroke.Op.Fracture)
            {
                if(slot!=0 || !PackIce.Valid(stroke)) return false;
                record=new GroundRecord(world,slot,stroke);
                return true;
            }
            if(!stroke.Valid || slot>marks[world] || slot>=ImpactField.Limit) return false;
            if(slot==marks[world]) marks[world]++;
            record=new GroundRecord(world,slot,stroke);
            return true;
        }
    }

    // Everything that has ever happened to the ground, in the one order that
    // its owner gave it. The ground, dig sites and ice follow from it.
    // Saves, late arrivals and live play all go through Take, one record after
    // the other, so a crash and a dig in one place always meet the same way.
    [AutoStaticsCleanup]
    static partial class GroundLog
    {
        // Solo and player hosts share JourneyStore's 2 MiB file with the rest of the flight.
        // A transient server keeps two hours at 180/s. Only the dedicated
        // server with a journal can page more than a week at 187.6/s.
        const int SavedLimit=32768, DurableLimit=1<<27;
        internal const int ServerLimit=180*60*120;
        internal static int Limit => Order.File!=null ? DurableLimit :
            Network is { DedicatedServer:true } ? ServerLimit : SavedLimit;
        [NoAutoStaticsCleanup] internal static readonly GroundOrder Order=new();
        // Even a replacement appends a record. Until the next append or
        // reset, queued and later saves can share one immutable string.
        static string captured;
        static int capturedCount;

        // CrewSession owns the replica and detaches it when the session ends.
        [NoAutoStaticsCleanup] internal static CrewTerrain Network;
        internal static bool Guest => Network is { Host:false };
        internal static bool Full => Order.Count>=Limit;

        internal static void Take(in GroundRecord record,bool settled=false)
        {
            Order.Add(record);
            Apply(record,settled);
        }

        internal static void Apply(in GroundRecord record,bool settled)
        {
            if(record.Ice) PackIce.Apply(record.Stroke);
            else if(record.Crash) ImpactField.Apply(record.World,record.Slot,record.Stroke);
            else GroundLedger.Apply(record.World,record.Change,settled);
            if(settled) ImpactField.Still();
            GroundLedger.Pack();
        }

        // Publish both receipts before calling either terrain consumer.
        // No frame, guest edit or save can split a blade stroke on the host.
        internal static bool Transfer(int world,in GroundChange cut,in GroundChange fill)
        {
            if(Guest || Order.Count>Limit-2 || !cut.On(world) || !fill.On(world) ||
                cut.Kind!=GroundKind.Dig || fill.Kind!=GroundKind.Fill) return false;
            Order.Add(new GroundRecord(world,cut));
            Order.Add(new GroundRecord(world,fill));
            GroundLedger.Apply(world,cut);
            GroundLedger.Apply(world,fill);
            GroundLedger.Pack();
            return true;
        }

#if UNITY_EDITOR
        // With domain reload off, a scene can read the previous flight's ground before Expedition.Start.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
#endif
        internal static void Reset()
        {
            Order.Clear();
            captured=null;
            capturedCount=0;
            PackIce.Clear();
            ImpactField.Clear();
            GroundLedger.Clear();
        }

        // No world has this number, and saves from before the order began with
        // the world of their first stroke.
        const byte Saved=0x80|GroundChange.Version;

        // Base64 keeps a long history compact inside the JSON journey.
        internal static string Capture()
        {
            if(Order.Count==0) return "";
            if(capturedCount==Order.Count) return captured;
            using var bytes=new MemoryStream(1+Order.Count*GroundRecord.Most);
            using var w=new BinaryWriter(bytes);
            w.Write(Saved);
            // A hull that was pulled free passed through many states. Those between the
            // first and the last count only where something else happened meanwhile.
            var opening=new HashSet<(int,int)>();
            for(int i=0;i<Order.Count;i++)
            {
                var record=Order[i];
                bool between=record.Stroke.Opening && !opening.Add((record.World,record.Slot));
                if(record.Crash && !record.Stroke.Opening) opening.Remove((record.World,record.Slot));
                if(between && i+1<Order.Count && Order[i+1] is { Crash:true } after && after.World==record.World && after.Slot==record.Slot) continue;
                record.Write(w);
            }
            captured=Convert.ToBase64String(bytes.GetBuffer(),0,(int)bytes.Length);
            capturedCount=Order.Count;
            return captured;
        }

        internal static bool Parse(string saved,List<GroundRecord> into)
        {
            if(string.IsNullOrEmpty(saved)) return true; // Journeys written before the ground was kept.
            var bytes=new byte[saved.Length];
            if(!Convert.TryFromBase64String(saved,bytes,out int length) || length<1) return false;
            var marks=new int[WorldCount];
            if(bytes[0]!=Saved) return ParseHulls(bytes,length,marks,into);
            using var r=new BinaryReader(new MemoryStream(bytes,1,length-1));
            try
            {
                for(int n=0;r.BaseStream.Position<length-1;n++)
                {
                    if(n>=SavedLimit || !GroundRecord.Read(r,marks,out var record)) return false;
                    into?.Add(record);
                }
            }
            catch(EndOfStreamException) { return false; }
            return true;
        }

        // Builds 0049 to 0057 kept hull strokes only, one after the other. Those
        // that had taken the place of another one were already merged.
        static bool ParseHulls(byte[] bytes,int length,int[] marks,List<GroundRecord> into)
        {
            const int size=GroundStroke.Bytes+1;
            if(length%size!=0 || length>size*ImpactField.Limit) return false;
            using var r=new BinaryReader(new MemoryStream(bytes,0,length));
            for(int left=length/size;left>0;left--)
            {
                int world=r.ReadByte();
                if(world>=WorldCount) return false;
                var stroke=GroundStroke.Read(r,world);
                if(!stroke.Valid) return false;
                into?.Add(new GroundRecord(world,marks[world]++,stroke));
            }
            return true;
        }

        internal static void Restore(string saved)
        {
            Reset();
            var records=new List<GroundRecord>();
            if(!Parse(saved,records)) return;
            foreach(var record in records) Take(record,true);
        }

        // A hull stroke counts from the land and says nothing about a pit or a
        // heap that is already there. Where somebody has dug, the owner of the
        // ground cuts the same hole into the volume as the next records, so that
        // a ship ploughs through the floor of a pit and leaves no core behind.
        // Asked before the stroke is laid, answered after it.
        internal static List<GroundChange> Deepen(int world,in GroundStroke stroke,in GroundStroke? held,float sunk)
        {
            const float slight=.3f;
            var tool=held ?? stroke;
            if(stroke.op is GroundStroke.Op.Press or GroundStroke.Op.Scar || tool.depth<=slight) return null;
            float far=0, near=0, most=0, shift=0, own=0, ignored=0;
            const int parts=4;
            for(int i=0;i<=parts;i++)
            {
                double x=tool.east-tool.axis.x*tool.length*i/parts, z=tool.north-tool.axis.y*tool.length*i/parts;
                float land=GroundLedger.Land(world,x,z), top=GroundLedger.Top(world,x,z,land), floor=top;
                if(held!=null)
                {
                    // The floor that the hull came down on, before its own soil stood there.
                    own=0;
                    tool.Sample(x,z,ref own,ref ignored);
                    floor=land-own-sunk;
                }
                if(i==0) far=near=most=floor;
                near=floor;
                most=math.max(most,floor);
                shift=math.max(shift,math.abs(top-land));
                // Round a hull that is still in the ground it is the soil beside it.
                for(int side=-1;side<=1 && held!=null;side+=2)
                {
                    double e=x-tool.axis.y*(tool.radius+1)*side, n=z+tool.axis.x*(tool.radius+1)*side;
                    float bank=GroundLedger.Land(world,e,n);
                    shift=math.max(shift,math.abs(GroundLedger.Top(world,e,n,bank)-bank));
                }
            }
            if(shift<slight) return null;
            var cuts=new List<GroundChange>();
            var run=new float3(-tool.axis.x*tool.length,0,-tool.axis.y*tool.length);
            if(held!=null)
            {
                // The belly has left a flat floor as deep as its deepest point.
                // On a round one the next hull to settle here would ride up.
                float low=most-tool.depth, radius=math.clamp(.6f*tool.depth,1,3), side;
                int lanes, layers;
                while(true)
                {
                    side=math.max(0,tool.radius-radius);
                    lanes=1+(int)math.ceil(2*side/(1.5f*radius));
                    layers=math.max(1,(int)math.ceil((tool.depth-1.4f*radius)/(1.4f*radius))+1);
                    if(lanes*layers<=12 || radius>=6) break;
                    radius*=1.2f;
                }
                // A level cut squares off its ends a quarter of its girth beyond them.
                float ends=math.max(0,tool.radius-.25f*radius);
                run=new float3(-tool.axis.x,0,-tool.axis.y)*math.min(GroundChange.MaxRun-.1f,tool.length+2*ends);
                double east=tool.east+tool.axis.x*ends, north=tool.north+tool.axis.y*ends;
                for(int layer=0;layer<layers;layer++)
                for(int lane=0;lane<lanes;lane++)
                {
                    float rise=low+(.62f+1.4f*layer)*radius;
                    float aside=lanes==1?0:math.lerp(-side,side,lane/(lanes-1f));
                    cuts.Add(new GroundChange(GroundKind.Dig,east-tool.axis.y*aside,rise,north+tool.axis.x*aside,run,radius,stroke.time,true,world:world));
                }
                return cuts;
            }
            // A furrow runs out towards the end where the hull came down.
            float bed=far-tool.depth, start=near-tool.depth*tool.enter, wide=.8f*tool.radius;
            float girth=math.clamp(tool.depth<wide?(wide*wide+tool.depth*tool.depth)/(2*tool.depth):wide,.5f,6);
            run.y=start-bed;
            if(math.length(run)>GroundChange.MaxRun) run*=GroundChange.MaxRun/math.length(run);
            for(float y=bed+girth;cuts.Count==0 || y-.6f*girth<most && cuts.Count<8;y+=1.4f*girth)
                cuts.Add(new GroundChange(GroundKind.Dig,tool.east,y,tool.north,run,girth,stroke.time,world:world));
            return cuts;
        }
    }
}
