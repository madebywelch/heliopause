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
        }

        internal Vector3 Deck => Slip.position-Slip.rotation*Floor;

        internal bool Hit(Ray ray,ref float reach,bool loose,out bool aft)
        {
            var local=new Ray(Slip.InverseTransformPoint(ray.origin)+Floor,Slip.InverseTransformDirection(ray.direction));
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
            if(ship.Carrier>=0 && HeldPlug(v.Site,ship.Carrier,false,out var hand,out var way,out var turn))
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
