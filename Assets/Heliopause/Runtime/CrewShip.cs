using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Only share immutable mesh and paint assets. A peer must never run a
    // second flight controller, rain rig, instrument, listener or damage model.
    public sealed partial class CrewShip : IDisposable
    {
        readonly Expedition game;
        readonly Transform root, contacts, hatch, ramp, tongue, deck;
        readonly BoxCollider toe;
        BoardingSteps.DropFlight flight;
        Vector3 stairTip;
        readonly BoxCollider[] rails=new BoxCollider[2];
        readonly Quaternion bind;
        readonly Transform[] posts=new Transform[4],grips=new Transform[4];
        readonly Leg[] legs=new Leg[4];
        RaycastHit[] hits=new RaycastHit[12];
        readonly List<(MeshFilter filter,Mesh full,Mesh reduced)> detail=new();
        readonly List<Renderer> inside=new(5);
        readonly List<(Renderer renderer,int slot,Color tint)> lamps=new();
        readonly List<Renderer> jets=new(4);
        readonly MaterialPropertyBlock block=new();
        readonly List<(Renderer renderer,int slot)> throats=new();
        readonly HullPeer kestrel;
        readonly Transform surveyorTray;
        readonly (Transform leaf,Vector3 slide)[] surveyorPanels;
        readonly Vector3 surveyorOrigin;
        internal float? SwiftLift => kestrel is ChannelPeer ship && ship.model.Type==ShipType.Swift ? ship.StepLift : null;
        internal BoardingLadder Ladder => kestrel?.Ladder;
        internal SternGate Stern => kestrel?.ramp;
        internal BoxCollider Stair => kestrel?.stair;
        internal (Vector3 center,Vector3 run,float half)? StepSlope => (kestrel as PlanPeer)?.StepSlope;
        float folded, lastDrive=-1, lastDensity;
        bool close, lastLights, cabinVisible=true;

        static Transform Child(Transform parent,string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            return t;
        }

        public CrewShip(Expedition game,KestrelModel variant=null)
        {
            this.game=game;
            variant??=game.Model;
            root=Child(null,variant?"Remote "+variant.Type.Name:"Remote survey vessel");
            root.gameObject.SetActive(false);
            root.gameObject.hideFlags=HideFlags.DontSave;
            contacts=Child(root,"Remote hull");
            if(game.Model)
            {
                try
                {
                    kestrel=variant.Works ? new ChannelPeer(this,variant) : variant.Rig!=null ? new DrayPeer(this,variant) : new KestrelPeer(this,variant);
                    Exhaust(game.weather.exhaust.transform,variant.Type.Outlets);
                }
                catch
                {
                    Dispose();
                    throw;
                }
                return;
            }
            var source=game.damage.skin.transform;
            var proxy=Resources.Load<GameObject>("HullLOD");
            foreach(Transform part in source) Copy(part,proxy);
            // The room can be seen past the entry. Its leaves and tray are
            // independent of the pilot's own cabin, even if open at first sight.
            var interior=Resources.Load<GameObject>("CabinLOD");
            foreach(string key in new[]{"Deck","FlightDeck","PilotSeat","WindowDesk","Engineering","Head"})
                Copy(game.avionics.transform.Find(key),interior,true);
            var room=game.avionics.transform;
            surveyorOrigin=game.damage.transform.InverseTransformPoint(room.position);
            surveyorTray=Copy(room.Find(Joinery.StoreBody),null,true).transform;
            surveyorPanels=new (Transform,Vector3)[3];
            for(int i=0;i<surveyorPanels.Length;i++)
            {
                var name="WetPanel"+i;
                surveyorPanels[i]=(Copy(room.Find(name),null,true).transform,Joinery.SurveyorPanel(name));
            }
            bind=root.Find("Gear").localRotation;
            hatch=root.Find("Hatch");
            ramp=root.Find("Boarding ramp");
            tongue=root.Find("Boarding tongue");
            // HullSweep only loads MeshCollider terrain. These walking boxes
            // never masquerade as cliffs or trigger the local impact solver.
            Box(new(0,1.19f,-1.29f),new(4.22f,3.45f,10.43f));
            Box(new(0,1.10f,-6.94f),new(2.80f,2.85f,1.08f));
            Box(new(0,1.01f,4.85f),new(3.82f,2.59f,2.06f));
            Box(new(0,.81f,6.32f),new(2.91f,1.53f,1.34f));
            foreach(var fairing in HullSweep.Fairings) Box(fairing.center,fairing.size);
            deck=Panel(new(1.312f,.10f,1.026f)).transform;
            toe=Panel(new(1.392f,.058f,.944f));
            for(int i=0;i<rails.Length;i++) rails[i]=Panel(Vector3.one);
            for(int i=0;i<4;i++)
            {
                var key="Boarding "+(i<2?"Aft ":"Fore ")+(i%2==0?"In":"Out");
                posts[i]=root.Find(key+" post");
                grips[i]=root.Find(key+" grip");
                legs[i]=new Leg(root,i,Box(default,new(.51f,.69f,.51f)));
            }
            Exhaust(game.damage.transform);
        }

        void Exhaust(Transform mount,KestrelDrives.Bore[] outlets=null)
        {
            var keys=new[]{"Port outer","Port inner","Starboard inner","Starboard outer"};
            for(int i=0;i<keys.Length;i++)
            {
                if(outlets!=null && outlets[i].Radius==0) continue;
                var jet=Copy(mount.Find("Exhaust cones/"+keys[i]+"/Plasma"),null);
                if(!jet) continue;
                jets.Add(jet);
                // The flame of the ship at hand, on the engine of the one yonder.
                if(outlets==null || outlets==game.Model.Type.Outlets) continue;
                KestrelDrives.Volume(jet,Vector3.back,outlets[i].Radius,outlets[i].Reach);
                jet.transform.localPosition+=outlets[i].Point;
            }
        }

        BoxCollider Panel(Vector3 size)
        {
            var box=Child(contacts,"Remote ramp").gameObject.AddComponent<BoxCollider>();
            box.size=size;
            return box;
        }

        BoxCollider Box(Vector3 center,Vector3 size)
        {
            var box=contacts.gameObject.AddComponent<BoxCollider>();
            box.center=center;
            box.size=size;
            return box;
        }

        Renderer Copy(Transform source,GameObject proxy,bool cabin=false)
        {
            if(!source || !source.TryGetComponent<MeshFilter>(out var original) ||
                !source.TryGetComponent<MeshRenderer>(out var display)) return null;
            var full=ShipDetail.PhysicalMesh(original);
            var part=proxy ? proxy.transform.Find(source.name) : null;
            var reduced=part && part.TryGetComponent<MeshFilter>(out var lod) ? lod.sharedMesh : null;
            var paint=game.damage.Finishes(display);
            if(game.damage.skin.Whole(display,out var whole,out var clean)) (full,paint)=(whole,clean);
            if(reduced && reduced.subMeshCount!=paint.Length) reduced=null;
            if((cabin && reduced) || (full && full.name=="Deformed hull")) full=reduced;
            if(full && full.name=="Damaged glazing")
            {
                // A late join can follow a local breach. PressurePane retains
                // the authored asset while its MeshFilter carries live damage.
                full=Array.Find(Resources.FindObjectsOfTypeAll<Mesh>(),m=>m.name==source.name);
            }
            if(!full) return null;

            var t=Child(root,source.name);
            var frame=game.damage.transform;
            t.SetLocalPositionAndRotation(frame.InverseTransformPoint(source.position),
                Quaternion.Inverse(frame.rotation)*source.rotation);
            t.localScale=source.lossyScale;
            var filter=t.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh=reduced?reduced:full;
            if(reduced && full!=reduced) detail.Add((filter,full,reduced));
            var renderer=t.gameObject.AddComponent<MeshRenderer>();
            if(cabin) inside.Add(renderer);
            renderer.sharedMaterials=paint;
            renderer.shadowCastingMode=display.shadowCastingMode;
            renderer.receiveShadows=display.receiveShadows;
            for(int i=0;i<paint.Length;i++)
            {
                if(!paint[i] || paint[i].name!="HullLight") continue;
                if(source.name=="Nozzles") { throats.Add((renderer,i)); continue; }
                var color=source.name switch {
                    "PortNav"=>new Color(1,.01f,.006f),
                    "StarboardNav"=>new Color(.012f,1,.22f),
                    "SternNav"=>Color.white,
                    _=>new Color(1,.90f,.73f)
                };
                lamps.Add((renderer,i,color));
            }
            if(source.name is "WindowFront" or "WindowSide")
            {
                block.Clear();
                block.SetFloat("_RainAmount",0);
                block.SetFloat("_FaultCount",0);
                renderer.SetPropertyBlock(block);
            }
            return renderer;
        }

        // The FBX pivots are common to all moving parts. Derive travel in
        // vessel metres, independent of the observing pilot's suspension.
        sealed class Leg
        {
            readonly Transform upper,piston,brace,rod,shoe;
            readonly BoxCollider box;
            readonly Vector3 mount,hinge,ankle;
            public Leg(Transform root,int i,BoxCollider box)
            {
                this.box=box;
                var prefix="Gear"+(i<2?"F":"R")+(i%2==0?"L":"R");
                upper=root.Find(prefix+"Upper");
                piston=root.Find(prefix+"Piston");
                brace=root.Find(prefix+"Brace");
                rod=root.Find(prefix+"Rod");
                shoe=root.Find(prefix+"Foot");
                ankle=LandingGear.Feet[i]+Vector3.up*LandingGear.AnkleHeight;
                float side=Mathf.Sign(ankle.x),arm=Mathf.Sign(ankle.z)*.755f;
                mount=new Vector3(.689f*side,-.236f,ankle.z-arm);
                hinge=new Vector3(.689f*side,-.236f,ankle.z+arm);
            }

            public void Pose(CrewShip ship,float fold,bool probe,bool present)
            {
                if(upper.gameObject.activeSelf!=present)
                {
                    upper.gameObject.SetActive(present);
                    piston.gameObject.SetActive(present);
                    brace.gameObject.SetActive(present);
                    rod.gameObject.SetActive(present);
                    shoe.gameObject.SetActive(present);
                }
                if(!present) { box.enabled=false; return; }
                var foot=ankle+new Vector3(-Mathf.Sign(ankle.x)*.43f*fold*(2-fold),.761f*fold,0);
                var joint=Quaternion.identity;
                float travel=LandingGear.UnloadedTravel;
                if(probe && fold<.5f)
                {
                    var sole=foot-Vector3.up*LandingGear.AnkleHeight;
                    if(ship.Floor(sole,out var floor,out var normal))
                    {
                        float gap=sole.y-floor;
                        travel=Mathf.Clamp(gap,LandingGear.LoadedStop,LandingGear.UnloadedTravel);
                        float free=Mathf.Max(fold/.1f,(gap-travel)/.22f);
                        var tilt=Quaternion.FromToRotation(Vector3.up,normal);
                        joint=Quaternion.RotateTowards(Quaternion.identity,tilt,10*Mathf.SmoothStep(1,0,free));
                    }
                }
                foot.y-=travel;
                var strut=Quaternion.FromToRotation(ankle-mount,foot-mount);
                var stay=Quaternion.FromToRotation(ankle-hinge,foot-hinge);
                void Pivot(Transform part,Vector3 origin,Vector3 target,Quaternion turn) =>
                    part.SetLocalPositionAndRotation(target-turn*origin,turn*ship.bind);
                Pivot(upper,mount,mount,strut);
                Pivot(piston,ankle,foot,strut);
                Pivot(brace,hinge,hinge,stay);
                Pivot(rod,ankle,foot,stay);
                Pivot(shoe,ankle,foot,joint);
                if(ship.contacts.gameObject.activeSelf)
                {
                    box.enabled=fold<.1f;
                    box.center=foot+Vector3.up*.11f;
                }
            }
        }

        bool Floor(Vector3 local,out float floor,out Vector3 normal)
        {
            var start=root.TransformPoint(local+Vector3.up*1.4f);
            int count=Physics.RaycastNonAlloc(start,-root.up,hits,3.6f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float closest=float.PositiveInfinity;
            floor=0;
            normal=Vector3.up;
            for(int i=0;i<count;i++)
            {
                ref var h=ref hits[i];
                if(h.distance>=closest || !HullSweep.Firm(h.collider) ||
                    h.collider.TryGetComponent<FloraTrunk>(out _)) continue;
                closest=h.distance;
                floor=root.InverseTransformPoint(h.point).y;
                normal=root.InverseTransformDirection(h.normal);
            }
            return float.IsFinite(closest);
        }

        void Ramp(float amount,bool probe,float pitch,float extension)
        {
            var hinge=new Vector3(2.218f,-.064f,-3.32f);
            if(!float.IsFinite(pitch))
            {
                float floor=LandingGear.Feet[0].y;
                if(probe && amount>0 && Floor(new Vector3(4.54f,floor,-3.32f),out var ground,out _)) floor=ground;
                pitch=(Mathf.Atan2(.083f,2.541f)-Mathf.Asin(Mathf.Clamp((hinge.y-floor)/2.542f,-.24f,.63f)))*Mathf.Rad2Deg;
            }
            float Phase(float start,float span)=>Mathf.SmoothStep(0,1,(amount-start)/span);
            bool overturned=pitch< -60;
            var tilt=Quaternion.AngleAxis(Mathf.Lerp(90,Mathf.Clamp(pitch,-68,14),Phase(0,.84f)),Vector3.forward);
            var slide=Vector3.right*(Mathf.Clamp(extension,0,.989f)*Phase(.27f,.61f));
            float fold=overturned?90:90*(1-Phase(.48f,.27f)), rise=overturned?0:.314f*Phase(.75f,.25f);
            ramp.SetLocalPositionAndRotation(hinge,tilt*bind);
            tongue.SetLocalPositionAndRotation(hinge+tilt*slide,tilt*bind);
            bool solid=contacts.gameObject.activeSelf;
            if(solid)
            {
                deck.SetLocalPositionAndRotation(hinge+tilt*new Vector3(.672f,-.018f,0),tilt);
            }
            toe.transform.SetLocalPositionAndRotation(hinge+tilt*new Vector3(.856f+slide.x,-.033f,0),tilt);
            stairTip=BoardingSteps.RampEnd(tilt,slide.x);
            for(int i=0;i<4;i++)
            {
                int side=i<2?-1:1;
                bool outer=i%2==1;
                var pivot=new Vector3(outer?1.465f:.17f,.084f,side*.565f);
                var swing=Quaternion.AngleAxis(-side*fold,Vector3.right);
                var basePoint=hinge+tilt*(pivot-swing*pivot+(outer?slide:Vector3.zero));
                var turn=tilt*swing;
                posts[i].SetLocalPositionAndRotation(basePoint,turn*bind);
                grips[i].SetLocalPositionAndRotation(basePoint+turn*(Vector3.up*rise),turn*bind);
                if(!solid || outer) continue;
                var rail=rails[i/2];
                float span=1.295f+slide.x, height=.506f+rise;
                rail.size=new Vector3(span+.052f,height+.058f,.058f);
                rail.transform.SetLocalPositionAndRotation(hinge+tilt*pivot+turn*new Vector3(span*.5f,height*.5f,0),turn);
            }
        }

        void Emit(bool lights,float drive)
        {
            if(lastDrive<0 || lastLights!=lights)
            {
                lastLights=lights;
                foreach(var (renderer,slot,tint) in lamps)
                {
                    block.Clear();
                    block.SetColor("_BaseColor",lights?tint:new Color(.24f,.24f,.23f));
                    block.SetColor("_EmissionColor",lights?kestrel!=null?tint.linear*7:tint*8:Color.black);
                    renderer.SetPropertyBlock(block,slot);
                }
            }
            float density=Mathf.Clamp01(game.weather.Airflow.Density);
            if(lastDrive==drive && (drive==0 || Mathf.Abs(lastDensity-density)<.001f)) return;
            lastDrive=drive;
            lastDensity=density;
            if(throats.Count!=0)
            {
                block.Clear();
                if(kestrel==null) block.SetColor("_BaseColor",new Color(.13f,.11f,.10f));
                var hot=Vector3.Lerp(new Vector3(1,.41f,.13f),new Vector3(.42f,.74f,1),drive*1.85f);
                block.SetVector("_EmissionColor",hot*(4.6f*Mathf.Sqrt(drive)));
                foreach(var (renderer,slot) in throats) renderer.SetPropertyBlock(block,slot);
            }
            block.Clear();
            block.SetVector("_Exhaust",new Vector4(drive,density,0,drive));
            foreach(var jet in jets)
            {
                jet.enabled=drive>.003f;
                if(jet.enabled) jet.SetPropertyBlock(block);
            }
        }

        public void Show(Vector3 position,Quaternion rotation,bool gear,float door,float drive,float dt,
            bool lights=false,float ramp=0,float rampPitch=float.NaN,float rampExtension=.989f,
            int lostGear=0)
        {
            if(!root) return;
            float norm=Quaternion.Dot(rotation,rotation);
            if(!float.IsFinite(norm) || norm<1e-8f || !float.IsFinite(position.sqrMagnitude) ||
                !float.IsFinite(door) || !float.IsFinite(ramp) || !float.IsFinite(rampExtension) ||
                !float.IsFinite(drive) || !float.IsFinite(dt))
            {
                Hide();
                return;
            }
            bool first=!root.gameObject.activeSelf;
            root.SetPositionAndRotation(position,rotation.normalized);
            float d=(game.eyes.transform.position-position).sqrMagnitude;
            float goal=gear?0:1;
            folded=first?goal:Mathf.MoveTowards(folded,goal,.72f*Mathf.Max(0,dt));
            float fold=Mathf.SmoothStep(0,1,folded);
            if(kestrel!=null)
            {
                kestrel.Pose(d,fold,Mathf.Clamp01(door),Mathf.Clamp01(ramp),rampPitch,rampExtension,lostGear);
                Emit(lights,Mathf.Clamp01(drive));
                if(first) root.gameObject.SetActive(true);
                return;
            }
            bool near=d<(close?19*19:16*16);
            if(near!=close)
            {
                close=near;
                foreach(var (part,full,reduced) in detail) part.sharedMesh=near?full:reduced;
            }
            bool cabin=d<(cabinVisible?120*120:105*105);
            if(cabin!=cabinVisible)
            {
                cabinVisible=cabin;
                foreach(var renderer in inside) renderer.enabled=cabin;
            }
            bool solid=game.Outside && !game.InOrbit && d<22*22;
            if(contacts.gameObject.activeSelf!=solid) contacts.gameObject.SetActive(solid);
            bool probe=!game.InOrbit && d<85*85;
            for(int i=0;i<legs.Length;i++) legs[i].Pose(this,fold,probe,(lostGear&(1<<i))==0);
            Ramp(Mathf.Clamp01(ramp),probe,rampPitch,rampExtension);
            hatch.localPosition=Expedition.HatchTravel(1)*Mathf.Clamp01(door);
            Emit(lights,Mathf.Clamp01(drive));
            if(first) root.gameObject.SetActive(true);
        }

        // Beyond this range the hull is one small mesh in the crowd. Its lamps
        // and its engines stay as they are, because those carry a long way.
        const float Simple=125;
        MeshRenderer[] shell;
        internal void Simplify(Throng crowd,int peer,Vector3 position,Quaternion rotation,ShipType type,bool gear)
        {
            if(kestrel?.Shared==true) return;
            int figure=Throng.Vessel(type);
            float range=(game.eyes.transform.position-position).magnitude;
            bool simple=kestrel!=null && crowd?.Ready(figure)==true && range>(shell!=null?Simple-12:Simple);
            if(simple)
            {
                if(shell==null)
                {
                    shell=System.Array.FindAll(root.GetComponentsInChildren<MeshRenderer>(true),part=>
                        !part.forceRenderingOff && !jets.Contains(part) && !kestrel.Shines(part));
                    foreach(var part in shell) part.forceRenderingOff=true;
                }
                crowd.Vessel(peer,figure,position,rotation,gear);
            }
            else if(shell!=null)
            {
                foreach(var part in shell) if(part) part.forceRenderingOff=false;
                shell=null;
            }
        }

        public void Hide()
        {
            if(!root || !root.gameObject.activeSelf) return;
            root.gameObject.SetActive(false);
            flight?.Stow();
            kestrel?.Depart();
        }

        public void Dispose()
        {
            slings?.Dispose();
            slings=null;
            Hide();
            ClearDamage();
            flight?.Dispose();
            kestrel?.Dispose();
            if(root) Object.Destroy(root.gameObject);
        }
    }
}
