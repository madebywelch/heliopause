using System;
using Unity.Mathematics;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using State=Heliopause.GroundBore.State;

namespace Heliopause
{
    // One deployment per host. The pack slot keeps the folded kit and its
    // reusable string of forty rods together between deployments.
    internal sealed class GroundTripod : IDisposable
    {
        readonly Expedition game;
        internal readonly Perch Site;
        internal readonly GroundBore Bore;
        internal State Status { get; private set; }
        internal float OilMl;
        GroundDrill model;
        float pending, open, turn, fall;
        Vector3 reach, landing;
        Matter falling;
        bool dirty=true, tilted, buried;

        internal GroundTripod(Expedition game,Perch site)
        {
            this.game=game;
            Site=site;
            Bore=new GroundBore(site.World,new double3(site.East,site.Level,site.North),game.Goods);
            GroundLedger.Published+=Changed;
            ImpactField.Changed+=Changed;
        }

        public void Dispose()
        {
            GroundLedger.Published-=Changed;
            ImpactField.Changed-=Changed;
            model?.Dispose();
        }

        void Changed(int world,double east,double north,float radius)
        {
            if(world==Site.World && Math.Abs(east-Site.East)<=radius+2) dirty=true;
        }

        float Height(Vector3 local)
        {
            var p=Site.Pose*local;
            double x=Site.East+p.x, z=Site.North+p.z;
            float top=GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z));
            return GroundLedger.Floor(x,Site.Level+.5f,z,top)-Site.Level;
        }

        void Feet()
        {
            dirty=false;
            buried=Height(Vector3.zero)>GroundKit.HeadLow;
            tilted=false;
            float slope=Mathf.Cos(GroundKit.Lean*Mathf.Deg2Rad);
            for(int i=0;i<3;i++)
            {
                float leg=0;
                for(int pass=0;pass<3;pass++)
                {
                    var foot=GroundKit.LegFoot(i,1,leg);
                    float error=foot.y-Height(foot);
                    if(Mathf.Abs(error)<.01f) break;
                    leg=Mathf.Clamp(leg+error/slope,-.25f,.25f);
                }
                var end=GroundKit.LegFoot(i,1,leg);
                tilted|=Mathf.Abs(end.y-Height(end))>.04f;
                reach[i]=leg;
            }
        }

        Vector3 Local(Perch spot) => Quaternion.Inverse(Site.Pose)*new Vector3((float)(spot.East-Site.East),spot.Level-Site.Level,
            (float)Math.IEEERemainder(spot.North-Site.North,2*Math.PI*OceanWorld.RadiusOf(Site.World)));

        internal Shipment Catch()
        {
            for(int i=0;i<game.Manifest.Capacity;i++)
            {
                if(game.Manifest[i] is not { Own:true, Stage:FreightStage.Ground } box || box.Spot.World!=Site.World || box.Spot.Sunk) continue;
                var offset=Local(box.Spot)-GroundKit.BoxSpot;
                var delta=Quaternion.Inverse(box.Spot.Pose)*Site.Pose*offset;
                if(Mathf.Abs(delta.x)<.20f && Mathf.Abs(delta.z)<.11f && Mathf.Abs(delta.y)<.17f) return box;
            }
            return null;
        }

        internal bool Align(ref Perch spot)
        {
            if(spot.World!=Site.World || spot.Floored || (Local(spot)-GroundKit.BoxSpot).sqrMagnitude>.35f*.35f || Catch()!=null) return false;
            var p=Site.Pose*GroundKit.BoxSpot;
            var target=Site;
            target.East+=p.x;
            target.North=Math.IEEERemainder(target.North+p.z,2*Math.PI*Site.Radius);
            target.Level+=Height(GroundKit.BoxSpot)+LeftCases.Stoop;
            if(!target.Valid || Mathf.Abs(target.Level-spot.Level)>.15f) return false;
            spot=target;
            return true;
        }

        internal void Tick(float dt,float kw)
        {
            if(GroundLog.Guest || Site.World!=OceanWorld.World || !(dt>0 && float.IsFinite(dt))) return;
            open=Mathf.MoveTowards(open,1,dt*2);
            fall=Mathf.Max(0,fall-dt);
            if(dirty) Feet();
            if(open<1) return;
            pending+=Mathf.Min(1,dt);
            while(pending>=WellState.Step)
            {
                pending-=WellState.Step;
                var box=Catch();
                int before=box?.Filled??0;
                Status=Bore.Advance(GroundTool.Clock(game),kw,tilted,buried,ref OilMl,box);
                if(box!=null && box.Filled>before)
                {
                    falling=Bore.Delivered;
                    landing=Local(box.Spot);
                    fall=.52f;
                }
            }
            if(Status==State.Feeding) turn=(turn+dt*720)%360;
        }

        internal void Draw()
        {
            if(!Site.Locate(game,out var pose) || (pose.position-game.eyes.transform.position).sqrMagnitude>220*220)
            {
                if(model!=null) model.Root.gameObject.SetActive(false);
                return;
            }
            model??=new GroundDrill(game.weather.transform);
            model.Root.gameObject.SetActive(true);
            model.Root.SetPositionAndRotation(pose.position,pose.rotation);
            bool fitted=Bore.Rods>Bore.Depth;
            model.Pose(open,Bore.Feed,turn,fitted,fitted && Bore.Depth==0,reach);
            model.Drop(game.Tools,falling,landing,1-fall/.52f);
        }

        internal bool Aim(Ray ray,out bool fold)
        {
            fold=false;
            if(!Site.Locate(game,out var pose)) return false;
            var back=Quaternion.Inverse(pose.rotation);
            var local=new Ray(back*(ray.origin-pose.position),back*ray.direction);
            if(!new Bounds(new(0,.85f,0),new(.8f,1.7f,.8f)).IntersectRay(local,out float d) || d>3) return false;
            if(Physics.Raycast(ray,d,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            var horizontal=Vector3.ProjectOnPlane(local.direction,Vector3.up);
            float axis=-Vector3.Dot(local.origin,horizontal)/Mathf.Max(.0001f,horizontal.sqrMagnitude);
            fold=local.GetPoint(Mathf.Max(d,axis)).y<.48f;
            return true;
        }

        internal string Prompt(bool fold)
        {
            string action=fold?"E   Fold tripod":Bore.Depth==Bore.Rods && Bore.Depth<GroundBore.Reach?"E   Fit 1 m rod":"Aim low to fold";
            string state=Status switch
            {
                State.Off=>"Needs 31 kW", State.Dry=>"Needs oil", State.Box=>Catch()==null?"Box under chute":"Change box",
                State.Blocked=>Bore.Trouble??"Waiting for ground", _=>Status.ToString()
            };
            return $"{action}     {Bore.Depth+Bore.Feed:0.00} m   {Bore.Contact}     {state}";
        }
    }

    sealed partial class GroundTool
    {
        internal GroundTripod Tripod { get; private set; }
        Perch placement;
        bool fold;

        internal string AimDrill(Ray ray)
        {
            if(!game.Outside || game.InOrbit || GroundLog.Guest || game.Pack.Open || game.Home.Carried!=null) return null;
            if(Tripod!=null)
            {
                if(Tripod.Aim(ray,out fold)) return Tripod.Prompt(fold);
                return game.Pack.Held==Tool.Tripod?"Tripod deployed. Aim at its base to fold.":null;
            }
            if(game.Pack.Held!=Tool.Tripod || !Physics.Raycast(ray,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(hit.collider)) return null;
            placement=Perch.Capture(game,hit.point,Quaternion.identity);
            var forward=Vector3.ProjectOnPlane(game.Rotation*ray.direction,Vector3.up);
            placement.Pose=forward.sqrMagnitude<.001f?Quaternion.identity:Quaternion.LookRotation(-forward);
            return placement.Valid?"E   Unfold tripod":null;
        }

        internal void UseDrill()
        {
            if(GroundLog.Guest) return;
            if(Tripod==null)
            {
                if(game.Pack.Held!=Tool.Tripod || !placement.Valid) return;
                game.Pack.Stow();
                Tripod=new GroundTripod(game,placement);
                game.CrewNotice("Tripod set down. Aim at the head to fit a rod.");
            }
            else if(fold)
            {
                Tripod.Dispose();
                Tripod=null;
                game.CrewNotice("Tripod folded into pack");
            }
            else if(Tripod.Bore.AddRod()) game.CrewNotice($"Rod {Tripod.Bore.Rods} fitted");
        }
    }
}
