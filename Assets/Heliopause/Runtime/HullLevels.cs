using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Which mesh of a hull with a plan is drawn, and which of its rooms. Whoever
    // is aboard has all of her rooms around him. A partition is one sheet that
    // shows in two of them, and hiding what lies behind a shut door once took the
    // wall away. The hold alone has no window. While it is shut the hull outside of
    // it is not drawn, which spares two milliseconds.
    // From outside only what shows through the windows and the open doors is
    // drawn. A torn hull has only its full level, and every room may show
    // through the hole.
    [DefaultExecutionOrder(900)]
    sealed class HullLevels : MonoBehaviour
    {
        [Flags] internal enum Part { None, Out=1, Hold=2, Lock=4, Cabin=8, All=15 }

        // Metres from the hull at which a coarser level takes over. It gives way
        // again a tenth nearer, so a pilot standing there sees no flutter.
        static readonly float[] outside={30,110,400}, rooms={12,60,300};
        static readonly string[] hulls={null,"DrayNear","DrayFar","DrayVeryFar"}, fitouts={null,"DrayInsideNear","DrayInsideFar"};

        // The files of the coarser levels. They are read ahead with the ship.
        internal static IEnumerable<string> Files
        {
            get
            {
                foreach(string name in hulls) if(name!=null) yield return name;
                foreach(string name in fitouts) if(name!=null) yield return name;
            }
        }

        internal static int Choose(float[] edges,float metres,int now)
        {
            int level=0;
            while(level<edges.Length && metres>edges[level]*(level<now ? .9f : 1)) level++;
            return level;
        }

        // From the skin, not from the middle. The ship is 34 m long.
        internal static float Distance(ShipType ship,Vector3 eye) =>
            Mathf.Sqrt(new Bounds(new(0,.5f*ship.Size.y-1.25f,0),ship.Size).SqrDistance(eye));

        internal static Part Room(KestrelModel.Part part) => !HaulerSkin.Inside(part) ? part.Path switch
        {
            // The hold and the lock have gaps between their planks and frames, and
            // the ramp is the hold's own end wall.
            "Dray/Ramp" or "Dray/Stern frame"=>Part.Out|Part.Hold, "Dray/Hold skin" or "Dray/Hold roof" or "Dray/Hold belly" or "Dray/Sill"=>Part.Out|Part.Hold|Part.Lock,
            _=>Part.Out
        } : part.Parent switch
        {
            // A shut leaf shows a face to either side.
            "Hold door"=>Part.Hold|Part.Lock, "Cell door"=>Part.Lock|Part.Cabin, _=>Inner(part)
        };

        static Part Inner(KestrelModel.Part part) => part.Path switch
        {
            "Dray/Hold inside" or "Dray/Hold inside bolts" or "Dray/Lamps hold"=>Part.Hold,
            "Dray/Lock inside" or "Dray/Lock inside bolts" or "Dray/Lamps lock" or "Dray/Lamps bench"=>Part.Lock,
            // The board in the lock and the panel in the cab are one group.
            "Dray/Screens"=>part.Parent=="" ? Part.Lock : Part.Cabin,
            _=>Part.Cabin
        };

        // What an eye outside can see. The cab, the cell and the toilet have
        // windows, so they always stand.
        internal static Part Seen(bool crew,bool ramp,bool hold,bool cell)
        {
            var seen=Part.Out|Part.Cabin;
            if(crew || cell || ramp && hold) seen|=Part.Lock;
            // The wall between lock and hold belongs to the hold, and has no back.
            if(ramp || (seen&Part.Lock)!=0) seen|=Part.Hold;
            return seen;
        }

        // The port in the crew door is a hand wide. Farther off it is only a glint.
        internal static bool Close(Transform ship,Expedition game) =>
            (ship.InverseTransformPoint(game.eyes.transform.position)-new Vector3(-2.6f,1.8f,6.5f)).sqrMagnitude<16;

        readonly List<(KestrelModel.Part part,Part room)>[] skins=new List<(KestrelModel.Part,Part)>[4], linings=new List<(KestrelModel.Part,Part)>[3];
        KestrelModel model;
        Expedition game;
        int hull=-1,fitout=-1;
        Part shown;
        bool shade;
        internal int Hull => hull;
        internal int Fitout => fitout;
        internal Part Shown => shown;

        internal static void Install(Expedition game,KestrelModel model)
        {
            if(model.Rig==null || model.GetComponent<HullLevels>()) return;
            var levels=model.gameObject.AddComponent<HullLevels>();
            levels.game=game;
            levels.model=model;
            // Read them with the ship, not on the walk away from it.
            foreach(string name in Files) model.Level(name);
            levels.Sort(model.Parts,0,0);
            for(int i=1;i<hulls.Length;i++) levels.Sort(model.Level(hulls[i]).Parts,i,-1);
            for(int i=1;i<fitouts.Length;i++) levels.Sort(model.Level(fitouts[i]).Parts,-1,i);
        }

        void Sort(IReadOnlyList<KestrelModel.Part> parts,int skin,int lining)
        {
            if(skin>=0) skins[skin]=new();
            if(lining>=0) linings[lining]=new();
            void Add(KestrelModel.Part part)
            {
                var room=Room(part);
                ((room&Part.Out)!=0 ? skins[skin] : linings[lining]).Add((part,room));
            }
            foreach(var part in parts)
            {
                Add(part);
                foreach(var piece in model.Rig.Pieces(part)) Add(piece);
            }
        }

        static void Show(List<(KestrelModel.Part part,Part room)> parts,Part rooms)
        {
            foreach(var (part,room) in parts) part.Veiled=(rooms&room)==0;
        }

        void LateUpdate()
        {
            var eye=transform.InverseTransformPoint(game.eyes.transform.position);
            bool aboard=DrayWalls.Behind(eye);
            bool torn=game.damage.Integrity<100 || game.damage.LeakCount>0 || game.damage.Debris;
            // The rooms also have to stand while their reflections are taken.
            bool whole=torn || game.VesselLights?.Capturing==true;
            float metres=aboard ? 0 : Distance(model.Type,eye);
            bool ramp=game.ObservedRamp is { Safe:false }, hold=!(game.Bay?.CargoDoor?.Progress==0);
            var seen=whole ? Part.All :
                !aboard ? Seen(game.HatchAperture>0 || Close(transform,game),ramp,hold,!(game.Bay?.Door.Progress==0)) :
                ramp || hold || model.Type.Air.At(eye)!=ShipAir.Room.Cargo ? Part.All : Part.All&~Part.Out;
            int skin=torn ? 0 : Choose(outside,metres,hull), lining=whole ? 0 : Choose(rooms,metres,fitout);
            if(skin==hull && lining==fitout && seen==shown) return;
            for(int i=0;i<skins.Length;i++) Show(skins[i],i==skin ? seen : Part.None);
            for(int i=0;i<linings.Length;i++) Show(linings[i],i==lining ? seen : Part.None);
            foreach(var strut in model.Struts) if(strut) strut.enabled=skin==0 && (seen&Part.Out)!=0;
            // Behind shut doors the hull is still what keeps the sun out.
            bool dark=(seen&Part.Out)==0;
            if(dark || shade)
                foreach(var (part,_) in skins[2])
                {
                    if(part.Renderer.sharedMaterial.renderQueue>=2900) continue;
                    if(dark) part.Veiled=false;
                    part.Renderer.shadowCastingMode=dark ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.TwoSided;
                }
            shade=dark;
            (hull,fitout,shown)=(skin,lining,seen);
        }
    }
}
