using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Heliopause
{
    // The rules of a report about a shot, with invented data only. No picture.
    public static partial class LookViews
    {
        // Every way to break one limit of one field, for all fields of the schema.
        static IEnumerable<(string what,JToken bad)> Breaks(string at,JToken good,JToken rule,JObject root)
        {
            if((string)rule["$ref"] is { } link) rule=root["$defs"][link.Substring(8)];
            yield return (at+" null",JValue.CreateNull());
            yield return (at+" of another type",good.Type==JTokenType.String ? new JValue(7) : new JValue("7"));
            if(rule["minimum"]!=null) yield return (at+" too small",good.Type==JTokenType.Integer ? new JValue((long)rule["minimum"]-1) : new JValue((double)rule["minimum"]-1));
            if(rule["maximum"]!=null) yield return (at+" too large",good.Type==JTokenType.Integer ? new JValue((long)rule["maximum"]+1) : new JValue((double)rule["maximum"]+1));
            if((string)rule["type"]=="number") foreach(double odd in new[]{double.NaN,double.PositiveInfinity}) yield return (at+" not finite",new JValue(odd));
            if((string)rule["type"]=="integer") yield return (at+" not whole",new JValue(1.5));
            if(rule["maxLength"]!=null) yield return (at+" too long",new string('0',(int)rule["maxLength"]+1));
            if(rule["minLength"]!=null) yield return (at+" too short","");
            if(rule["pattern"]!=null)
            {
                yield return (at+" with a control character",(string)good+"\u0001");
                yield return (at+" with an address sign","a@b");
            }
            if(rule["enum"]!=null) yield return (at+" unknown","Nowhere");
            if(good is JObject whole)
            {
                var more=(JObject)whole.DeepClone();
                more["Extra"]=1;
                yield return (at+" with an unknown field",more);
                foreach(var name in rule["required"].Values<string>())
                {
                    var less=(JObject)whole.DeepClone();
                    less.Remove(name);
                    yield return (at+" without "+name,less);
                }
                foreach(var field in whole.Properties())
                    foreach(var (what,bad) in Breaks(at+"."+field.Name,field.Value,rule["properties"][field.Name],root))
                    {
                        var broken=(JObject)whole.DeepClone();
                        broken[field.Name]=bad;
                        yield return (what,broken);
                    }
            }
            if(good is JArray list)
            {
                yield return (at+" too many",new JArray(Enumerable.Repeat(list[0],(int)rule["maxItems"]+1)));
                if((int)rule["minItems"]>0) yield return (at+" too few",new JArray());
                foreach(var (what,bad) in Breaks(at+"[]",list[0],rule["items"],root))
                {
                    var broken=(JArray)list.DeepClone();
                    broken[0]=bad;
                    yield return (what,broken);
                }
            }
        }

        [LookView("report-rules")]
        static IEnumerator ReportRules(Vector3 spot,Vector3 light)
        {
            void Require(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException("report: "+message);
                Debug.Log("LOOK report "+message);
            }
            yield return null;
            // Put together here, so that no path or key stands in the source.
            string users="/Us"+"ers/", home=users+"zoe/", root=home+"Library/Application Support/Maker/Game", key="s"+"k-canary99";
            var folders=new[]{ root,"C:/Games/Zoe Canary/Game_Data" };
            var names=new[]{ "Zoe Canary","canarybox","zoe","Bo" };
            string Clean(string line) => GameLog.Clean(line,folders,names);
            foreach(var (line,want) in new[]
            {
                ("Contact with Ground at 3.2 m/s, 12:30:05 on VESPER at 10.5, -3.0, 4.0 m up",null),
                ("  at Heliopause.Expedition.Update () (at Assets/Heliopause/Runtime/Expedition.cs:12)",null),
                ("Ready after 3.10 s. Ground 0.10 to 1.20, 45 % / 50 %",null),
                ($"Cannot save {root}/Journey.sav. Disk full","Cannot save [folder]/Journey.sav. Disk full"),
                ("Cannot load C:\\Games\\Zoe Canary\\Game_Data\\a.dat now","Cannot load [folder]/a.dat now"),
                ($"Not found: \"{home}My canary/file one\" canary","Not found: \"[path]"),
                ("Not found D:\\canary folder\\x","Not found [path]"),
                ("Share \\\\canary\\c$","Share [path]"),
                ("see https://canary.example/x?y=canary","see [path]"),
                ("mail canary.one@mail.example now","mail [address] now"),
                ("from 192.0.2.17:7777 lost","from [address] lost"),
                ("from fe80::1c2:canary",null),
                ("from 2001:db8::1f lost","from [address] lost"),
                ("host canary.example.com:80 lost","host [address] lost"),
                ("Authorization: Bearer canary","[key]"),
                ("accessToken=canary canary","access[key]"),
                ($"used {key} here","used [key] here"),
                ("id 0123456789abcdef0123456789abcdef end","id [key] end"),
                ("Hello ZOE CANARY and bo, Bob","Hello [name] and [name], Bob"),
                ("tab\there \u0007 é","tab here ? ?")
            })
            {
                if(line.StartsWith("from fe80::1c2:")) { Require(Clean(line).StartsWith("from [address]"),"a shortened address goes"); continue; }
                Require(Clean(line)==(want??line),$"line cleaned to \"{Clean(line)}\", wanted \"{want??line}\"");
            }
            Require(Clean(new string('x',5000)+" canary").Length==GameLog.Longest || Clean(new string('x',5000)).Length<=GameLog.Longest,"a line stays short");

            // The memory of the log: newest first, repeats counted, at most 200 lines.
            var hear=typeof(GameLog).GetMethod("Hear",Static);
            void Hear(string text,string trace="",LogType type=LogType.Log) => hear.Invoke(null,new object[]{text,trace,type});
            for(int i=0;i<250;i++) Hear("line "+i);
            var heard=GameLog.Latest();
            Require(heard.Length==200 && heard[0].EndsWith("line 249") && heard[199].EndsWith("line 50"),"the log keeps the newest 200 lines");
            for(int i=0;i<999;i++) Hear("fault","where\nfrom",LogType.Exception);
            heard=GameLog.Latest();
            Require(heard.Length==200 && heard[0].Contains("999 times  fault") && heard[1].Trim()=="where" && heard[2].Trim()=="from" && !heard[3].Contains("fault"),
                "a fault in every frame counts as one");

            var type=typeof(Snapshots);
            var record=type.GetMethod("Describe",Instance).Invoke(game.GetComponent<Snapshots>(),null);
            void Set(string field,object value) => record.GetType().GetField(field).SetValue(record,value);
            var gone=new[]{"Player","Time","Screen","Message"};
            foreach(var field in gone) Set(field,"canary");
            Set("Pilots",4);
            Set("Build","0221");
            Set("System","Mac OS X 26.1 on canarybox");
            Set("Graphics","Invented GPU");
            (string,object)[] set={ ("Ship","Dray"),("Seat","Helm"),("World","VESPER"),("Seed",4000000000u),("Epoch",123456.789),("FramesPerSecond",59.94f),
                ("RenderScale",.7f),("Battery",80f),("Hull",100f),("RefreshHz",60d),("MemoryMb",65536),("GraphicsMemoryMb",49152),("Width",2560),("Height",1440) };
            foreach(var (field,value) in set) Set(field,value);
            var picked=(Snapshots.Chosen)record.GetType().GetField("Settings").GetValue(record);
            (picked.Preset,picked.Level)=("Automatic","High");
            Set("Settings",picked);
            Set("Before",Enumerable.Range(0,60).Select(i=>new Snapshots.Moment { Ago=i*.5f, Seconds=.5f, Frames=30, Milliseconds=17.1f, RenderScale=.7f,
                RawLeft=new(.15f,0), ShapedLeft=new(.047f,0), Devices=7, MoveKeys=2, Causes=1,
                Walking=i<9, Feet=Vector3.one, Position=new(1234.567f,89.1f,-i), Velocity=Vector3.forward*61.234f, Attitude=Quaternion.Euler(i,30,12) }).ToArray());
            Set("FrameCosts",Enumerable.Range(0,300).Select(i=>new Snapshots.FrameCost { ObservedAgo=i/60d, FrameMs=16.6667, MainMs=9.1234, RenderMs=7.5, GpuMs=11.25, PresentWaitMs=2.125 }).ToArray());
            Set("Contacts",Enumerable.Range(0,10).Select(i=>new HullContacts.Touch { What="Ground", World="VESPER", Time="canary", Ago=i, East=1e5, North=-2e5, Height=3, Speed=4, Cover=300 }).ToArray());
            var lines=Enumerable.Range(0,200).Select(i=>$"{i} s ago  {root}/a {home}canary "+new string('y',300)).ToArray();
            JObject Facts() => (JObject)type.GetMethod("Facts",Static).Invoke(null,new[]{record,lines,folders,names});
            var jpeg=new byte[4321];
            for(int i=0;i<jpeg.Length;i++) jpeg[i]=(byte)(i*7);
            const string note="It shook.\nThen \"bang\" é";
            byte[] Body() => ShotReport.From(Facts(),jpeg,1920,1080).Write(note,jpeg);
            var body=Body();
            var before=CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture=new CultureInfo("de-DE");
            var again=Body();
            CultureInfo.CurrentCulture=before;
            Require(body.AsSpan().SequenceEqual(again),"two reports of the same shot are byte equal, in any language");
            int end=Array.IndexOf(body,(byte)'\n');
            string text=Encoding.UTF8.GetString(body,0,end);
            Require(end<=ShotReport.MaxText && body.AsSpan(end+1).SequenceEqual(jpeg),$"one line of {end} bytes, then the picture");
            Require(text.IndexOf("canary",StringComparison.OrdinalIgnoreCase)<0 && text.IndexOf("zoe",StringComparison.OrdinalIgnoreCase)<0,
                "no path, name, message or local time leaves the record");
            var schema=ShotReport.Schema();
            var good=JObject.Parse(text);
            Require(ShotReport.Fits(good,schema,schema) && (string)good["Note"]==note && (int)good["Version"]==3,"the written report fits its own rules");
            var sample=good["Before"][0];
            Require((double)sample["RawLeft"][0]==.15 && (double)sample["ShapedLeft"][0]==.047 &&
                (int)sample["Devices"]==7 && (int)sample["MoveKeys"]==2 && (int)sample["Causes"]==1,"movement evidence survives report validation");
            var known=((JObject)schema["properties"]).Properties().Select(p=>p.Name).ToHashSet();
            Require(known.SetEquals(good.Properties().Select(p=>p.Name)) &&
                known.Count==good.Count && !gone.Append("Pilots").Any(known.Contains),$"a whole report has all {known.Count} fields and no other");
            int refused=0;
            foreach(var (what,bad) in Breaks("Report",good,schema,schema))
            {
                if(ShotReport.Fits(bad,schema,schema)) throw new InvalidOperationException("report accepted "+what);
                refused++;
            }
            Require(refused>400,$"{refused} broken reports refused, each limit of each field once");

            ShotReport With(string field,JToken value) { var facts=Facts(); facts[field]=value; return ShotReport.From(facts,jpeg,1920,1080); }
            Require(With("Ship","Canary").Facts["Ship"]==null && With("Hull",double.NaN).Facts["Hull"]==null &&
                With("Eye",new JArray(1,2,double.NaN)).Facts["Eye"]==null,"a strange value is left out and the rest stays");
            Require(With("Build","22x1")==null && With("Canary",1)==null && ShotReport.From(Facts(),jpeg,1921,1080)==null &&
                ShotReport.From(Facts(),new byte[4194305],1920,1080)==null,"a wrong build, an unknown field and a picture too large refuse the report");
            Require(ShotReport.From(Facts(),jpeg,1920,1080).Write("mail a@b.org",jpeg)==null &&
                ShotReport.From(Facts(),jpeg,1920,1080).Write("",new byte[9])==null,"an unsafe note and another picture refuse the report");
        }
    }
}
