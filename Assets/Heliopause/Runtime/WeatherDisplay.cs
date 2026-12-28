using UnityEngine;

namespace Heliopause
{
    public sealed partial class Avionics
    {
        static readonly Vector2 WeatherCentre=new(-125,-6);
        public bool InspectingWeather { get; private set; }
        double forecastLatitude,forecastLongitude;
        int forecastWorld;

        // Invert the heading-up terrain plot once. A pinned sample stays on
        // the ground as the ship climbs, translates, or turns over it.
        bool WeatherHit(Vector2 cursor,bool click,out string hint)
        {
            var offset=cursor-WeatherCentre;
            hint=null;
            if(chart.Range<=0 || Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.y))>96) return false;
            bool clear=InspectingWeather && (offset.sqrMagnitude<12*12 || (offset-Pin()).sqrMagnitude<10*10);
            hint=clear?"Return to ship weather":"Inspect surface forecast";
            if(click)
            {
                InspectingWeather=!clear;
                var arc=TerrainChart.Relative(offset,-TerrainChart.Heading(game))*(chart.Range/96);
                forecastLatitude=game.Latitude+arc.x/OceanWorld.Radius;
                forecastLongitude=game.SurfaceAngle+arc.y/OceanWorld.Radius;
                forecastWorld=OceanWorld.World;
                game.SwitchSound(!clear);
                next=0;
            }
            return true;
        }

        Vector2 Pin()
        {
            double x=forecastLatitude-game.Latitude;
            double z=System.Math.IEEERemainder(forecastLongitude-game.SurfaceAngle,2*System.Math.PI);
            return TerrainChart.Relative(new((float)x,(float)z),TerrainChart.Heading(game))*
                ((float)OceanWorld.Radius*96/chart.Range);
        }

        internal static string Visibility(float m) => !float.IsFinite(m) || m>=100000 ? ">100 KM" : Distance(Mathf.Round(m));

        // Hold the site fixed. Surface fronts travel through it even when the
        // observer is still in orbit and the hull is entirely out of the air.
        bool InspectWeather(Panel p,Squall air,float heading)
        {
            var offset=Pin();
            if(forecastWorld!=OceanWorld.World || Mathf.Max(Mathf.Abs(offset.x),Mathf.Abs(offset.y))>96)
                return InspectingWeather=false;
            var pin=WeatherCentre+offset;
            p.Circle(pin,8,5,CabinLight.Hull);
            p.Circle(pin,8,2.5f,Gold);
            var course=SiteVector(OceanWorld.World,game.Latitude,game.SurfaceAngle,forecastLatitude,forecastLongitude);
            var now=air.Front(forecastLatitude,forecastLongitude);
            string falls=SnowReading.Name(OceanWorld.World,forecastLatitude,forecastLongitude);
            NavigationHeader(p,"FORECAST");
            p.Text(8,72,course.magnitude<1?"BELOW SHIP":$"{Bearing(course):000}°   {Distance(course.magnitude)}",20,Gold,false,226);
            p.Text(8,44,$"VIS {Visibility(now.Visibility)}    {falls} {now.Rain:0%}",17,White,false,226);
            p.Bar(8,33,226,1.5f,Grid);
            for(int i=0;i<4;i++)
            {
                int minute=i==3?5:i;
                var f=i==0?now:air.Front(forecastLatitude,forecastLongitude,minute*60);
                float y=9-31*i;
                p.Text(8,y,i==0?"NOW":$"+{minute} MIN",16,Muted,false,49);
                p.Text(61,y,$"{f.SurfaceWind.magnitude:0} M/S",16,White,false,62);
                p.Text(130,y,f.Warning.Length>0?f.Warning:$"{falls} {f.Rain:0%}",16,f.Warning.Length>0?Red:Cyan,false,104);
            }
            p.Bar(-235,-111,470,1.5f,Grid);
            p.Text(-233,-135,$"HDG {Bearing(Direction(heading)):000}°    {Distance(chart.Range)}",17,White,false,193);
            p.Text(-30,-135,now.Hazard.Acid>.02f?$"SURFACE ACID  {now.Hazard.Acid:0%}":"CLICK PIN TO CLEAR",17,
                now.Hazard.Acid>.02f?Red:Cyan,false,266);
            return true;
        }

        void WeatherAdvisory(Panel p,Squall air,Squall.FrontReading surface)
        {
            if(game.Exposure.HullAcid>.02f)
            {
                p.Text(-30,-135,$"HULL ACID  {game.Exposure.HullAcid:0%}",18,Red,false,262);
                return;
            }
            for(int i=1;i<=3;i++)
            {
                int minute=i==3?5:i;
                var future=air.Front(game.Latitude,game.SurfaceAngle,60*minute);
                if(future.Warning.Length==0 || future.Warning==surface.Warning) continue;
                p.Text(-30,-135,$"+{minute} MIN   {future.Warning}",17,Red,false,262);
                return;
            }
            p.Text(-30,-135,"CLICK MAP FOR FORECAST",17,Cyan,false,262);
        }
    }
}
