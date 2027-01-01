using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    internal sealed class HomeWiring
    {
        internal readonly Transform Slip;
        internal readonly HomeCord Cord;
        internal static readonly Vector3 Floor=Vector3.up*1.25f;
        internal static readonly Vector3 Loose=HomeShipOrder.Feed.Contact+new Vector3(-.17f,-.28f,.22f);
        internal Vector3 Last;

        internal HomeWiring(Transform slip)
        {
            Slip=slip;
            Cord=new HomeCord("Dray wiring",slip);
            Access();
        }

        // Smooth walking surfaces over the six exterior and seven interior
        // treads. Coordinates from dray/plan.py are relative to the pad.
        void Access()
        {
            void Box(Vector3 at,Vector3 size,Quaternion turn)
            {
                var body=new GameObject("Dray gangway").AddComponent<BoxCollider>();
                body.transform.SetParent(Slip,false);
                body.transform.SetLocalPositionAndRotation(at-Floor,turn);
                body.size=size;
            }
            void Ramp(Vector3 start,Vector3 end,float width)
            {
                var turn=Quaternion.LookRotation(end-start,Vector3.up);
                Box((start+end)*.5f-turn*Vector3.up*.05f,new(width,.1f,(end-start).magnitude),turn);
            }
            Ramp(new(-3.88f,0,6.5f),new(-2.68f,1.25f,6.5f),.86f);
            Box(new(-.24f,1.2f,6.3f),new(4.88f,.1f,3.2f),Quaternion.identity);
            Ramp(new(.065f,1.25f,7.48f),new(.065f,2.65f,9.44f),1.03f);
            Box(new(0,2.60f,11.895f),new(2.4f,.1f,4.91f),Quaternion.identity);
            // Keep boots inside the open hatch and the crew cell.
            Box(new(-2.49f,2.3f,5.31f),new(.1f,2.1f,1.22f),Quaternion.identity);
            Box(new(-2.49f,2.3f,7.49f),new(.1f,2.1f,.82f),Quaternion.identity);
            Box(new(2.20f,2.3f,6.3f),new(.1f,2.1f,3.2f),Quaternion.identity);
            Box(new(0,2.3f,4.7f),new(4.9f,2.1f,.1f),Quaternion.identity);
            foreach(int side in new[]{-1,1})
            {
                Box(new(side*1.26f,3.65f,12),new(.1f,2,5.2f),Quaternion.identity);
                Box(new(.065f+side*.57f,2.8f,8.55f),new(.1f,3,1.9f),Quaternion.identity);
            }
            Box(new(0,3.65f,14.4f),new(2.5f,2,.1f),Quaternion.identity);
        }

        internal Vector3 Deck => Slip.position-Slip.rotation*Floor;

        internal Ray Local(Ray ray) => new(Slip.InverseTransformPoint(ray.origin)+Floor,Slip.InverseTransformDirection(ray.direction));

        internal bool Hit(Ray ray,ref float reach,bool loose,out bool aft)
        {
            var local=Local(ray);
            aft=false;
            if(PowerPort.Hit(HomeShipOrder.Feed,local,reach,out float d) ||
                loose && new Bounds(Loose+Vector3.down*.1f,new Vector3(.28f,.38f,.28f)).IntersectRay(local,out d) && d>0 && d<reach)
            {
                reach=d;
                return true;
            }
            if(!PowerPort.Hit(HomeShipOrder.Aft,local,reach,out d)) return false;
            aft=true;
            reach=d;
            return true;
        }
    }

    internal sealed partial class HomeField
    {
        internal bool AimMount(Ray ray,float reach,out View yard,out ushort id,out int index)
        {
            yard=null;
            id=0;
            index=-1;
            foreach(var v in Near)
            {
                if(!v.Awake || !v.Root || v.Distance>60) break;
                foreach(var (key,wire) in v.Wiring)
                {
                    if(!v.Site.Ships.TryGetValue(key,out var ship)) continue;
                    var local=wire.Local(ray);
                    for(int i=0;i<HomeShipOrder.Stations.Length;i++)
                    {
                        var station=HomeShipOrder.Stations[i];
                        if(ship.Stage>station.stage || !station.mount.IntersectRay(local,out float d) || d<=0 || d>=reach) continue;
                        reach=d;
                        yard=v;
                        id=key;
                        index=i;
                    }
                }
            }
            return yard!=null;
        }

        internal bool AimWire(Ray ray,float reach,out View yard,out ushort id,out bool aft)
        {
            yard=null;
            id=0;
            aft=false;
            foreach(var v in Near)
            {
                if(!v.Awake || !v.Root || v.Distance>60) break;
                foreach(var (key,wire) in v.Wiring)
                {
                    if(!v.Site.Ships.TryGetValue(key,out var ship) || ship.Stage<HomeShipOrder.Step.Wiring ||
                        !wire.Hit(ray,ref reach,ship.Stage==HomeShipOrder.Step.Wiring && ship.Carrier<0,out bool rear)) continue;
                    yard=v;
                    id=key;
                    aft=rear;
                }
            }
            return yard!=null;
        }

        void DrawWire(View v,HomeWiring wire,HomeShipOrder ship,Vector3 eye)
        {
            var feed=HomeShipOrder.Feed;
            var aft=HomeShipOrder.Aft;
            var deck=wire.Deck;
            var axes=wire.Slip.rotation;
            var origin=deck+axes*feed.Contact;
            float distance=Vector3.Distance(eye,origin);
            wire.Cord.Visible=distance<55;
            if(distance>=55) return;
            PowerPort.Draw(feed,deck,axes,1);
            PowerPort.Draw(aft,deck,axes,1);
            void Plug(Vector3 at,Quaternion turn) => One(HomeParts.Part.Plug,Matrix4x4.TRS(deck+axes*at,axes*turn,Vector3.one),
                default,new Vector4(0,0,0,1),distance);
            Plug(feed.Contact,feed.Facing);
            bool wired=ship.Stage>=HomeShipOrder.Step.Engines;
            var end=wired?aft.Contact:HomeWiring.Loose;
            var facing=wired?aft.Facing:Quaternion.LookRotation(Vector3.down,Vector3.left);
            if(ship.Carrier>=0 && HeldPlug(v.Site,ship.Carrier,false,out var hand,out var way,out var turn,out _))
            {
                end=Quaternion.Inverse(axes)*(v.Root.TransformPoint(hand-way*.1f)-deck);
                facing=Quaternion.Inverse(axes)*v.Root.rotation*turn;
            }
            Plug(end,facing);
            var from=feed.Contact+Vector3.left*.205f;
            var to=end+facing*Vector3.forward*.205f;
            if((wire.Last-to).sqrMagnitude<.000004f) return;
            wire.Last=to;
            path.Clear();
            path.Add(from-HomeWiring.Floor);
            if(wired)
            {
                // Follow the sill, with a little slack between each pair of ribs.
                for(int i=1;i<48;i++)
                {
                    float t=i/48f;
                    path.Add(Vector3.Lerp(from,to,t)-HomeWiring.Floor+Vector3.right*.12f+
                        Vector3.down*(.17f+.06f*Mathf.Abs(Mathf.Sin(6*Mathf.PI*t))));
                }
            }
            else
            {
                float sag=Mathf.Min(.9f,.18f+Vector3.Distance(from,to)*.2f);
                for(int i=1;i<40;i++)
                {
                    float t=i/40f;
                    var p=Vector3.Lerp(from,to,t)+4*t*(1-t)*(Vector3.down*sag+Vector3.left*.12f);
                    p.y=Mathf.Max(.025f,p.y);
                    path.Add(p-HomeWiring.Floor);
                }
            }
            path.Add(to-HomeWiring.Floor);
            wire.Cord.Clear();
            wire.Cord.Add(path,.024f);
            wire.Cord.Present();
        }
    }
}
