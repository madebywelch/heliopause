using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class WeatherDebug
    {
        readonly List<(string ship,uint animal,uint plant)> history=new();
        string confirmation;
        float heading,until;
        internal string Reason,Warning;
        internal bool HasSite;
        internal Vector3 Base;
        internal Quaternion Facing;
        internal bool Confirming => confirmation!=null;

        void Report(string text)
        {
            Message=text;
            until=Time.unscaledTime+3;
        }

        void Remove(Expedition game,string ship,uint animal,uint plant,bool confirmed=false)
        {
            confirmation=null;
            string why;
            if(ship!=null)
            {
                why=Journey.RemoveShip(game,ship,confirmed,out bool ask);
                if(ask) { confirmation=ship; return; }
            }
            else if(animal!=0) why=game.Fauna.RemoveAnimal(animal);
            else if(plant!=0 && game.weather.TryGetComponent<FloraField>(out var field)) why=field.RemovePlant(plant);
            else { Report("Aim at a ship, animal or plant you placed."); return; }
            if(why==null || animal!=0) history.Remove((ship,animal,plant));
            Report(why??(ship!=null?"Ship removed.":animal!=0?"Animal removed.":"Plant removed."));
        }

        void Aim(Expedition game,Hands k)
        {
            if(Confirming)
            {
                if(k.Down(Act.Place)) Remove(game,confirmation,0,0,true);
                return;
            }
            if(Time.unscaledTime>until) Message=null;
            heading=Mathf.Repeat(heading+15*(k.TurnStep+System.Math.Sign(Hands.Scroll)),360);
            var eye=game.eyes.transform;
            var ray=new Ray(eye.position,eye.forward);
            bool hit=Physics.Raycast(ray,out var solid,160,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(k.Down(Act.TakeBack))
            {
                if(history.Count==0) Report("Nothing to undo.");
                else Remove(game,history[^1].ship,history[^1].animal,history[^1].plant);
                return;
            }
            if(k.Down(Act.TakeDown))
            {
                float reach=hit?solid.distance+.1f:160;
                uint animal=game.Fauna.PlacedAnimalAt(ray,reach);
                uint plant=game.weather.TryGetComponent<FloraField>(out var field)?field.PlacedPlantAt(ray,reach):0;
                string ship=Journey.PlacedShipAt(game,ray,reach);
                if((animal!=0?1:0)+(plant!=0?1:0)+(ship!=null?1:0)>1)
                {
                    Report("More than one in sight. Aim from another angle.");
                    return;
                }
                Remove(game,ship,animal,plant);
                return;
            }
            HasSite=hit;
            Warning=null;
            Reason="Aim at nearby ground.";
            if(!hit) return;
            Base=solid.point;
            var frame=game.Berth;
            Facing=Quaternion.Inverse(frame.Rotation)*Quaternion.Euler(0,heading,0);
            if(!GroundBed.Terrain(solid.collider)) return;
            var point=Place.Of(frame).Tread(frame.Rotation*solid.point);
            var row=Current;
            bool place=k.Down(Act.Place);
            if(row.Group==Kind.Ships)
            {
                var type=Choice(row.Id);
                Reason=Journey.ShipSite(game,type,point,heading,out var port);
                if(Reason!=null) return;
                var centre=new Place(point.World,point.East,point.North,port.Deck);
                if(CrewCoordinates.Relative(frame,centre,out var deck,out var basis))
                {
                    Facing=basis*port.Pose;
                    Base=deck+Facing*Vector3.up*type.Gear.Feet[0].y;
                }
                if(!place) return;
                Reason=Journey.PlaceShip(game,type,point,heading,out string key);
                if(Reason==null) history.Add((key,0,0));
            }
            else if(row.Group==Kind.Plants)
            {
                if(!game.weather.TryGetComponent<FloraField>(out var field))
                {
                    Reason="No planting ground nearby.";
                    return;
                }
                Reason=field.PlantSite(row.Id,point,out Warning,out var bed);
                if(Reason!=null) return;
                if(CrewCoordinates.Relative(frame,bed,out var root,out var basis))
                {
                    Base=root;
                    Facing=basis*Quaternion.Euler(0,heading,0);
                }
                if(!place) return;
                Reason=field.PlacePlant(row.Id,point,heading,out uint key);
                if(Reason==null) history.Add((null,0,key));
            }
            else
            {
                Reason=game.Fauna.AnimalSite(row.Id,point,out Warning);
                if(Reason!=null || !place) return;
                Reason=game.Fauna.PlaceAnimal(row.Id,point,heading,out uint key);
                if(Reason==null) history.Add((null,key,0));
            }
            if(Reason==null) Report(row.Name+" placed.");
            else Report(Reason);
        }
    }

    public sealed partial class Instruments
    {
        void DrawPlacement(float w,float h)
        {
            var menu=game.weather.DebugPanel;
            var row=menu.Current;
            var color=menu.Reason==null?new Color(.42f,1,.61f):CabinLight.Flare;
            if(menu.HasSite && !menu.Confirming)
            {
                lens=game.eyes.projectionMatrix*game.eyes.worldToCameraMatrix;
                lines.Clear();
                Vector3 At(float x,float y,float z) =>
                    menu.Base+menu.Facing*Vector3.Scale(row.Size,new Vector3(x,y,z));
                void Edge(Vector3 a,Vector3 b) => Stroke(a,b,color,2,w,h);
                for(int i=-1;i<=1;i+=2)
                {
                    for(int j=-1;j<=1;j+=2)
                    {
                        Edge(At(i*.5f,0,j*.5f),At(i*.5f,1,j*.5f));
                        float y=(j+1)*.5f;
                        Edge(At(i*.5f,y,-.5f),At(i*.5f,y,.5f));
                        Edge(At(-.5f,y,i*.5f),At(.5f,y,i*.5f));
                    }
                    Edge(At(i*.24f,1,.18f),At(0,1,.48f));
                }
                Edge(At(0,1,-.3f),At(0,1,.48f));
                Plot(w,h);
            }
            Fill(w/2-2,h/2-2,4,4,Ivory);
            h=Mathf.Min(h,WindowHeight/GUI.matrix.m00);
            Plate(new Rect(w/2-400,h-134,800,108),Graphite,10);
            bool pad=game.Hands.OnPad;
            string key(Btn b) => Hands.Sign(game.Settings.Physical(Ctx.Placement,b)).ToString();
            string place=pad?key(Btn.R2):"Click", back=pad?key(Btn.Circle):"Esc";
            if(menu.Confirming)
            {
                Text(0,h-117,"Remove this ship and everything in it?",20,CabinLight.Flare,w,true);
                Text(0,h-72,$"{back}   Keep ship          {place}   Remove ship and contents",17,Ivory,w,true);
                return;
            }
            Text(0,h-129,menu.Message??row.Name,19,Ivory,w,true);
            Text(0,h-97,menu.Reason??menu.Warning??"Ready to place",16,color,w,true);
            string turn=pad?key(Btn.Left)+key(Btn.Right):"Wheel";
            string remove=pad?key(Btn.L2):"X",undo=pad?key(Btn.Square):"Z";
            Text(0,h-63,$"{back}  Catalog       {turn}  Turn       {undo}  Undo       {remove}  Remove       {place}  Place",16,Brass,w,true);
        }
    }
}
