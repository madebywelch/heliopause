using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Replace the ship's shared paints on the suit with worn cloth, rubber and
    // enamel. Slot names survive, because crew tabs and the grip glove find
    // their layers by name. Every later copy of the suit inherits the result.
    internal sealed class SuitFinish : IDisposable
    {
        enum Kind { Cloth, Rubber, Enamel, Metal, Webbing, Alloy, Lamp }
        static readonly int KindId=Shader.PropertyToID("_Kind"), RestId=Shader.PropertyToID("_Rest"),
            ColorId=Shader.PropertyToID("_BaseColor"), SmoothId=Shader.PropertyToID("_Smoothness"),
            MetalId=Shader.PropertyToID("_Metallic");
        readonly Dictionary<string,Material> layers=new(StringComparer.Ordinal);
        readonly List<UnityEngine.Object> owned=new();
        readonly Shader shader;

        internal SuitFinish(Transform suit)
        {
            shader=Resources.Load<Shader>("SuitSurface");
            if(!suit || !shader) return;
            // The model faces -Z. Express the rest pose with +Z forward.
            var rest=Matrix4x4.Rotate(Quaternion.Euler(0,180,0))*suit.worldToLocalMatrix;
            // Every part was exported about the same origin.
            var pose=rest*suit.Find("SuitHelmet").localToWorldMatrix;
            foreach(var part in suit.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots=part.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                    if(slots[i] && Layer(slots[i].name,pose) is {} layer) slots[i]=layer;
                part.sharedMaterials=slots;
            }
            BubbleHelmet.Fit(suit,name=>Layer(name,pose),rest,owned);
            Glove.Fit(suit,name=>Layer(name,pose),rest,owned);
        }

        Material Layer(string name,Matrix4x4 pose)
        {
            if(layers.TryGetValue(name,out var layer) || Look(name) is not var (kind,color,smooth,metal)) return layer;
            layers[name]=layer=new Material(shader) {name=name,hideFlags=HideFlags.HideAndDontSave};
            layer.SetFloat(KindId,(int)kind);
            layer.SetColor(ColorId,color);
            layer.SetFloat(SmoothId,smooth);
            layer.SetFloat(MetalId,metal);
            layer.SetMatrix(RestId,pose);
            return layer;
        }

        static (Kind,Color,float,float)? Look(string name) => name switch
        {
            "SuitShell"=>(Kind.Cloth,new Color32(124,119,107,255),.16f,0),
            "SuitFlex"=>(Kind.Cloth,new Color32(52,56,61,255),.14f,0),
            "Wool"=>(Kind.Cloth,new Color32(196,104,42,255),.12f,0),
            "Rubber"=>(Kind.Rubber,new Color32(38,38,40,255),.34f,0),
            "Black"=>(Kind.Rubber,new Color32(24,25,28,255),.42f,0),
            // Waxed thread and pack mouldings. White thread read as rope.
            "Bone"=>(Kind.Webbing,new Color32(78,72,62,255),.22f,0),
            "Orange"=>(Kind.Enamel,new Color32(186,72,26,255),.46f,0),
            "Ivory"=>(Kind.Enamel,new Color32(196,190,178,255),.58f,0),
            "HullDark"=>(Kind.Enamel,new Color32(50,55,62,255),.45f,0),
            "DarkSteel"=>(Kind.Metal,new Color32(92,90,87,255),.48f,1),
            "Steel"=>(Kind.Metal,new Color32(172,172,170,255),.62f,1),
            // Silicone on the palms and fingertips, rubbed pale.
            "GlovePad"=>(Kind.Rubber,new Color32(96,93,86,255),.32f,0),
            "Gaiter"=>(Kind.Rubber,new Color32(74,74,75,255),.30f,0),
            // Turned titanium keeps some of its own grey under any sky.
            "SuitAlloy"=>(Kind.Alloy,new Color32(158,155,149,255),.56f,.55f),
            // Polycarbonate with a breath of gold on it, against the glare.
            "Shield"=>(Kind.Enamel,new Color32(150,104,48,255),.95f,.9f),
            "SuitLamp"=>(Kind.Lamp,new Color32(214,212,204,255),.86f,0),
            _=>null
        };

        public void Dispose()
        {
            owned.AddRange(layers.Values);
            foreach(var item in owned) UnityEngine.Object.Destroy(item);
            owned.Clear();
            layers.Clear();
        }
    }

    // Per-wearer state for one articulated copy. The value travels with each
    // renderer, so suits still share materials and batches.
    internal sealed class SuitSkin
    {
        readonly MeshRenderer[] parts;
        readonly BubbleHelmet[] domes;
        uint cloth, glass;

        internal SuitSkin(Transform suit)
        {
            parts=Array.FindAll(suit.GetComponentsInChildren<MeshRenderer>(true),
                part=>part.name is "Chest" or "PilotHelmet" or "SuitHelmet" or BubbleHelmet.Ring or BubbleHelmet.Face ||
                    part.name.StartsWith("Left",StringComparison.Ordinal) && !part.name.EndsWith("grip",StringComparison.Ordinal) ||
                    part.name.StartsWith("Right",StringComparison.Ordinal) && !part.name.EndsWith("grip",StringComparison.Ordinal));
            domes=suit.GetComponentsInChildren<BubbleHelmet>(true);
            Show(default,0,false,1);
        }

        // Cloth: swell, wet, snow, outside, chest, water line. Glass: snow, wet, how far it is up, outside.
        internal void Show(in Respiration lungs,float wet,bool outside,float shut,float soaked=0,float snow=0)
        {
            static uint Byte(float x) => (uint)RoundToInt(255*Clamp01(x));
            uint shared=1u<<31 | (outside?1u<<24:0) | Byte(wet)<<8, lying=Byte(snow);
            Set(shared | (uint)RoundToInt(31*Clamp01(.5f*soaked))<<26 | lying<<16 | Byte(lungs.Swell*.5f),shared | Byte(1-shut)<<16 | lying);
        }

        // Follow another copy of the same wearer.
        internal void Copy(MeshRenderer chest,MeshRenderer dome) => Set(chest.GetShaderUserValue() & ~(1u<<25),dome ? dome.GetShaderUserValue() : 1u<<31);

        void Set(uint value,uint pane)
        {
            if(value==cloth && pane==glass) return;
            (cloth,glass)=(value,pane);
            // Nobody can look into a closed dome, so nothing is drawn in there.
            foreach(var dome in domes) if(dome && dome.Head) dome.Head.enabled=(pane & 255u<<16)!=0;
            // Only the chest swells and carries the collar under the neck ring.
            // The other parts move with the rig. No snow lies on a face.
            foreach(var part in parts) if(part) part.SetShaderUserValue(part.name switch
            {
                "Chest"=>value | 1u<<25, "PilotHelmet" or "SuitHelmet"=>pane, BubbleHelmet.Face=>value & ~0xFF00FFu, _=>value & ~255u
            });
        }
    }
}
