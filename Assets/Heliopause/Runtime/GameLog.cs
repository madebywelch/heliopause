using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Heliopause
{
    // Remembers the last lines the game wrote to its log, for a report about a
    // shot. Only the game's own messages, never the log file with its folders.
    internal static class GameLog
    {
        internal const int Kept=200, Longest=240;
        const int Traced=12, Read=2000;

        struct Entry
        {
            internal double At;
            internal string Text;
            internal int Times;
        }

        static readonly object gate=new();
        static readonly Entry[] ring=new Entry[Kept];
        static readonly Stopwatch clock=Stopwatch.StartNew();
        // Who flew along. The names outlive a change of ship, as the lines do.
        static readonly HashSet<string> others=new(StringComparer.OrdinalIgnoreCase);
        static int count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Begin()
        {
            lock(gate) { count=0; Array.Clear(ring,0,Kept); others.Clear(); }
            Application.logMessageReceivedThreaded-=Hear;
            Application.logMessageReceivedThreaded+=Hear;
        }

        static void Hear(string text,string trace,LogType type)
        {
            if(type is LogType.Exception or LogType.Error or LogType.Assert) text+="\n"+trace;
            lock(gate)
            {
                // A fault in every frame must not push out what led to it.
                if(count>0)
                {
                    ref var last=ref ring[(count-1)%Kept];
                    if(last.Text==text) { last.Times++; last.At=clock.Elapsed.TotalSeconds; return; }
                }
                ring[count++%Kept]=new Entry { At=clock.Elapsed.TotalSeconds, Text=text, Times=1 };
            }
        }

        internal static void Hide(string name) { lock(gate) others.Add(name??""); }

        // Newest message first, each with its lines in their order. Still uncleaned.
        internal static string[] Latest()
        {
            var lines=new List<string>(Kept);
            lock(gate)
            {
                double now=clock.Elapsed.TotalSeconds;
                for(int i=1;i<=Mathf.Min(count,Kept) && lines.Count<Kept;i++)
                {
                    var entry=ring[(count-i)%Kept];
                    string head=FormattableString.Invariant($"{now-entry.At:F1} s ago{(entry.Times>1?$", {entry.Times} times":"")}  ");
                    int taken=0;
                    foreach(var line in (entry.Text??"").Split('\n'))
                    {
                        if(string.IsNullOrWhiteSpace(line)) continue;
                        if(taken++>Traced || lines.Count==Kept) break;
                        lines.Add(head+line);
                        head="    ";
                    }
                }
            }
            return lines.ToArray();
        }

        // The folders of the game become one word, so the name of a file and the
        // reason behind it stay readable.
        internal static string[] Folders()
        {
            string save=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            return new[]{ save, Application.persistentDataPath, Application.dataPath, Application.temporaryCachePath };
        }

        internal static List<string> Names(string own)
        {
            string machine=Environment.MachineName ?? "";
            var names=new List<string>{ own, Environment.UserName, machine, machine.Split('.')[0], SystemInfo.deviceName };
            lock(gate) names.AddRange(others);
            // The longest first, or a short name leaves the rest of a long one.
            names.RemoveAll(string.IsNullOrWhiteSpace);
            names.Sort((a,b)=>b.Length!=a.Length ? b.Length.CompareTo(a.Length) : string.CompareOrdinal(a,b));
            return names;
        }

        const RegexOptions Any=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        // A path may hold spaces, so nobody can tell where a strange one ends.
        // What follows it goes as well. The same after a word for a secret.
        static readonly Regex Secret=new(@"(?:password|passphrase|passwd|authorization|token|secret|bearer|cookie|(?:api|private|access|session)[ _-]?key).*",Any);
        static readonly Regex Road=new(@"(?:\b[a-z][a-z0-9+.-]*:/|(?<![\w\])])~?/(?=\S)|/(?:users|home|private|var|tmp|volumes)/).*",Any);
        static readonly Regex Mail=new(@"\S+@\S+",Any);
        static readonly Regex Number=new(@"\b\d{1,3}(?:\.\d{1,3}){3}(?::\d+)?\b|(?<![\w:])(?!\d{1,2}:\d{2}:\d{2}(?![:\w]))(?:[a-f\d]{0,4}:){2,}[a-f\d.]*(?:%\w+)?",Any);
        // Two letters are a country, but Something.cs is a file of ours.
        static readonly Regex Host=new(@"\b(?:[\w-]+\.)+(?!cs\b)(?:[a-z]{2}|com|net|org|info|app|dev|local|lan|home|cloud|online|site|test|internal)\b(?!\.?\w)(?::\d+)?",Any);
        static readonly Regex Code=new(@"\b(?:sk|pk|gh[a-z])[-_][\w-]{6,}|(?=[\w+=-]*\d)[\w+=-]{20,}|[\w-]{40,}",Any);

        internal static string Clean(string line,IEnumerable<string> folders,IEnumerable<string> names)
        {
            if(line.Length>Read) line=line.Substring(0,Read);
            line=line.Replace('\\','/');
            foreach(var folder in folders)
                if(folder?.Length>3) line=line.Replace(folder.Replace('\\','/').TrimEnd('/'),"[folder]",StringComparison.OrdinalIgnoreCase);
            line=Secret.Replace(line,"[key]");
            line=Road.Replace(line,"[path]");
            line=Mail.Replace(line,"[address]");
            line=Number.Replace(line,"[address]");
            line=Host.Replace(line,"[address]");
            line=Code.Replace(line,"[key]");
            foreach(var name in names)
                line=name.Length>3 ? line.Replace(name,"[name]",StringComparison.OrdinalIgnoreCase) :
                    Regex.Replace(line,@"(?<!\w)"+Regex.Escape(name)+@"(?!\w)","[name]",Any);
            var text=new StringBuilder(line);
            for(int i=0;i<text.Length;i++)
                if(text[i]=='@' || text[i]=='\t') text[i]=' ';
                else if(text[i] is <' ' or >'~') text[i]='?';
            if(text.Length>Longest) text.Length=Longest;
            return text.ToString().TrimEnd();
        }
    }
}
