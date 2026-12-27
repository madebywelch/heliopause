using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // The receipt and the remaining contracts are a single transaction. Never
    // splice today's balance into yesterday's list of undelivered parcels.
    internal sealed class JourneyStore
    {
        const int DigestSize=32, Limit=512*1024;
        readonly string file;
        internal JourneyRecord Latest { get; private set; }
        bool newerVersion;
        internal bool Recovered { get; private set; }
        internal string Problem { get; private set; }

        internal JourneyStore(string directory)
        {
            file=Path.Combine(directory,"Journey.sav");
            Latest=Read(file);
            if(Latest!=null || newerVersion) return;
            Latest=Read(file+".bak");
            Recovered=Latest!=null;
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
                if(record!=null && (record.Hull==null || record.Version>JourneyRecord.SchemaFor(record.Ship)))
                {
                    // Loading a stale backup would let the next autosave
                    // overwrite a flight made by a newer installation.
                    newerVersion=true;
                    Problem="Newer game required";
                    return null;
                }
                if(record==null || !record.Valid())
                    throw new InvalidDataException("Unsupported version or invalid flight state");
                record.Version=JourneyRecord.SchemaFor(record.Ship); // Whatever is written next is written in full.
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
            string temp=file+".tmp";
            try
            {
                if(!record.Valid()) throw new InvalidDataException("Invalid flight state");
                byte[] bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(record));
                if(bytes.Length+DigestSize>Limit) throw new InvalidDataException("Flight exceeds storage limit");
                using var sha=SHA256.Create();
                var digest=sha.ComputeHash(bytes);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
                {
                    stream.Write(bytes,0,bytes.Length);
                    stream.Write(digest,0,digest.Length);
                    stream.Flush(true);
                }
                // If we recovered from backup, rotating the bad primary here
                // would discard the only usable copy during another crash.
                if(File.Exists(file)) File.Replace(temp,file,Recovered || Latest==null?null:file+".bak");
                else File.Move(temp,file);
                Latest=record;
                Recovered=false;
                Problem=null;
                return true;
            }
            catch(Exception error) when(FileError(error))
            {
                if(Problem!="Flight not saved") Debug.LogWarning($"Cannot save {file}. {error.Message}");
                Problem="Flight not saved";
                return false;
            }
        }
    }
}
