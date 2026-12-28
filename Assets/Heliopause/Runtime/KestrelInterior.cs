using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The ship stays in deck space. Each material of a movable assembly shares
    // one transform, one closed envelope and one mechanical pivot.
    public sealed class KestrelInterior
    {
        const string Prefix="Kestrel moving ";
        readonly Dictionary<string,(Transform pose,Bounds rest)> assemblies=new();

        public Transform Root { get; }

        readonly Transform shield=new GameObject("Reactor mounts").transform;
        readonly Quaternion shieldFrame;

        // Move only the shield mesh. Controls, deck, player and colliders stay put.
        public void Vibrate(float strength,float time)
        {
            shield.localPosition=shieldFrame*new Vector3(.00045f*Mathf.Sin(time*79),
                .00037f*Mathf.Sin(time*102+.6f),.00023f*Mathf.Sin(time*61))*strength;
        }

        public KestrelInterior(Expedition game,KestrelModel model)
        {
            Root=new GameObject("Cabin mechanisms").transform;
            Root.SetParent(model.transform,false);
            shield.SetParent(Root,false);
            shieldFrame=Engineering.Facing(model.Type);
            foreach(var part in model.Parts)
            {
                if(part.Name=="Reactor   /   shield and bus") part.Transform.SetParent(shield,false);
                if(!part.Name.StartsWith(Prefix,StringComparison.Ordinal)) continue;
                string key=part.Name.Substring(Prefix.Length);
                if(!assemblies.TryGetValue(key,out var group))
                {
                    var pose=new GameObject(key).transform;
                    pose.SetParent(Root,false);
                    group=(pose,part.Bounds);
                }
                group.rest.Encapsulate(part.Bounds);
                assemblies[key]=group;
                part.Transform.SetParent(group.pose,false);
            }
            game.joinery.BindInterior(this);
        }

        // The Sounder still carries the lever of her own engine room.
        internal void Retire(string name)
        {
            if(assemblies.TryGetValue(name,out var old)) old.pose.gameObject.SetActive(false);
        }
        internal Bounds Envelope(string name) => assemblies[name].rest;

        // The same closed envelope on a model that nobody fitted out, for the
        // leaves of a friend's ship.
        internal static Bounds Rest(KestrelModel model,string key)
        {
            Bounds? rest=null;
            foreach(var part in model.Parts)
            {
                if(part.Name!=Prefix+key) continue;
                var box=rest??part.Bounds;
                box.Encapsulate(part.Bounds);
                rest=box;
            }
            return rest ?? throw new InvalidOperationException("Kestrel missing "+Prefix+key);
        }

        internal BoxCollider Shape(string name)
        {
            var (pose,rest)=assemblies[name];
            var collider=pose.gameObject.AddComponent<BoxCollider>();
            collider.center=rest.center;
            collider.size=rest.size;
            return collider;
        }
    }
}
