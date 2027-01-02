using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What gives way at one spot, and what stays behind when the weight moves
    // on. The boot's sound, its print and the rut of a tyre all read this, so
    // the ear, the eye and the depth of the hole agree.
    internal readonly struct GroundBed
    {
        internal enum Kind { None, Shallow, Rock, Scree, Gravel, Soil, Sand, Mud, Grass, Snow }

        internal readonly Kind Surface;
        // Share of the deepest sinkage, and how well a wall or a tread bar
        // stands afterwards. Zero runs like dry sand, one sets like clay.
        internal readonly float Give, Crisp;
        // Share carried by stones, and how dark the bed packs.
        internal readonly float Stones, Dark;
        // Share of blown sand that is still dry.
        internal readonly float Dune;
        // Metres that a broad plate sinks for each tonne on a square metre.
        // Damp earth and roots carry a plate that a heel would cut through.
        internal readonly float Bear;
        // Bare ledge, which nothing marks but a scratch.
        internal float Hard => 1-Ramp(.0001f,.0007f,Bear);

        static float Ramp(float lo,float hi,float x)
        {
            float t=Mathf.InverseLerp(lo,hi,x);
            return t*t*(3-2*t);
        }

        GroundBed(Kind surface,float give=0,float crisp=0,float dark=0)
        {
            this=default;
            (Surface,Give,Crisp,Dark)=(surface,give,crisp,dark);
        }

        // Living sward, exposed rock and loose fines as in Habitat.Cover, water
        // in the pores and snow lying on top.
        // Every kind blends into the next, since a wheel crosses both.
        // Ground that the wind has scoured is painted like the rock, but it is
        // packed dirt. It takes a tread cleanly, about half as deep. Thin turf
        // sounds like the grass it is painted as, even where few blades stand.
        internal GroundBed(float sward,float rock,float soil,float water,float snow,float scoured=0,float turf=0,float dune=0)
        {
            float dry=1-Ramp(.46f,.64f,water), wet=Ramp(.64f,.82f,water), damp=1-dry-wet;
            // Give, crisp, stones, dark
            var fines=dry*new Vector4(1,.12f,0,.22f)+damp*new Vector4(.80f,.78f,0,.72f)+wet*new Vector4(.92f,1,0,1);
            var bed=Vector4.Lerp(new Vector4(.34f,.18f,.75f,.30f),fines,Ramp(.34f,.52f,soil));
            bed=Vector4.Lerp(bed,new Vector4(.52f,.70f,.20f,.45f),Ramp(.12f,.40f,scoured)*(1-Ramp(.34f,.52f,soil)));
            // Grit between the stones of a ledge still scuffs. The ledge does not.
            float scree=1-Ramp(.74f,.95f,rock);
            bed=Vector4.Lerp(bed,new Vector4(.14f*scree,.25f,1,.18f*scree),Ramp(.44f,.62f,rock));
            bed=Vector4.Lerp(bed,new Vector4(.33f,.40f,0,.50f),Ramp(.14f,.62f,sward));
            float loam=.019f*dry+.0055f*damp+.018f*wet;
            float bear=Mathf.Lerp(.0014f,loam,Ramp(.34f,.52f,soil));
            bear=Mathf.Lerp(bear,.0045f,Ramp(.12f,.40f,scoured)*(1-Ramp(.34f,.52f,soil)));
            bear=Mathf.Lerp(bear,.0009f*scree,Ramp(.44f,.62f,rock));
            bear=Mathf.Lerp(bear,.0046f,Ramp(.14f,.62f,sward));
            // A sand sea is grains all the way down, on a slope as in a trough.
            bed=Vector4.Lerp(bed,fines,dune);
            bear=Mathf.Lerp(bear,loam,dune);
            Dune=dune*dry;
            float drift=Ramp(.38f,.56f,snow)*(1-Ramp(.78f,.90f,rock));
            Bear=Mathf.Lerp(bear,.017f,drift);
            bed=Vector4.Lerp(bed,new Vector4(.86f,.86f,0,.10f),drift);
            (Give,Crisp,Stones,Dark)=(bed.x,bed.y,bed.z,bed.w);
            Surface=snow>.5f && rock<.85f ? Kind.Snow : dune>.5f ? water>.72f ? Kind.Mud : water<.54f ? Kind.Sand : Kind.Soil :
                sward>.30f || turf>.19f ? Kind.Grass :
                rock>.55f ? scree>.35f ? Kind.Scree : Kind.Rock :
                soil<=.45f ? Kind.Gravel : water>.72f ? Kind.Mud : water<.54f ? Kind.Sand : Kind.Soil;
        }

        enum Make : byte { Other, Land, Stone }
        // Reading a name makes garbage, and a search for ore asks up to 88 times
        // at once. Terrain is named when it is built and keeps that name while a
        // dig, a fill or a new tile swaps its mesh, so ask every collider once.
        static readonly Dictionary<Collider,Make> makes=new();
        static Make Of(Collider ground)
        {
            if(ground is not MeshCollider) return Make.Other;
            if(makes.TryGetValue(ground,out var make)) return make;
            // Destroyed colliders stay in here until then.
            if(makes.Count>=1024) makes.Clear();
            return makes[ground]=ground.name switch
            {
                "Tide pools" or "Ocean island" or "Lava benches" => Make.Land,
                "Fractured basalt" => Make.Stone,
                _ => Make.Other
            };
        }

        internal static bool Terrain(Collider ground) => Of(ground)!=Make.Other;
        // Outcrops, seam blocks, loose stones and crags.
        internal static bool Stone(Collider ground) => Of(ground)==Make.Stone;

        // Loose basalt has no UV0. Only tagged stone carries grade and ore.
        internal static Vector2 OreTag(in RaycastHit hit)
        {
            var mesh=hit.collider is MeshCollider stone ? stone.sharedMesh : null;
            return mesh && mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ? hit.textureCoord : default;
        }

        // From the climate alone, where no painted triangle is at hand.
        internal static GroundBed Of(in Habitat place) => new(place.Grass*place.Abundance(3),place.Bedrock,place.Soil,place.Moisture,
            Hearing.Snow(place),place.Rock-place.Bedrock,place.Grass,place.Sand);

        internal static GroundBed Read(Expedition game,in RaycastHit hit)
        {
            if(!Terrain(hit.collider)) return new(Kind.None);
            var point=game.Rotation*hit.point;
            float height=game.Local.Position.y+point.y;
            double east=game.Latitude*OceanWorld.Radius+point.x, north=game.SurfaceAngle*OceanWorld.Radius+point.z;
            // Both the survey shelf and streamed islands bake Habitat.Cover
            // into TEXCOORD1. Use the painted triangle's interpolated grass
            // and rock. Outcrops leave that channel empty or out, and are solid.
            var mesh=((MeshCollider)hit.collider).sharedMesh;
            // The roof keeps out rain and surf. Check the exposed layer
            // just inside the floor for loose fill over bedrock.
            if(GroundLedger.Cover(east,height,north)>0 && GroundLedger.TryField(east,north,out var field))
            {
                var layer=field.At(east,north);
                // A stone that lies under the roof stays stone.
                bool solid=Stone(hit.collider) || height<layer.head && !field.Evaluate(east,height-.05f,north,layer).spoil;
                return solid ? new(Kind.Rock) : new(0,0,1,0,0);
            }
            float rise=game.Waters.Rise(hit.point,out float reach);
            // The floor of a hole dug inland is dry, however deep it lies.
            if(rise<0 && OceanWorld.DryPit(east,north)) rise=100;
            if(!mesh || Stone(hit.collider) || !mesh.HasVertexAttribute(VertexAttribute.TexCoord1)) return new(rise<0 ? Kind.Shallow : Kind.Rock);
            // Loose sand lies under the water. It takes a sole and not its tread.
            if(rise<0) return new(Kind.Shallow,.7f,.3f,.6f);
            var cover=hit.textureCoord2;
            var place=Habitat.Sample(east,north,height,game.Rotation*hit.normal);
            // Rain that is falling now softens bare earth within minutes.
            // The green cast of the paint is thin soil over most of a dry world.
            // Only standing blades have roots that carry a wheel.
            var (snow,wet)=game.weather.Snow?.On(east,north,height,game.Rotation*hit.normal,place.Rock,place.Region.Woodland*place.Grass) ?? default;
            float water=place.Moisture+Mathf.Max(.3f*game.weather.LocalAir.Rain,.22f*wet);
            // Waves lay sand over all that crops out in their reach, wettest at
            // the water. Only marsh carries its sward down to it, as painted.
            float beach=(1-Ramp(.10f,.75f,rise-1.1f*reach))*(1-.85f*Ramp(.10f,.35f,cover.x)*(1-Ramp(0,.25f,rise)));
            float rock=1-beach, sand=.56f+.12f*(1-Ramp(.5f*reach,1.4f*reach+.05f,rise));
            return new(cover.x*rock*place.Abundance(3),place.Bedrock*rock,Mathf.Lerp(place.Soil,1,beach),Mathf.Lerp(water,Mathf.Max(water,sand),beach),
                Mathf.Max(Hearing.Snow(place),snow)*rock,(cover.y-place.Bedrock)*rock,cover.x*rock,place.Sand*rock);
        }
    }
}
