using UnityEngine;

namespace Heliopause
{
    // What the eye for ore has found, on the map of the ground. A ring shows how far it
    // sees from here. Where it sees nothing the display says so.
    public sealed partial class Avionics
    {
        OreEye ore;
        internal OreEye Ore => game.ObservedHull.OreEye ? ore??=new OreEye() : null;
        bool Wide => game.Crew?.Visiting==true ? game.ObservedHull.OreEye : wide;

        void Finds(Panel p,Vector2 c,float heading)
        {
            if(Ore==null) return;
            float reach=OreEye.Reach(game);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            ore.Look(east,north,reach);
            float scale=96/chart.Range;
            if(reach*scale is >6 and <94) p.Circle(c,reach*scale,1.5f,Cyan);
            foreach(var find in ore.Finds)
            {
                var way=OreEye.From(find,east,north);
                if(way.magnitude-find.Wide>reach || way.magnitude*scale>94) continue;
                var at=c+TerrainChart.Relative(way,heading)*scale;
                float r=Mathf.Clamp(find.Wide*scale,4.5f,13);
                DepositSigns.Plot(p,at,r,r*.3f,OreEye.Tint(find.Ore),PlaceKind.Ore,Crafting.Plain(find.Ore));
            }
        }

        // The nearest of them in words, or how far it has looked in vain.
        bool FindsLine(Panel p,float y)
        {
            if(Ore==null || !Wide) return false;
            float reach=OreEye.Reach(game);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            OreEye.Find? nearest=null;
            float best=float.PositiveInfinity;
            foreach(var find in ore.Finds)
            {
                float away=Mathf.Max(0,OreEye.From(find,east,north).magnitude-find.Wide);
                if(away<best && away<=reach) (nearest,best)=(find,away);
            }
            if(nearest is OreEye.Find it)
                SurfaceReading(p,y,$"{Crafting.Plain(it.Ore).ToUpperInvariant()}   /   {Bearing(OreEye.From(it,east,north)):000}°",best<1 ? "HERE" : Distance(best),OreEye.Tint(it.Ore));
            else if(Swift)
                SurfaceReading(p,y,"ORE EYE",reach<=0 ? "TOO HIGH" : $"NONE IN {Distance(reach)}",White);
            else Readout(p,y,reach<=0 ? "ORE EYE   /   TOO HIGH" : "ORE EYE   /   NOTHING WITHIN",reach<=0 ? "0 M" : Distance(reach),White);
            return true;
        }
    }
}
