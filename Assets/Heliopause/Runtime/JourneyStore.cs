using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // The receipt and the remaining contracts are a single transaction. Never
    // splice today's balance into yesterday's list of undelivered parcels.
    internal sealed class JourneyStore
    {
        // Room for the longest ground history beside the flight itself. A full
        // GroundLog takes 1.2 MB of text.
        const int DigestSize=32, Limit=2*1024*1024;
        readonly string file;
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
        bool reportFailure;
        JourneyRecord latest, writing, waiting;
        Task pending;
        bool newerVersion;
        internal bool Recovered { get; private set; }
        internal string Problem { get; private set; }

        internal JourneyStore(string directory)
        {
            file=Path.Combine(directory,"Journey.sav");
            latest=Read(file);
            if(latest!=null || newerVersion) return;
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
                if(record!=null && (record.Hull==null || record.Version>JourneyRecord.Schema || record.Terrain>ReliefMap.Current))
                {
                    // Loading a stale backup would let the next autosave
                    // overwrite a flight made by a newer installation.
                    newerVersion=true;
                    Problem="Newer game required";
                    return null;
                }
                record?.Resize();
                record?.Unrack();
                record?.Spread();
                if(record==null || !record.Valid())
                    throw new InvalidDataException("Unsupported version or invalid flight state");
                record.Version=JourneyRecord.Schema; // Whatever is written next is written in full.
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
                Commit(Pack(record),Recovered || latest==null);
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
                pending=Task.Run(()=>Commit(bytes,fresh));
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
            Recovered=false;
            Problem=null;
            return true;
        }

        static byte[] Pack(JourneyRecord record)
        {
            if(!record.Valid()) throw new InvalidDataException("Invalid flight state");
            byte[] bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(record));
            if(bytes.Length+DigestSize>Limit) throw new InvalidDataException("Flight exceeds storage limit");
            return bytes;
        }

        // If we recovered from backup, rotating the bad primary here would
        // discard the only usable copy during another crash.
        void Commit(byte[] bytes,bool alone)
        {
            string temp=file+".tmp";
            using var sha=SHA256.Create();
            var digest=sha.ComputeHash(bytes);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            {
                stream.Write(bytes,0,bytes.Length);
                stream.Write(digest,0,digest.Length);
                stream.Flush(true);
            }
            if(File.Exists(file)) File.Replace(temp,file,alone?null:file+".bak");
            else File.Move(temp,file);
        }
    }
}
