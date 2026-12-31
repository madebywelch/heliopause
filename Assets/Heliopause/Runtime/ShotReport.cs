using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Heliopause
{
    // What a player may share about a shot. Resources/ShotReport.json alone says
    // which fields there are and how large each may be, and the service that
    // stores reports refuses by the same file.
    internal sealed class ShotReport
    {
        internal const int MaxText=262144;
        readonly JObject facts, schema;
        internal string Id => (string)facts["Id"];
        internal JObject Facts => (JObject)facts.DeepClone();

        internal ShotReport(JObject facts,JObject schema) => (this.facts,this.schema)=(facts,schema);

        internal static JObject Schema() => JObject.Parse(Resources.Load<TextAsset>("ShotReport").text);

        // A value outside its limits is left out. Null when even what every
        // report needs is wrong.
        internal static ShotReport From(JObject facts,ReadOnlySpan<byte> jpeg,int width,int height)
        {
            var schema=Schema();
            facts=(JObject)facts.DeepClone();
            facts["Version"]=(int)schema["properties"]["Version"]["const"];
            using var hash=SHA256.Create();
            facts["Picture"]=new JObject
            {
                ["Type"]="image/jpeg", ["Width"]=width, ["Height"]=height, ["Bytes"]=jpeg.Length,
                ["Sha256"]=Hex(hash.ComputeHash(jpeg.ToArray()))
            };
            facts.Remove("Id");
            facts.Remove("Note");
            Trim(facts,schema,schema);
            facts["Id"]=Hex(hash.ComputeHash(Line(facts))).Substring(0,32);
            var report=new ShotReport(facts,schema);
            return report.Write("",jpeg)==null ? null : report;
        }

        // The whole body as it would travel, or null when it breaks a rule.
        internal byte[] Write(string note,ReadOnlySpan<byte> jpeg)
        {
            if(Snapshots.Problem(note)!="") return null;
            var full=Facts;
            full["Note"]=note;
            if(!Fits(full,schema,schema) || jpeg.Length!=(int)full["Picture"]["Bytes"]) return null;
            var text=Line(full);
            if(text.Length>MaxText) return null;
            var body=new byte[text.Length+1+jpeg.Length];
            text.CopyTo(body,0);
            body[text.Length]=(byte)'\n';
            jpeg.CopyTo(body.AsSpan(text.Length+1));
            return body;
        }

        static byte[] Line(JToken token) => Encoding.UTF8.GetBytes(token.ToString(Formatting.None));
        internal static string Hex(byte[] bytes) => string.Concat(bytes.Select(b=>b.ToString("x2",CultureInfo.InvariantCulture)));

        static JObject Follow(JToken rule,JObject root) =>
            (string)rule["$ref"] is { } link ? (JObject)root["$defs"][link.Substring("#/$defs/".Length)] : (JObject)rule;

        static void Trim(JToken value,JObject rule,JObject root)
        {
            rule=Follow(rule,root);
            if(value is JObject some && rule["properties"] is JObject fields)
            {
                var needed=rule["required"].Values<string>().ToHashSet();
                foreach(var field in some.Properties().ToArray())
                {
                    if(fields[field.Name] is not JObject limit) continue;
                    Trim(field.Value,limit,root);
                    if(!needed.Contains(field.Name) && !Fits(field.Value,limit,root)) field.Remove();
                }
            }
            else if(value is JArray list && rule["items"] is JObject each)
                for(int i=list.Count-1;i>=0;i--)
                {
                    Trim(list[i],each,root);
                    if(!Fits(list[i],each,root)) list.RemoveAt(i);
                }
        }

        // The part of JSON Schema that the file uses. A word it does not know
        // refuses everything, so no limit is ever skipped in silence.
        internal static bool Fits(JToken value,JObject rule,JObject root)
        {
            rule=Follow(rule,root);
            foreach(var (word,limit) in rule)
            {
                bool ok=word switch
                {
                    "$schema" or "$comment" or "$defs" or "title" or "description"=>true,
                    "type"=>(string)limit switch
                    {
                        "object"=>value is JObject, "array"=>value is JArray, "string"=>value.Type==JTokenType.String,
                        "boolean"=>value.Type==JTokenType.Boolean, "integer"=>value.Type==JTokenType.Integer,
                        "number"=>value.Type==JTokenType.Integer || value.Type==JTokenType.Float && double.IsFinite((double)value),
                        _=>false
                    },
                    "const"=>JToken.DeepEquals(value,limit),
                    "enum"=>limit.Any(known=>JToken.DeepEquals(value,known)),
                    "minimum"=>Real(value) is { } low && low>=(double)limit,
                    "maximum"=>Real(value) is { } high && high<=(double)limit,
                    "minLength"=>Length(value)>=(int)limit,
                    "maxLength"=>Length(value) is var length && length>=0 && length<=(int)limit,
                    // The end of a pattern also matches before a last line break here, unlike elsewhere.
                    "pattern"=>value.Type==JTokenType.String && Regex.Match((string)value,(string)limit,RegexOptions.CultureInvariant) is { Success:true } m &&
                        m.Length==((string)value).Length,
                    "required"=>value is JObject part && limit.All(name=>part.ContainsKey((string)name)),
                    "additionalProperties"=>limit.Type==JTokenType.Boolean && !(bool)limit && value is JObject whole &&
                        whole.Properties().All(p=>rule["properties"][p.Name]!=null),
                    "properties"=>value is JObject owner && owner.Properties().All(p=>limit[p.Name] is not JObject next || Fits(p.Value,next,root)),
                    "minItems"=>value is JArray few && few.Count>=(int)limit,
                    "maxItems"=>value is JArray many && many.Count<=(int)limit,
                    "items"=>value is JArray all && all.All(item=>Fits(item,(JObject)limit,root)),
                    _=>false
                };
                if(!ok) return false;
            }
            return true;
        }

        static double? Real(JToken value) => value.Type is JTokenType.Integer or JTokenType.Float ? (double)value : null;

        // In whole characters, as JSON Schema counts.
        static int Length(JToken value) => value.Type==JTokenType.String ? ((string)value).Count(ch=>!char.IsLowSurrogate(ch)) : -1;

        internal static JValue Num(double value,int digits=3) => new(double.IsFinite(value) ? Math.Round(value,digits) : value);
        internal static JArray Vector(Vector3 v) => new(Num(v.x),Num(v.y),Num(v.z));
        internal static JArray Turn(Quaternion q) => new(Num(q.x,5),Num(q.y,5),Num(q.z,5),Num(q.w,5));

        // The report in the words of a player. Below it he can open every value.
        internal IEnumerable<(string name,string value)> Plain()
        {
            string Said(string key) => (string)facts[key];
            string Said0(string key,string unit) => facts[key] is { } v ? ((double)v).ToString("#,0",CultureInfo.InvariantCulture)+unit : null;
            bool Is(string key) => facts[key] is { } v && (bool)v;
            int Count(string key) => ((JArray)facts[key]).Count;
            string Join(params string[] parts) => string.Join(", ",parts.Where(p=>!string.IsNullOrEmpty(p)));
            string Gb(string key) => facts[key] is { } v ? $"{Math.Round((double)v/1024):0} GB" : null;
            string Title(string s) => s==null ? null : s[0]+s.Substring(1).ToLowerInvariant();
            yield return ("Build",Join(Said("Build"),Said("Platform")));
            yield return ("System",Said("System"));
            yield return ("Memory",Gb("MemoryMb"));
            yield return ("Graphics chip",Said("Graphics"));
            yield return ("Screen",facts["Width"]!=null && facts["Height"]!=null ? $"{Said("Width")} × {Said("Height")}"+
                (facts["RenderScale"] is { } scale ? $", drawn at {100*(double)scale:0} %" : "") : null);
            yield return ("Picture",Join((string)facts["Settings"]?["Preset"],Said0("FramesPerSecond"," fps")));
            yield return ("Ship, seat",Join(Said("Ship"),Said("Seat")));
            yield return ("World",Title(Said("World")));
            yield return ("Place",facts["Latitude"]!=null && facts["Longitude"]!=null ?
                FormattableString.Invariant($"{(double)facts["Latitude"]*180/Math.PI:F3}°, {(double)facts["Longitude"]*180/Math.PI:F3}°") : null);
            yield return ("Height, speed",Join(Said0("Altitude"," m"),Said0("Speed"," m/s")));
            yield return ("Seed, clock",Join(Said("Seed"),Said0("Clock"," s")));
            yield return ("Weather",Join(facts["Rain"] is { } rain ? $"Rain {100*(double)rain:0} %" : null,Said0("Celsius"," °C")));
            yield return ("State",Join(Is("Title")?"Title":null,Is("Orbit")?"In orbit":null,Is("Warping")?"In warp":null,Is("Landed")?"Landed":"Not landed",
                Is("Exterior")?"Seen from outside":null,Is("Paused")?"Paused":null,Is("Map")?"Map open":null));
            yield return ("Battery, hull",Join(Said0("Battery"," %"),Said0("Hull"," %")));
            yield return ("Hull contacts",Count("Contacts") is > 0 and var hits ? $"Last {hits}" : "None");
            yield return ("Half a minute",$"{Count("Before")} positions, {Count("FrameCosts")} frames");
            yield return ("Game log",$"{Count("Log")} lines, cleaned");
        }

        // Every value as it stands in the report, cut into lines for the screen.
        internal string[] Everything(int width)
        {
            var lines=new List<string>();
            void Add(string text)
            {
                for(int at=0;at<text.Length;at+=width) lines.Add((at>0?"      ":"")+text.Substring(at,Mathf.Min(width,text.Length-at)));
            }
            foreach(var (name,value) in facts)
                if(value is JArray { Count:>4 } or JArray { First:JObject or JValue { Type:JTokenType.String } })
                {
                    Add($"{name}: {((JArray)value).Count}");
                    foreach(var item in value) Add("   "+(item.Type==JTokenType.String ? (string)item : item.ToString(Formatting.None)));
                }
                else Add($"{name}: {(value.Type==JTokenType.String ? (string)value : value.ToString(Formatting.None))}");
            return lines.ToArray();
        }
    }
}
