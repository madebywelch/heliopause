using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        internal sealed class TreeKind
        {
            internal readonly string Name, Habitat, Traits;
            internal readonly float Crown, Trunk, Lifetime, Browse, Litter, Shade;
            readonly float warmth, water, wet, up, ceiling, soil, woodland, grass;
            internal readonly int Variant;
            readonly int spacing;
            readonly float minElevation, minWind, maxWind, maxUp;
            internal readonly bool Swept;
            readonly Func<Habitat,double,double,bool> site;
            readonly Action<FloraGeometry,WillowPart> model;

            internal TreeKind(string name,string habitat,string traits,Action<FloraGeometry,WillowPart> model,
                float warmth,float water,float wet,float up,float ceiling,float soil,float woodland,float grass,int spacing,
                float crown,float trunk,float lifetime,float browse,float litter,float shade,
                float minElevation=float.NegativeInfinity,float maxWind=float.PositiveInfinity,float maxUp=1,
                float minWind=0,bool swept=false,int variant=0,
                Func<Habitat,double,double,bool> site=null)
            {
                Variant=variant;
                (this.minWind,Swept)=(minWind,swept);
                (this.minElevation,this.maxWind,this.maxUp)=(minElevation,maxWind,maxUp);
                (Name,Habitat,Traits,this.model)=(name,habitat,traits,model);
                this.site=site;
                (this.warmth,this.water,this.wet,this.up,this.ceiling)=(warmth,water,wet,up,ceiling);
                (this.soil,this.woodland,this.grass,this.spacing)=(soil,woodland,grass,spacing);
                (Crown,Trunk,Lifetime,Browse,Litter,Shade)=(crown,trunk,lifetime,browse,litter,shade);
            }

            internal void Grow(FloraGeometry tree,WillowPart part) => model(tree,part);

            // The model points along +X. Gusts move leaves, never the trunk.
            internal static Quaternion Downwind => Quaternion.LookRotation(Vector3.Cross(Squall.Flow(0),Vector3.up));

            internal bool Suits(in Habitat h,bool grassyGap=false,bool drainingSlope=false,float? minWater=null,bool wetGap=false)
            {
                // Wooded measures the whole stand. On the finer grid, living turf
                // at the root can reveal a sunlit gap even in a closed grove.
                return h.Zone.Celsius>=warmth && h.Moisture>=(minWater??water) &&
                    (h.Moisture<=wet || wetGap && h.Grass>=.5f || drainingSlope && h.Up<=.9995f) &&
                    h.Up>=up && (drainingSlope || h.Up<=maxUp) &&
                    h.Elevation>=minElevation && h.Elevation<=ceiling &&
                    h.Wind>=minWind && h.Wind<=maxWind && h.Soil>=soil && h.Grass>=grass &&
                    (h.Wooded<=woodland || grassyGap && h.Grass>=.5f);
            }

            internal bool Fits(in Habitat h,int x,int z,int cellWidth,double east,double north)
            {
                if(!Suits(in h)) return false;
                // One possible host per block, jittered within its central cells.
                // Negative cells and patch boundaries use the same world grid.
                int block=(spacing+cellWidth-1)/cellWidth;
                int a=Mathf.FloorToInt(x/(float)block), b=Mathf.FloorToInt(z/(float)block);
                uint seed=OceanWorld.SiteSeed(0,a,b);
                int span=(block+1)/2;
                return x-a*block==block/4+seed%span && z-b*block==block/4+(seed>>16)%span
                    && (site==null || site(h,east,north));
            }
        }

        // Row zero is the original tree, including its three habitat varieties.
        internal static readonly TreeKind[] Trees={
            new("Tidewillow","Sheltered slopes","Hanging fronds",(g,p)=>g.TidewillowTree(p),
                -100,0,1,0,49,0,1,0,1, 2.85f,.5f,21600,.40f,1,.90f),
            new("Sunroof","Open plains","Five arched limbs carry a broad, flat crown",(g,p)=>g.Sunroof(p),
                warmth:2,water:.45f,wet:.87f,up:.975f,ceiling:38,soil:.43f,woodland:.72f,grass:.24f,spacing:5,
                crown:10,trunk:.65f,lifetime:28800,browse:.32f,litter:1.2f,shade:.76f),
            new("Skirtleaf","Damp woodland gaps","Broad leaves overlap in low skirts",(g,p)=>g.Skirtleaf(p),
                warmth:3,water:.62f,wet:.92f,up:.95f,ceiling:43,soil:.48f,woodland:.76f,grass:.26f,spacing:3,
                crown:2.65f,trunk:.34f,lifetime:14400,browse:.58f,litter:.65f,shade:.73f),
            new("Bowfall","Sunny woodland edges","Long sprays arch out and fall in curtains",(g,p)=>g.Bowfall(p),
                warmth:3,water:.45f,wet:.78f,up:.95f,ceiling:40,soil:.42f,woodland:.68f,grass:.30f,spacing:4,
                crown:6.2f,trunk:.375f,lifetime:21600,browse:.38f,litter:.95f,shade:.71f),
            new("Rushbrush","Wet banks","Thin rods fan into upright tufts",(g,p)=>g.Rushbrush(p),
                warmth:3,water:.72f,wet:1,up:.96f,ceiling:18,soil:.48f,woodland:.74f,grass:.25f,spacing:2,
                crown:1.95f,trunk:.16f,lifetime:14400,browse:.63f,litter:.46f,shade:.52f),
            new("Cairnwood","Dry lee slopes","Crooked arms carry separate rounded clusters of leaves",(g,p)=>g.Cairnwood(p),
                warmth:1,water:.40f,wet:.66f,up:.93f,ceiling:46,soil:.32f,woodland:.78f,grass:.13f,spacing:3,
                crown:5.6f,trunk:.65f,lifetime:26400,browse:.18f,litter:.62f,shade:.48f,
                minElevation:10,maxWind:.37f),
            new("Knifefan","Ridge hollows","Stiff folded blades spread from one woody base",(g,p)=>g.Knifefan(p),
                warmth:0,water:.54f,wet:.84f,up:.94f,ceiling:44,soil:.42f,woodland:.68f,grass:.16f,spacing:2,
                crown:1.82f,trunk:.18f,lifetime:14400,browse:.12f,litter:.24f,shade:.57f,
                minElevation:14,maxWind:.36f),
            new("Stairpine","Lower slopes","Shelves of leaves with daylight between them",(g,p)=>g.Stairpine(p),
                warmth:0,water:.54f,wet:.91f,up:.92f,maxUp:.995f,ceiling:35,soil:.32f,woodland:1,grass:0,spacing:3,
                crown:7,trunk:.5f,lifetime:32400,browse:.36f,litter:1.1f,shade:.72f),
            new("Needlekeep","Wet valley floors","A tight spire of rising green sprays",(g,p)=>g.Needlekeep(p),
                warmth:1,water:.68f,wet:1,up:.965f,ceiling:18,soil:.39f,woodland:1,grass:0,spacing:2,
                crown:4.5f,trunk:.55f,lifetime:32400,browse:.18f,litter:1.1f,shade:.94f),
            new("Windhook","Windy ridges","Two low tiers of leaves sweep downwind",(g,p)=>g.Windhook(p),
                warmth:0,water:.40f,wet:.93f,up:.92f,ceiling:49,soil:.26f,woodland:.81f,grass:0,spacing:3,
                crown:7.6f,trunk:.35f,lifetime:25200,browse:.24f,litter:.72f,shade:.53f,
                minWind:.30f,minElevation:12,swept:true),
            new("Burrowbush","Dry meadow margins","Arching stems leave a hollow under a low dome",(g,p)=>g.Burrowbush(p),
                warmth:2,water:.53f,wet:.69f,up:.96f,ceiling:43,soil:.4f,woodland:.60f,grass:.32f,spacing:3,
                crown:2.9f,trunk:.16f,lifetime:14400,browse:.22f,litter:.35f,shade:.66f),
            new("Organwood","Sheltered seep gullies","Five upright crowns rise from a single fork",(g,p)=>g.Organwood(p),
                warmth:3,water:.58f,wet:.90f,up:.94f,ceiling:36,soil:.48f,woodland:1,grass:0,spacing:2,
                crown:6,trunk:.64f,lifetime:28800,browse:.32f,litter:1.2f,shade:.68f,site:OrganwoodGully),
            new("Splitfin","Wet river banks","Five stems fan out from a low fork",(g,p)=>g.Splitfin(p),
                warmth:1,water:.54f,wet:1,up:.92f,ceiling:49,soil:.32f,woodland:1,grass:0,spacing:2,
                crown:6.5f,trunk:.5f,lifetime:21600,browse:.40f,litter:1,shade:.58f,variant:2,
                site:(h,_,_)=>OceanWorld.RiverTree(0) && FloraField.RiverBank(in h))
        };
    }

    public sealed partial class FloraField
    {
        // Keep the four original species blocks intact, including crew plant IDs.
        const int BaseLines=FloraLineage.SpeciesCount*LinesPerSpecies;
        internal static int LineCount => BaseLines+(FloraGeometry.Trees.Length-1)*FloraLineage.Populations;
        static bool TreeLine(int line) => line<LinesPerSpecies || line>=BaseLines && line<LineCount;

        static readonly float MaxTrunkRatio=System.Linq.Enumerable.Max(FloraGeometry.Trees,t=>t.Trunk/.5f);
        static readonly int MaxCrownReach=Mathf.CeilToInt(Mathf.Max(12,System.Linq.Enumerable.Max(FloraGeometry.Trees,t=>t.Crown*2)));

        static bool Crowded(FloraGeometry.TreeKind row,double east,double north,float scale)
        {
            float room=row.Crown*scale*1.3f;
            return Homes.Occupied(0,east,north,room) || Homes.KeepClear(0,east,north,room);
        }

        // A centre and its four neighbours each have a different spacing
        // class. Stagger the crowns and understory on the fine root grid so
        // species with similar needs no longer compete for the same few cells.
        // Only accepted roots take part. Tidewillow keeps unclaimed sites.
        static int GroveSpacing(int x,int z)
        {
            int slot=(x+2*z)%5;
            return slot<0?slot+5:slot;
        }

        internal static int GroveKind(in Habitat h,int x,int z)
        {
            const int skirtleaf=2,bowfall=3,rushbrush=4,cairnwood=5,knifefan=6,
                stairpine=7,needlekeep=8,windhook=9,burrowbush=10;
            var trees=FloraGeometry.Trees;
            switch(GroveSpacing(x,z))
            {
                case 0:
                    if(trees[bowfall].Suits(in h)) return bowfall;
                    if(trees[stairpine].Suits(in h,drainingSlope:true)) return stairpine;
                    break;
                case 1:
                    if(trees[needlekeep].Suits(in h)) return needlekeep;
                    if(trees[cairnwood].Suits(in h)) return cairnwood;
                    break;
                case 2:
                    if(trees[burrowbush].Suits(in h)) return burrowbush;
                    // Dense living turf marks a rooted gap even on saturated valley floors.
                    if(trees[skirtleaf].Suits(in h,grassyGap:true,wetGap:true)) return skirtleaf;
                    break;
                case 3:
                    if(trees[knifefan].Suits(in h,grassyGap:true)) return knifefan;
                    if(trees[rushbrush].Suits(in h,grassyGap:true,minWater:.68f)) return rushbrush;
                    break;
                case 4:
                    if(trees[windhook].Suits(in h)) return windhook;
                    break;
            }
            return 0;
        }

        static int TreeKindAt(in Habitat habitat,int x,int z,int rows,double east,double north)
        {
            int width=2*TreeRows/rows;
            // Preserve the broad Sunroof crowns and their existing spacing.
            if(FloraGeometry.Trees[1].Fits(in habitat,x,z,width,east,north)) return 1;
            if(rows!=TreeRows)
            {
                // Bank and gully specialists appended after Burrowbush keep
                // their own spacing and first claim on those narrow habitats.
                for(int kind=11;kind<FloraGeometry.Trees.Length;kind++)
                    if(FloraGeometry.Trees[kind].Fits(in habitat,x,z,width,east,north)) return kind;
                return GroveKind(in habitat,x,z);
            }
            // Older terrain keeps the original per-root ranking.
            int winner=0;
            uint best=0, seed=OceanWorld.SiteSeed(0,x,z);
            for(int kind=2;kind<FloraGeometry.Trees.Length;kind++)
            {
                if(!FloraGeometry.Trees[kind].Fits(in habitat,x,z,width,east,north)) continue;
                uint score=FloraLineage.Branch(seed,kind);
                if(winner==0 || score>best) (winner,best)=(kind,score);
            }
            return winner;
        }
    }
}
