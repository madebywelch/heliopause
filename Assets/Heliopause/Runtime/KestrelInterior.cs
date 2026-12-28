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
        readonly CabinSystems systems;
        readonly List<Control> controls=new();

        sealed class Control
        {
            public string circuit;
            public Transform pose;
            public Vector3 pivot,axis;
            public float angle,travel;
        }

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
            systems=game.systems;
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
            ControlAt("Tap","Tap",Vector3.forward,-32,new(-3.104f,1.005f,4.064f));
            ControlAt("Forward","Forward hob",Vector3.up,-98);
            ControlAt("Aft","Aft hob",Vector3.up,-98);
            ControlAt("WashTap","Basin tap",Vector3.right,-78,new(-3.485f,1.103f,-3.362f));
            ControlAt("WashTemp","Basin heater",Vector3.right,78,new(-3.485f,1.103f,-3.742f));
            Fixture("Tap",new(-3.104f,1.07f,4.106f),new(.076f,.25f,.077f));
            Fixture("Tap",new(-2.973f,1.121f,4.106f),new(.299f,.09f,.073f));
            Fixture("Basin tap",new(-3.365f,1.074f,-3.552f),new(.276f,.082f,.076f));
        }

        public void Fixture(string circuit,Vector3 center,Vector3 size) =>
            systems.AddFixture(circuit,center,size);

        internal Transform Get(string name) => assemblies[name].pose;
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

        void ControlAt(string name,string circuit,Vector3 axis,float angle,Vector3? pivot=null)
        {
            var (pose,rest)=assemblies[name];
            controls.Add(new Control{circuit=circuit,pose=pose,pivot=pivot??rest.center,axis=axis,angle=angle});
            Fixture(circuit,rest.center,rest.size+Vector3.one*.046f);
        }

        internal void Tick(float dt)
        {
            foreach(var control in controls)
            {
                float next=Mathf.MoveTowards(control.travel,systems.IsOn(control.circuit)?1:0,dt/.19f);
                if(next==control.travel) continue;
                control.travel=next;
                var rotation=Quaternion.AngleAxis(control.angle*Mathf.SmoothStep(0,1,next),control.axis);
                control.pose.SetLocalPositionAndRotation(control.pivot-rotation*control.pivot,rotation);
            }
        }
    }
}
