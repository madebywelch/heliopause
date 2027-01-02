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
        // Object space of every part to the rest pose, in metres.
        internal Matrix4x4 Pose { get; private set; }

        internal SuitFinish(Transform suit)
        {
            shader=Resources.Load<Shader>("SuitSurface");
            if(!suit || !shader) return;
            // The model faces -Z. Express the rest pose with +Z forward.
            var rest=Matrix4x4.Rotate(Quaternion.Euler(0,180,0))*suit.worldToLocalMatrix;
            // Every part was exported about the same origin.
            var pose=rest*suit.Find("SuitHelmet").localToWorldMatrix;
            Pose=pose;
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

        // The same cloth and metal in the colours of another suit.
        internal Material Coat(Outfit outfit,string name,string part=null)
        {
            // The cabin suit shares shell cloth across the body, sleeves and glove backs.
            if(outfit==Outfit.Cabin)
                name=(part,name) switch
                {
                    ("LeftArm" or "RightArm" or "LeftForearm" or "RightForearm","SuitShell")=>"CabinSleeve",
                    ("LeftForearm" or "RightForearm","Black")=>"Orange", // 6 mm wrist seal
                    ("LeftGlove" or "RightGlove","SuitShell")=>"SuitFlex",
                    _=>name
                };
            return Layer(name,Pose,outfit);
        }

        static Color? Dye(Outfit outfit,string name) => (outfit,name) switch
        {
            // Tan canvas with brown trim.
            (Outfit.Clothes,"SuitShell")=>new Color32(150,112,70,255),
            (Outfit.Clothes,"SuitFlex")=>new Color32(72,54,42,255),
            (Outfit.Clothes,"Bone")=>new Color32(150,135,105,255),
            // Slate, so that it does not read as the field suit from afar.
            (Outfit.Cabin,"SuitShell")=>new Color32(74,88,96,255),
            (Outfit.Cabin,"SuitFlex")=>new Color32(34,38,43,255),
            (Outfit.Cabin,"Bone")=>new Color32(58,56,52,255),
            (Outfit.Cabin,"GlovePad")=>new Color32(58,63,70,255),
            // Rust red is found in snow and in the dark.
            (Outfit.Cold,"SuitShell")=>new Color32(150,72,30,255),
            (Outfit.Cold,"SuitFlex")=>new Color32(46,48,50,255),
            (Outfit.Cold,"Bone")=>new Color32(70,63,52,255),
            _=>null
        };

        Material Layer(string name,Matrix4x4 pose,Outfit outfit=Outfit.Field)
        {
            var dye=Dye(outfit,name);
            string key=dye.HasValue?name+(int)outfit:name;
            if(layers.TryGetValue(key,out var layer) || Look(name) is not var (kind,color,smooth,metal)) return layer;
            color=dye??color;
            layers[key]=layer=new Material(name=="Shield"?Resources.Load<Shader>("HoodGlass"):shader) {name=name,hideFlags=HideFlags.HideAndDontSave};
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
            "CabinYoke"=>(Kind.Cloth,new Color32(232,94,32,255),.16f,0),
            "CabinSleeve"=>(Kind.Cloth,new Color32(162,158,146,255),.16f,0),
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
            // Of the everyday clothes alone. Leather scuffs pale as rubber does.
            "Trouser"=>(Kind.Cloth,new Color32(58,66,78,255),.14f,0),
            "Shirt"=>(Kind.Cloth,new Color32(176,168,152,255),.12f,0),
            "Canvas"=>(Kind.Cloth,new Color32(88,92,72,255),.16f,0),
            "Leather"=>(Kind.Rubber,new Color32(84,54,35,255),.36f,0),
            // Turned titanium keeps some of its own grey under any sky.
            "SuitAlloy"=>(Kind.Alloy,new Color32(158,155,149,255),.56f,.55f),
            // Smoked blue polycarbonate. HoodGlass lets the face through, far off it is plain dark.
            "Shield"=>(Kind.Enamel,new Color32(33,82,117,255),.95f,0),
            "SuitLampOff"=>(Kind.Metal,new Color32(214,212,204,255),.86f,0),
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
        readonly MeshRenderer[] parts, chests;
        readonly BubbleHelmet[] domes;
        readonly Func<Outfit> Worn;
        uint cloth, glass;
        Outfit style=Outfit.Field;

        internal SuitSkin(Transform suit)
        {
            parts=Array.FindAll(suit.GetComponentsInChildren<MeshRenderer>(true),
                part=>part.name is "Chest" or "PilotHelmet" or "SuitHelmet" or BubbleHelmet.Ring or BubbleHelmet.Face ||
                    part.name.StartsWith("Left",StringComparison.Ordinal) && !part.name.EndsWith("grip",StringComparison.Ordinal) ||
                    part.name.StartsWith("Right",StringComparison.Ordinal) && !part.name.EndsWith("grip",StringComparison.Ordinal));
            chests=Array.FindAll(parts,part=>part.name=="Chest");
            domes=suit.GetComponentsInChildren<BubbleHelmet>(true);
            Worn=()=>domes.Length>0?domes[0].Style:Outfit.Field;
            Show(default,0,false,1);
        }

        float pending;
        internal void Exhale(Expedition game,in Respiration lungs,Vector3 velocity,bool outside,float dt)
        {
            if(lungs.Flow<=0 || dt<=0) return;
            foreach(var dome in domes)
                if(dome.gameObject.activeInHierarchy)
                {
                    game.Exhale(dome,lungs.Flow,velocity,outside,dt,ref pending);
                    return;
                }
        }

        // Cloth: swell, wet, snow, outside, chest, water line. Glass: snow, wet, how far it is up, outside.
        internal void Show(in Respiration lungs,float wet,bool outside,float shut,float soaked=0,float snow=0)
        {
            static uint Byte(float x) => (uint)RoundToInt(255*Clamp01(x));
            uint shared=1u<<31 | (outside?1u<<24:0) | Byte(wet)<<8, lying=Byte(snow);
            Set(shared | (uint)RoundToInt(31*Clamp01(.5f*soaked))<<26 | lying<<16 | Byte(lungs.Swell*.5f),shared | Byte(1-shut)<<16 | lying);
        }

        // Follow another copy of the same wearer.
        internal void Copy(MeshRenderer chest,MeshRenderer dome) => Set(chest.GetShaderUserValue() & ~(1u<<25),
            !dome ? 1u<<31 : dome.TryGetComponent<BubbleHelmet>(out var worn) && worn.Style==Outfit.Cabin ? 1u<<31 | (uint)RoundToInt(255*worn.Up)<<16 : dome.GetShaderUserValue());

        void Set(uint value,uint pane)
        {
            var suit=Worn();
            if(value==cloth && pane==glass && suit==style) return;
            // Only the chest reads the low byte. Leave the visor and limbs alone
            // for the many frames when only the wearer's breath has changed.
            uint chest=suit==Outfit.Field?value | 1u<<25:value;
            if((value^cloth)<256u && pane==glass && suit==style)
            {
                cloth=value;
                foreach(var part in chests) if(part) part.SetShaderUserValue(chest);
                return;
            }
            (cloth,glass,style)=(value,pane,suit);
            // Nobody can look into a closed mirror dome, so nothing is drawn in there.
            foreach(var dome in domes) if(dome) dome.Open(((pane>>16) & 255u)/255f);
            // Only the chest swells and carries the collar under the neck ring.
            // The other parts move with the rig. No snow lies on a face.
            foreach(var part in parts) if(part) part.SetShaderUserValue(part.name switch
            {
                // Only the field suit has a collar that has to lie flat under the ring.
                "Chest"=>chest, "PilotHelmet" or "SuitHelmet"=>suit==Outfit.Cabin?value & ~255u:pane, BubbleHelmet.Face=>value & ~0xFF00FFu, _=>value & ~255u
            });
        }
    }
}
