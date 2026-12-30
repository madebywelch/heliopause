using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    sealed partial class HullPlating
    {
        // A plate between two frames and two stringers, on the same joints that
        // HullSurface.hlsl draws. Torn ones are gone or hang from one edge.
        internal sealed class Plate
        {
            internal int side;
            internal float zA,zB,uA,uB,area,angle,hinge,length;
            internal Vector3 centre,normal,along;
            internal bool gone,lengthwise;

            internal float Across(Vector3 p) => side<2 ? p.y : p.x;
            internal float Run(Vector3 p) => Mathf.Abs((lengthwise ? p.z : Across(p))-hinge);
        }

        internal sealed class Tears
        {
            const float Rise=.92f;
            readonly Dictionary<(int frame,int side,int cell),Plate> plates=new();
            internal readonly List<Plate> open=new();
            readonly HullWound[] breaks;
            readonly HullWalls walls;

            // The same hash as Scatter in HullSurface.hlsl.
            static float Scatter(float x,float y)
            {
                float a=Mathf.Repeat(x*.1031f,1),b=Mathf.Repeat(y*.1030f,1),c=Mathf.Repeat(x*.0973f,1);
                float d=a*(b+33.33f)+b*(c+33.33f)+c*(a+33.33f);
                a+=d; b+=d; c+=d;
                return Mathf.Repeat((a+b)*c,1);
            }

            static float Hash(int a,int b,int c)
            {
                uint h=(uint)(a*374761393+b*668265263+c*1274126177);
                h=(h^(h>>13))*1274126177u;
                return ((h^(h>>16))&0xffff)/65536f;
            }

            static (int,int,int) Key(Vector3 p,Vector3 n,out float shift)
            {
                bool flank=Mathf.Abs(n.x)>.5f*(Mathf.Abs(n.x)+Mathf.Abs(n.y));
                int side=flank ? n.x>0?0:1 : n.y>0?2:3;
                int frame=Mathf.FloorToInt(HullWound.Frames(p.z));
                shift=Scatter(frame,flank ? 17+Mathf.Sign(n.x) : 3);
                return (frame,side,Mathf.FloorToInt((flank?p.y:p.x)/Rise+shift));
            }

            static float Station(int frame)
            {
                float z=frame/.74f;
                for(int i=0;i<5;i++) z-=(HullWound.Frames(z)-frame)/(.74f+.181f*Mathf.Cos(z*1.13f));
                return z;
            }

            internal Tears(HullPlating hull,HullWound[] wounds)
            {
                walls=hull.walls;
                breaks=Array.FindAll(wounds,w=>w.kind==HullWound.Kind.Frame && !w.mended);
                var violent=Array.FindAll(wounds,w=>w.kind==HullWound.Kind.Blow && w.speed>=12 || w.kind==HullWound.Kind.Frame);
                if(violent.Length==0) return;
                foreach(var sheet in hull.sheets)
                {
                    if(!sheet.shell || sheet.shape==null) continue;
                    var shape=sheet.shape;
                    for(int k=0;k<shape.faces.Length;k++)
                    for(int i=0;i<shape.boxes[k].Length;i++)
                    {
                        if(!Array.Exists(violent,w=>w.Near(shape.boxes[k][i]))) continue;
                        var face=shape.faces[k];
                        for(int j=i*Batch;j<Math.Min(face.Length,(i+1)*Batch);j+=3)
                        {
                            Vector3 a=shape.p[face[j]],b=shape.p[face[j+1]],c=shape.p[face[j+2]];
                            var p=(a+b+c)/3;
                            var n=(shape.n[face[j]]+shape.n[face[j+1]]+shape.n[face[j+2]]).normalized;
                            if(!walls.Outer(p,n)) continue;
                            var key=Key(p,n,out float shift);
                            if(!plates.TryGetValue(key,out var plate))
                                plates[key]=plate=new Plate { side=key.Item2, zA=Station(key.Item1), zB=Station(key.Item1+1),
                                    uA=(key.Item3-shift)*Rise, uB=(key.Item3+1-shift)*Rise };
                            float area=.5f*Vector3.Cross(b-a,c-a).magnitude;
                            plate.area+=area;
                            plate.centre+=p*area;
                            plate.normal+=n*area;
                        }
                    }
                }
                var whole=new List<((int,int,int) key,Plate plate)>();
                foreach(var pair in plates)
                {
                    var plate=pair.Value;
                    plate.centre/=Mathf.Max(plate.area,1e-6f);
                    plate.normal.Normalize();
                    if(plate.area>.22f && hull.walls.Openings(plate.centre)>.30f) whole.Add((pair.Key,plate));
                }
                // The order of a dictionary is not a fact that crews share.
                whole.Sort((a,b)=>a.key.CompareTo(b.key));
                foreach(var w in violent) Pull(w,whole);
                // Where a blow went through, the plate stays, or there is no hole to see.
                foreach(var w in wounds)
                {
                    if(!w.torn || w.mended) continue;
                    foreach(var (_,plate) in whole)
                        if(w.point.z>plate.zA && w.point.z<plate.zB && plate.Across(w.point)>plate.uA && plate.Across(w.point)<plate.uB &&
                            Vector3.Dot(plate.normal,w.inward)<-.2f && (plate.centre-w.point).sqrMagnitude<2.2f) (plate.gone,plate.angle)=(false,0);
                }
                // A plate that lost what it hangs from is gone as well.
                for(bool fell=true;fell;)
                {
                    fell=false;
                    foreach(var (_,plate) in whole)
                        if(!plate.gone && plate.angle>0 && !Held(hull,plate)) fell=plate.gone=true;
                }
                foreach(var (_,plate) in whole) if(plate.gone || plate.angle>0) open.Add(plate);
            }

            bool Held(HullPlating hull,Plate plate)
            {
                var beyond=plate.centre-plate.along*(plate.Run(plate.centre)+.18f);
                return hull.Trace(beyond+plate.normal*.35f,-plate.normal,.7f,true,out var foot) &&
                    !(plates.TryGetValue(Key(foot,plate.normal,out _),out var next) && next.gone);
            }

            static void Pull(in HullWound w,List<((int,int,int) key,Plate plate)> whole)
            {
                bool frame=w.kind==HullWound.Kind.Frame;
                var ranked=new List<(float score,float luck,Plate plate)>();
                foreach(var (key,plate) in whole)
                {
                    var d=plate.centre-w.point;
                    if(!w.Near(plate.centre)) continue;
                    if(Vector3.Dot(plate.normal,w.inward)>-.2f)
                    {
                        // Some rivets give right round a broken frame.
                        if(frame && Mathf.Abs(d.z)<1) ranked.Add((.62f,Hash(key.Item1,key.Item2,key.Item3),plate));
                        continue;
                    }
                    var flat=d-w.inward*Vector3.Dot(d,w.inward);
                    float far=frame ? new Vector2(flat.magnitude*.45f,d.z).magnitude/HullWound.Belt : flat.magnitude/w.radius;
                    if(far<1) ranked.Add((far,Hash(key.Item1,key.Item2,key.Item3),plate));
                }
                ranked.Sort((a,b)=>a.score.CompareTo(b.score));
                for(int i=0;i<ranked.Count;i++)
                {
                    var (score,luck,plate)=ranked[i];
                    // A mended ship has its plates bolted back over the ribs.
                    if(w.mended) continue;
                    float chance=frame ? 1.1f*(1-score) : 1.15f*w.wreck*(1-.8f*score);
                    bool lost=i==0 && (frame || w.speed>=26) || luck<chance*.42f;
                    if(!lost && i!=0 && luck>chance) continue;
                    plate.gone|=lost;
                    float angle=Mathf.Lerp(.22f,1.55f,Mathf.Clamp01((frame ? .50f : w.wreck)*(.45f+.9f*luck)));
                    if(angle<=plate.angle) continue;
                    plate.angle=angle;
                    // It hangs from the edge furthest from the blow.
                    var way=plate.centre-w.point;
                    float across=plate.side<2 ? way.y : way.x;
                    plate.lengthwise=Mathf.Abs(way.z)/(plate.zB-plate.zA)>Mathf.Abs(across)/(plate.uB-plate.uA);
                    bool high=(plate.lengthwise ? way.z : across)>0;
                    plate.hinge=plate.lengthwise ? high?plate.zB:plate.zA : high?plate.uB:plate.uA;
                    plate.length=plate.lengthwise ? plate.zB-plate.zA : plate.uB-plate.uA;
                    var axis=(plate.lengthwise ? Vector3.forward : plate.side<2 ? Vector3.up : Vector3.right)*(high?-1:1);
                    plate.along=Vector3.ProjectOnPlane(axis,plate.normal).normalized;
                }
            }

            internal Plate Find(Vector3 p,Vector3 n) =>
                open.Count>0 && walls.Outer(p,n.normalized) && plates.TryGetValue(Key(p,n,out _),out var plate) && (plate.gone || plate.angle>0) ? plate : null;

            // Fittings point every way, so go by where they sit.
            internal Plate Under(Vector3 p)
            {
                foreach(var plate in open)
                    if(p.z>plate.zA && p.z<plate.zB && plate.Across(p)>plate.uA && plate.Across(p)<plate.uB &&
                        Mathf.Abs(Vector3.Dot(p-plate.centre,plate.normal))<.22f) return plate;
                return null;
            }

            // Open along the crease of a broken frame.
            internal bool Pierced(Vector3 p)
            {
                foreach(var w in breaks) if(w.Near(p) && w.Parted(p,walls)) return true;
                return false;
            }

            // Lace of eaten metal. The frames behind it last longest.
            internal bool Eaten(float eaten,Vector3 p) => eaten>.42f && eaten*.72f+.30f*HullWound.Fold(p*2.7f,1.3f)>.66f;
        }
    }
}
