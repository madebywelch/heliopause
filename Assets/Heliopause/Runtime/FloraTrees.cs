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
            readonly int spacing;
            readonly Action<FloraGeometry,WillowPart> model;

            internal TreeKind(string name,string habitat,string traits,Action<FloraGeometry,WillowPart> model,
                float warmth,float water,float wet,float up,float ceiling,float soil,float woodland,float grass,int spacing,
                float crown,float trunk,float lifetime,float browse,float litter,float shade)
            {
                (Name,Habitat,Traits,this.model)=(name,habitat,traits,model);
                (this.warmth,this.water,this.wet,this.up,this.ceiling)=(warmth,water,wet,up,ceiling);
                (this.soil,this.woodland,this.grass,this.spacing)=(soil,woodland,grass,spacing);
                (Crown,Trunk,Lifetime,Browse,Litter,Shade)=(crown,trunk,lifetime,browse,litter,shade);
            }

            internal void Grow(FloraGeometry tree,WillowPart part) => model(tree,part);

            internal bool Fits(in Habitat h,int x,int z,int cellWidth)
            {
                if(h.Zone.Celsius<warmth || h.Moisture<water || h.Moisture>wet || h.Up<up ||
                    h.Elevation>ceiling || h.Soil<soil || h.Grass<grass || h.Wooded>woodland) return false;
                // One possible host per block, jittered within its central cells.
                // Negative cells and patch boundaries use the same world grid.
                int block=(spacing+cellWidth-1)/cellWidth;
                int a=Mathf.FloorToInt(x/(float)block), b=Mathf.FloorToInt(z/(float)block);
                uint seed=OceanWorld.SiteSeed(0,a,b);
                int span=(block+1)/2;
                return x-a*block==block/4+seed%span && z-b*block==block/4+(seed>>16)%span;
            }
        }

        // Row zero is the original tree, including its three habitat varieties.
        internal static readonly TreeKind[] Trees={
            new("Tidewillow","Sheltered slopes","Hanging fronds",(g,p)=>g.TidewillowTree(p),
                -100,0,1,0,49,0,1,0,1, 2.85f,.5f,21600,.40f,1,.90f),
            new("Sunroof","Open plains","Five arched limbs carry a broad, flat crown",(g,p)=>g.Sunroof(p),
                warmth:2,water:.45f,wet:.87f,up:.975f,ceiling:38,soil:.43f,woodland:.72f,grass:.24f,spacing:5,
                crown:10,trunk:.65f,lifetime:28800,browse:.32f,litter:1.2f,shade:.76f)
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

        static int TreeKindAt(in Habitat habitat,int x,int z,int rows)
        {
            for(int kind=1;kind<FloraGeometry.Trees.Length;kind++)
                if(FloraGeometry.Trees[kind].Fits(in habitat,x,z,2*TreeRows/rows)) return kind;
            return 0;
        }
    }
}
