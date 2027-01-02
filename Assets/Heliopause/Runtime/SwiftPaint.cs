using System;
using UnityEngine;

namespace Heliopause
{
    // The picture that Tools/Blender/swift/bake.py wraps round her hull: cream over rescue orange,
    // what the sun and the engines did to it, the mended dent and the plate of another
    // ship. The hull shader still puts dirt, rain, frost and damage on it.
    static class SwiftPaint
    {
        internal const string Titanium="Swift treads  /  Gear  /  Satin titanium";
        const string Hull="Swift hull  /  Gear  /  Enamel";
        // How far the picture reaches aft and in all, and the height of the axis over her floor, as in bake.py.
        const float Aft=5, Length=9.5f, Axis=.75f;

        // The sky traces the curve across the top of her windshield, seen from outside.
        internal static void Crown(Material glass) => glass.SetFloat("_Crown",.5f);

        internal static void Apply(KestrelModel level)
        {
            if(level.Finish("K / silica laminate") is Material glass) Crown(glass);
            // Map the stern face in deck space so the relief spans all the plates.
            if(level.Finish("Swift cabin walls / Warm enamel") is Material walls)
            {
                walls.SetTexture("_MakeMap",Load("SwiftContours"));
                walls.SetVector("_BaseMap_ST",new(-1/3.4f,1/3.4f,.5f,.18f));
                walls.SetFloat("_CarvingZ",-3.78f);
            }
            // Stone white ceramic with shallow rubber strips across the aisle.
            if(level.Finish("Entry Swift floor / linoleum") is Material floor)
            {
                floor.SetFloat("_Grain",HullFinish.Ribs);
                floor.SetFloat("_Pitch",1/.8f);
                floor.SetFloat("_Relief",.32f);
                floor.SetFloat("_Smoothness",.36f);
                floor.SetColor("_BaseColor",new Color(.87f,.85f,.80f));
                floor.SetColor("_Tint",new Color(.22f,.235f,.23f));
            }
            // BUNK in ship.py spans -3.76 to -1.84. The blanket sits 27 cm aft
            // of its centre. A negative figure gives the centre of the stripes.
            if(level.Finish("Swift cabin quilt / Wool") is Material wool)
            {
                wool.SetFloat("_Veneer",-3.07f);
                wool.SetFloat("_Pitch",1.25f);
            }
            // The arms that carry the engines are worn to the metal, but only along their edges.
            if(level.Finish("Swift yoke  /  Gear  /  Enamel") is Material yoke) yoke.SetFloat("_Wear",.42f);
            if(level.Finish(Hull) is not Material hull) return;
            hull.SetTexture("_BaseMap",Load("SwiftPaint"));
            hull.SetTexture("_MakeMap",Load("SwiftPaintMake"));
            hull.SetVector("_BaseMap_ST",new(1/Length,1,Aft/Length,Axis));
            hull.SetFloat("_Veneer",2);
            hull.SetColor("_BaseColor",Color.white);
            hull.SetColor("_Tint",Color.white);
            // The picture has its own wear. What comes on top is what she picks up here.
            hull.SetFloat("_Wear",0);
            hull.SetFloat("_Soil",.25f);
        }

        // The shields and their four webs share enamel with the engine arms in the export.
        // Only the stern pocket gets copper. Beyond it the arms and bell merge into Swift/Afar.
        internal static Material BellShields(KestrelModel level)
        {
            Material copper=null;
            foreach(var part in level.Parts)
            {
                if(part.Path!="Swift/Bell" || part.Material!="Swift yoke web  /  Gear  /  Enamel") continue;
                if(!copper)
                {
                    var tone=HullFinish.Rgb(0xf69b62);
                    copper=HullFinish.Create("Swift  /  Drive  /  Satin copper",HullFinish.Kind.Metal,HullFinish.Place.Drive,tone,tone,1,.48f,0);
                    // Little sky reaches the recess. Keep some diffuse light on the plates.
                    copper.SetFloat("_Metallic",.55f);
                    copper.SetFloat("_Relief",.045f);
                    copper.SetFloat("_Soil",.2f);
                    copper.SetVector("_Engines",level.Type.Exhaust);
                }
                part.Wear(copper);
            }
            return copper;
        }

        // The side beams, the lower engine arms and the clamp rings of the engines are blasted, not polished, or a low sun draws a white line along them.
        // Gives back the finish it made.
        internal static Material Beams(KestrelModel level)
        {
            Material blasted=null;
            foreach(var part in level.Parts)
            {
                // From 13 m the whole ship is one group, and neither arms nor rings must turn bright there.
                if(!part.Path.StartsWith("Swift/Belly",StringComparison.Ordinal) && !part.Path.StartsWith("Swift/Engines",StringComparison.Ordinal)
                    && part.Path!="Swift/Afar") continue;
                if(part.Material!=Titanium) continue;
                if(!blasted)
                {
                    blasted=new Material(part.Paint);
                    blasted.SetFloat("_Smoothness",.38f);
                }
                part.Wear(blasted);
            }
            return blasted;
        }

        static Texture2D Load(string name) => Resources.Load<Texture2D>(name) is Texture2D found && found ? found :
            throw new System.IO.FileNotFoundException($"Missing Resources/{name}. See Tools/Blender/swift");
    }
}
