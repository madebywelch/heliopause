using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        // Match Orbit.Local at altitude and the metre grid of the terrain tiles near the ship.
        internal static Vector3 SurfaceOffset(Expedition ship,double east,double north,float ground)
        {
            double r=OceanWorld.Radius;
            double a=ship.Latitude,b=east/r,lon=north/r-ship.SurfaceAngle;
            double x=(b-a)*r,z=Math.IEEERemainder(lon,2*Math.PI)*r;
            float height=ship.InOrbit?ship.Altitude:ship.Local.Position.y;
            var grid=new Vector3((float)x,ground-height,(float)z);
            float blend=Mathf.InverseLerp(1000,4000,(float)Math.Sqrt(x*x+z*z));
            if(blend==0) return grid;
            double radial=r+ground,plane=radial*Math.Cos(b)*Math.Cos(lon),axis=radial*Math.Sin(b);
            var delta=new Vector3((float)(axis*Math.Cos(a)-plane*Math.Sin(a)),
                (float)(axis*Math.Sin(a)+plane*Math.Cos(a)-r-height),
                (float)(radial*Math.Cos(b)*Math.Sin(lon)));
            return Vector3.Lerp(grid,delta,blend);
        }

        bool CanShowPin()
        {
            if(game.pointer.MapFocused || game.Pack.Scoped || game.Pack.Scanner.Aiming ||
                game.ChangingSeat || game.Route.Active || game.Route.Assisting) return false;
            if(game.Seat==Expedition.Station.Helm)
                return game.Power.Live && game.systems.IsOn("Instruments");
            return game.Seat==Expedition.Station.Riding || Inventory.OnFoot(game);
        }

        public bool SurfacePin(out Vector3 point)
        {
            point=default;
            if(!CanShowPin() || game.Route.InTransitSpace ||
                !game.Map.TrySurfacePin(OceanWorld.World,out var latitude,out var longitude)) return false;
            point=PlacePoint(latitude,longitude,game.Seat==Expedition.Station.Helm?0:2);
            return true;
        }

        public bool FreightPin(out Vector3 point,out string label)
        {
            point=default;
            label=null;
            if(!CanShowPin()) return false;
            bool helm=game.Seat==Expedition.Station.Helm;
            bool riding=game.Seat==Expedition.Station.Riding;
            var manifest=game.Freight;
            var held=manifest?.CarriedBy(game.FreightPeer);
            if(held is { Own:true })
            {
                if(helm || riding || !game.SlingPoint(out point)) return false;
                label="SLINGS";
                return true;
            }
            if(manifest?.Focus==null) return false;
            var job=held??manifest.Focus;
            if(job.Kind==FreightKind.Pillow && game.FreightLanded && !helm && TankPin(job,out point,out label)) return true;
            bool parked=game.FreightLanded && !job.Away && CourierManifest.Near(game,job,job.PickupLeg);
            if(!helm && game.FreightLanded && !job.Away)
            {
                bool strapped=held==null && job.Stage==FreightStage.Strapped && job.PickupLeg;
                bool store=strapped || held!=null && (job.PickupLeg || !parked);
                bool unload=parked && held==null && job.Stage is FreightStage.Secured or FreightStage.Slung && game.Depot.Terminal(job.Slot);
                // Inside with a case in hand any floor will do.
                if(held!=null && !game.Outside && store) return false;
                if((riding || strapped) && (store || unload) && game.Outside && game.CargoRamp is SternGate ramp)
                {
                    point=ramp.Walkable?ramp.Tip:ramp.Sill;
                    label="STERN RAMP";
                    return true;
                }
                if(strapped) return false;
                if(store && game.SlingPoint(out point))
                {
                    label="SLINGS";
                    return true;
                }
                if(store || unload)
                {
                    point=store?game.ObservedHull.Floor:job.Stage==FreightStage.Slung && game.ObservedHull.Slings is { } bay && job.Bed<bay.Count?bay.Place(job.Bed):job.Rest;
                    label=store?"SHIP":"UNLOAD    "+job.Product;
                    return true;
                }
                if(parked && (job.Stage==FreightStage.Pickup || held!=null) &&
                    game.Depot.Terminal(job.Slot) is Transform cabinet)
                {
                    point=cabinet.TransformPoint(game.Depot.Across(job.Slot),1.4f,-.44f);
                    label=(held==null?"PICKUP":"DELIVERY")+"    "+job.Product;
                    return true;
                }
            }
            if(!game.Map.LocalGuidance(game) ||
                !FreightRoute.Site(game,out var east,out var north,out label)) return false;
            if(parked && game.Depot.Terminal(job.Slot) is Transform terminal)
                point=terminal.TransformPoint(0,1.65f,0);
            else
                point=Quaternion.Inverse(game.Rotation)*SurfaceOffset(game,east,north,OceanWorld.Height(east,north));
            return true;
        }

        bool TankPin(Shipment job,out Vector3 point,out string label)
        {
            point=default;
            label=null;
            if(job.Stage is FreightStage.Filling or FreightStage.Draining)
            {
                if(!job.Spot.Locate(game,out var at)) return false;
                point=at.position+at.rotation*Vector3.up*Pillow.Above;
                label=(job.Stage==FreightStage.Filling?"FILLING   ":"DRAINING   ")+Pillow.Volume(job);
                return true;
            }
            bool issue=job.Stage==FreightStage.Pickup;
            bool drain=job.Stage==FreightStage.Ground && Pillow.Connection(game,job,false,out _)==null;
            if((issue || drain) && game.Depot.Terminal(job.Slot) is Transform terminal)
            {
                point=terminal.TransformPoint(game.Depot.Across(job.Slot),1.35f,-.44f);
                label=issue?"PICKUP    FILL TANK":"DELIVERY    DRAIN TANK";
                return true;
            }
            bool lower=job.Stage==FreightStage.Slung && CourierManifest.Near(game,job,false);
            bool hoist=job.Stage==FreightStage.Ground && game.Cargo.Slings?.WaitingPillow()==true;
            if(!(lower || hoist) || game.Model.Rig.Plan?.touchPlates==null) return false;
            string act=lower?"slings out":"slings in";
            foreach(var plate in game.Model.Rig.Plan.touchPlates)
                if(Array.IndexOf(plate.fields,act)>=0)
                {
                    point=plate.center;
                    label=lower?"LOWER TANK":"HOIST TANK";
                    return true;
                }
            return false;
        }

        void DrawFreightPin(float w,float h,float scale)
        {
            Rect navigation=default;
            var card=game.pointer.Card;
            if(game.Seat==Expedition.Station.Helm && !game.Exterior && card.width>0)
                navigation=new Rect(card.x/scale,h-card.yMax/scale,card.width/scale,card.height/scale);
            (Rect icon,Rect caption) freight=default;
            if(FreightPin(out var point,out var label))
            {
                // Keep the chosen order marked until its own use prompt takes over.
                var order=game.Freight.CarriedBy(game.FreightPeer)??game.Freight.Focus;
                if(!game.AimingAtFreight(order.Slot))
                {
                    var accent=label.StartsWith("PICKUP",StringComparison.Ordinal)?amber:water;
                    freight=DrawPin(w,h,scale,point,label,accent,default,navigation);
                }
            }
            Rock(w,h,scale,freight);
            DrawFollowed(w,h,scale,freight,navigation);
        }

        // Leads up to the belt of a moon, then to its nearest great rock.
        void Rock(float w,float h,float scale,(Rect icon,Rect caption) freight)
        {
            var belt=game.Debris;
            if(game.Seat!=Expedition.Station.Helm || !CanShowPin() || !game.InOrbit || belt.Anchored) return;
            var target=belt.Beacon??belt.Great;
            if(target is { } at)
                DrawPin(w,h,scale,Quaternion.Inverse(game.Rotation)*at,belt.Beacon.HasValue?"RUBBLE BELT":"GREAT ROCK",amber,freight);
        }

        (Rect icon,Rect caption) DrawPin(float w,float h,float scale,Vector3 point,string label,Color accent,
            (Rect icon,Rect caption) freight=default,Rect navigation=default,PlaceKind? sign=null)
        {
            var cam=game.eyes;
            var ray=cam.transform.InverseTransformPoint(point);
            float range=ray.magnitude;
            if(!float.IsFinite(range) || range<.25f) return default;
            Vector2 center=new(w*.5f,h*.5f);
            Vector2 direction=new(ray.x,-ray.y);
            var projected=cam.WorldToScreenPoint(point);
            Vector2 pin=new(projected.x/scale,h-projected.y/scale);
            bool pilot=game.Seat==Expedition.Station.Helm;
            // Keep a below-screen cue above the physical controls.
            float top=65,bottom=pilot?(game.Exterior?h-97:h*.58f):h-143;
            bool edge=ray.z<=0 || pin.x<108 || pin.x>w-108 || pin.y<top || pin.y>bottom;
            if(edge)
            {
                if(direction.sqrMagnitude<1e-6f) direction=Vector2.right;
                float span=Mathf.Max(Mathf.Abs(direction.x)/(center.x-108),
                    Mathf.Abs(direction.y)/(direction.y<0?center.y-top:bottom-center.y));
                pin=center+direction/span;
            }
            bool Obstructed(Rect area) => area.Overlaps(freight.icon) || area.Overlaps(freight.caption) ||
                area.Overlaps(navigation);
            var icon=new Rect(pin.x-14,pin.y-14,28,28);
            if(Obstructed(icon)) return default;
            var old=GUI.matrix;
            float angle=edge?Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg:0;
            GUI.matrix=old*Matrix4x4.TRS(pin,Quaternion.Euler(0,0,angle+45),Vector3.one);
            for(int i=0;i<2 && (edge || sign==null);i++)
            {
                float t=i==0?4:2;
                Color ink=i==0?panel:accent;
                Fill(-7,-7-t*.5f,14+t*.5f,t,ink);
                Fill(7-t*.5f,-7,t,14,ink);
                if(edge) continue;
                Fill(-7-t*.5f,-7,t,14,ink);
                Fill(-7-t*.5f,7-t*.5f,14+t*.5f,t,ink);
            }
            GUI.matrix=old;
            if(!edge && sign.HasValue) game.Map.Signs.Draw(pin,30,sign.Value,accent);
            string distance=range<1000?$"{range:0} m":$"{range*.001f:N1} km";
            if(pilot && range>=1000) distance="Direct "+distance;
            string text=label+"    "+distance;
            face.fontSize=14;
            float width=face.CalcSize(new GUIContent(text)).x+24;
            float y=pin.y+(pin.y>bottom-48?-46:17);
            float x=Mathf.Clamp(pin.x-width*.5f,8,w-width-8);
            var caption=new Rect(x,y,width,28);
            // Keep the bearing fixed. Flip only the secondary caption when it
            // would obscure a freight instruction or warp control.
            if(Obstructed(caption))
            {
                caption.y=pin.y+(y>pin.y?-46:17);
                if(caption.y<top-16 || caption.yMax>bottom+16 || Obstructed(caption))
                    return (icon,default);
            }
            Fill(x,caption.y,width,28,panel);
            Text(x,caption.y-1,text,14,accent,width,true);
            return (icon,caption);
        }
    }
}
