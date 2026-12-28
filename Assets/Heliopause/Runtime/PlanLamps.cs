using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The lamps of a hull with a ChannelPlan. The lenses glow by circuit, and a light belongs to each lamp. Its
    // owner says which circuits burn.
    sealed class PlanLamps
    {
        readonly List<(Material paint,Color lit,string circuit)> lenses=new();
        readonly List<(Light light,ChannelPlan.Lamp fitting)> lights=new();
        internal IReadOnlyList<(Light light,ChannelPlan.Lamp fitting)> Lights => lights;

        // A lens is the finish "<ship> lamp / <circuit>". Signals are circuits of lenses that throw no light.
        internal PlanLamps(ChannelRig rig,KestrelModel paints,string[] signals)
        {
            var circuits=new HashSet<string>(signals);
            foreach(var lamp in rig.Plan.lamps)
            {
                circuits.Add(lamp.circuit);
                bool room=lamp.kind=="room";
                var light=new GameObject(lamp.label+" light").AddComponent<Light>();
                light.transform.SetParent(rig.At(lamp.body),false);
                // A strip shines along its whole length. One point right on the wall would burn a spot into it.
                light.transform.SetLocalPositionAndRotation(lamp.position+(room ? .22f : 0)*lamp.direction,Quaternion.LookRotation(lamp.direction,Mathf.Abs(lamp.direction.y)>.9f ? Vector3.forward : Vector3.up));
                light.type=room ? LightType.Point : LightType.Spot;
                light.spotAngle=Mathf.Min(lamp.cone,120);
                light.innerSpotAngle=.6f*light.spotAngle;
                light.range=room ? 4.5f : lamp.cone<80 ? 45 : 14;
                light.intensity=(room ? 1.2f : 3.5f)*lamp.kilolumen;
                light.color=lamp.color;
                light.shadows=LightShadows.None;
                light.enabled=false;
                lights.Add((light,lamp));
            }
            foreach(string circuit in circuits)
                if(paints.Finish($"{paints.Type.Name} lamp / {circuit}") is Material paint) lenses.Add((paint,paint.GetColor("_EmissionColor"),circuit));
        }

        internal void Lit(string circuit,bool on)
        {
            foreach(var (light,fitting) in lights) if(fitting.circuit==circuit) light.enabled=on;
            Glow(circuit,on);
        }

        // Only the lenses, where somebody else decides which lamps throw light.
        internal void Glow(string circuit,bool on)
        {
            foreach(var (paint,lit,name) in lenses) if(name==circuit) paint.SetColor("_EmissionColor",on ? lit : Color.black);
        }
    }
}
