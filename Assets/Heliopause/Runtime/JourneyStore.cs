using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // Keep the settled balance and its surviving cargo in the same save.
    internal sealed class JourneyStore
    {
        // Room for the longest ground history beside the flight itself. A full
        // GroundLog takes 1.2 MB of text.
        const int DigestSize=32, Limit=2*1024*1024;
        readonly string file;
        internal string GroundPath => file+".ground";
        // What the disk holds. Nobody reads it while a write is under way.
        internal JourneyRecord Latest
        {
            get
            {
                // A reader may build the next checkpoint from this one.
                if(pending!=null) reportFailure=!(waiting!=null ? Write(waiting) : Finish());
                return latest;
            }
        }
        // The same without waiting. A write under way does not count yet.
        internal JourneyRecord Committed => latest;
        bool reportFailure;
        JourneyRecord latest, writing, waiting;
        Task pending;
        // Callers can reuse a record. Only a successful publish advances the disk format.
        int committedVersion=JourneyRecord.Schema;
        internal bool NewerVersion { get; private set; }
        internal bool Recovered { get; private set; }
        internal string Problem { get; private set; }

        internal JourneyStore(string directory)
        {
            file=Path.Combine(directory,"Journey.sav");
            latest=Read(file);
            if(latest!=null || NewerVersion) return;
            latest=Read(file+".bak");
            Recovered=latest!=null;
        }

        static bool FileError(Exception e) => e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or InvalidDataException;

        JourneyRecord Read(string path)
        {
            try
            {
                using var source=File.OpenRead(path);
                if(source.Length<=DigestSize || source.Length>Limit)
                    throw new InvalidDataException("Invalid length");
                using var reader=new BinaryReader(source);
                int size=(int)source.Length-DigestSize;
                byte[] bytes=reader.ReadBytes(size);
                using var sha=SHA256.Create();
                if(bytes.Length!=size || !sha.ComputeHash(bytes).AsSpan().SequenceEqual(reader.ReadBytes(DigestSize)))
                    throw new InvalidDataException("Incomplete or damaged file");
                var record=JsonUtility.FromJson<JourneyRecord>(Encoding.UTF8.GetString(bytes));
                if(record!=null && (record.Ship is not (0 or JourneyRecord.SounderId) && record.Hull==null || record.Version>JourneyRecord.LatestSchema || record.Terrain>ReliefMap.Current || record.GravityRevision>BinarySystem.CurrentGravity))
                {
                    // Loading a stale backup would let the next autosave
                    // overwrite a flight made by a newer installation.
                    NewerVersion=true;
                    Problem="Update to resume this flight.";
                    return null;
                }
                int diskVersion=record?.Version??0;
                if(diskVersion==JourneyRecord.FirstParked ||
                    diskVersion==JourneyRecord.CrewCharge && record.Parked?.Length>0)
                    record.Version=JourneyRecord.ParkedShips;
                // Reject a bad list on write. On read keep the flight and its other work.
                if(record!=null && (record.Version==JourneyRecord.ParkedShips && !(record.Parked?.Length>0) ||
                    record.Version<JourneyRecord.ParkedShips && record.Parked?.Length>0 ||
                    !record.ValidParked()))
                {
                    Debug.LogWarning("Invalid parked ships. Continuing the flight without them.");
                    record.Parked=Array.Empty<ShipRecord>();
                    int schema=record.SchemaForOrders();
                    if(record.Version==JourneyRecord.ParkedShips && schema>0) record.Version=schema;
                }
                record?.Resize();
                record?.Unrack();
                record?.Spread();
                if(record==null || !record.TransferSounder() || !record.Valid())
                {
                    if(record!=null && (record.Version>JourneyRecord.Schema || record.SchemaForOrders()>JourneyRecord.Schema))
                    {
                        NewerVersion=true;
                        Problem="Invalid queued work";
                        return null;
                    }
                    throw new InvalidDataException("Unsupported version or invalid flight state");
                }
                record.RetireFoldrayFittings();
                record.Version=Math.Max(record.Version,JourneyRecord.Schema); // Whatever is written next is written in full.
                committedVersion=Math.Max(diskVersion,JourneyRecord.Schema);
                return record;
            }
            catch(FileNotFoundException) { return null; }
            catch(DirectoryNotFoundException) { return null; }
            catch(Exception error) when(FileError(error))
            {
                Problem="Unable to read flight";
                Debug.LogWarning($"Cannot load {path}. {error.Message}");
                return null;
            }
        }

        internal bool Write(JourneyRecord record)
        {
            Finish();
            try
            {
                var bytes=Pack(record);
                Commit(bytes,Recovered || latest==null,record.Version);
                return Settled(record,null);
            }
            catch(Exception error) when(FileError(error)) { return Settled(record,error); }
        }

        // The same on another thread. Waiting for the disk takes many
        // milliseconds, and nobody should feel an autosave. The record is turned
        // into bytes here, before the game goes on changing.
        internal bool Queue(JourneyRecord record)
        {
            if(pending is { IsCompleted:false }) { waiting=record; return true; }
            bool well=Finish();
            try
            {
                var bytes=Pack(record);
                bool fresh=Recovered || latest==null;
                writing=record;
                int version=record.Version;
                pending=Task.Run(()=>Commit(bytes,fresh,version));
            }
            catch(Exception error) when(FileError(error)) { return Settled(record,error); }
            return well;
        }

        // False once after a write behind the player's back has failed.
        internal bool Poll()
        {
            if(reportFailure) { reportFailure=false; return false; }
            if(pending is not { IsCompleted:true }) return true;
            return waiting!=null ? Queue(waiting) : Finish();
        }

        bool Finish()
        {
            if(pending==null) return true;
            var (task,record)=(pending,writing);
            // Only a reader or poll carries the waiting record forward. A
            // newer checkpoint supersedes it when it takes this slot.
            (pending,writing,waiting)=(null,null,null);
            try { task.Wait(); }
            catch(AggregateException all) when(FileError(all.InnerException)) { return Settled(record,all.InnerException); }
            return Settled(record,null);
        }

        bool Settled(JourneyRecord record,Exception error)
        {
            reportFailure=false;
            if(error!=null)
            {
                if(Problem!="Flight not saved") Debug.LogWarning($"Cannot save {file}. {error.Message}");
                Problem="Flight not saved";
                return false;
            }
            latest=record;
            NewerVersion=false;
            Recovered=false;
            Problem=null;
            return true;
        }

        // JsonUtility writes even the default fields of every empty locker slot.
        // Older schemas have only Item, Count and Charge. Valid() rules out any
        // grip data there, so omit the exact trailing defaults on those saves.
        static string Json(JourneyRecord record,int schema)
        {
            string json=JsonUtility.ToJson(record);
            return schema<JourneyRecord.Grips ? json.Replace(",\"Mode\":0,\"Level\":false}","}") : json;
        }

        internal static bool RoomForOrders(JourneyRecord record,int bytes)
        {
            int schema=record.SchemaForOrders();
            if(schema<0) return false;
            return Encoding.UTF8.GetByteCount(Json(record,schema))+DigestSize+4*((bytes+2)/3)<=Limit;
        }

        static byte[] Pack(JourneyRecord record)
        {
            if(record.Version is JourneyRecord.Schema or JourneyRecord.CrewShares or JourneyRecord.ParkedShips or JourneyRecord.CrewCharge or JourneyRecord.GuestCharge or JourneyRecord.Grips or JourneyRecord.RoofFreight or JourneyRecord.Relays or JourneyRecord.StoredDrills or JourneyRecord.Cases or JourneyRecord.PostCases or JourneyRecord.PrintedCases or JourneyRecord.PackCases or JourneyRecord.YardCases or JourneyRecord.GuestOre or JourneyRecord.LockerOrders or JourneyRecord.WideHomes or JourneyRecord.MinedOre or JourneyRecord.GroundAwards or JourneyRecord.GroundTrail or JourneyRecord.PrinterOrders or JourneyRecord.DroppedItems or JourneyRecord.HoldOrders or JourneyRecord.SharedDrops or JourneyRecord.PackedSoil ||
                record.Version is >JourneyRecord.Schema and <JourneyRecord.ParkedShips && record.Parked?.Length>0)
                record.Version=record.SchemaForOrders();
            else if(record.Version is >JourneyRecord.Schema and <JourneyRecord.ParkedShips &&
                record.SchemaForOrders() is >=JourneyRecord.Grips and var schema) record.Version=schema;
            if(!record.Valid()) throw new InvalidDataException("Invalid flight state");
            byte[] bytes=Encoding.UTF8.GetBytes(Json(record,record.Version));
            if(bytes.Length+DigestSize>Limit) throw new InvalidDataException("Flight exceeds storage limit");
            return bytes;
        }

        // An older build tries the backup when a primary is damaged or missing.
        // Only a format boundary needs two copies of the paid checkpoint.
        void Commit(byte[] bytes,bool alone,int version)
        {
            using var sha=SHA256.Create();
            var digest=sha.ComputeHash(bytes);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            void Stage(string path)
            {
                using var stream=new FileStream(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None);
                stream.Write(bytes,0,bytes.Length);
                stream.Write(digest,0,digest.Length);
                stream.Flush(true);
            }
            void Publish(string path,string keep)
            {
                if(File.Exists(path)) File.Replace(path+".tmp",path,keep);
                else File.Move(path+".tmp",path);
            }
            string backup=file+".bak";
            Stage(file);
            if(NewerVersion)
            {
                // Move the backup first so an interruption cannot revive a stale flight.
                string archive=file+".newer-"+Guid.NewGuid().ToString("N");
                if(File.Exists(backup)) File.Move(backup,archive+".bak");
                if(File.Exists(file)) File.Move(file,archive);
            }
            if(version==committedVersion)
            {
                Publish(file,alone?null:backup);
                return;
            }
            string history=version>committedVersion?file+".before"+version:null;
            string Before(string suffix) => history!=null && !File.Exists(history+suffix)?history+suffix:null;
            Stage(backup);
            Publish(backup,Before(".bak"));
            Publish(file,Before(""));
            committedVersion=version;
        }
    }
}
