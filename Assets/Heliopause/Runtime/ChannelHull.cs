using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A hull whose parts are driven by channels, as it is drawn: every level on the same bodies, and one of them
    // chosen for each group. The class of the ship adds what only she has. The game flies all of them alike.
    [DefaultExecutionOrder(-50)] // With ShipDetail, after the view has moved.
    abstract class ChannelHull : MonoBehaviour
    {
        internal ChannelRig Rig {get;private set;}
        internal KestrelModel Parts {get;private set;}
        internal GroupDetail Detail {get;private set;}
        private protected KestrelModel[] levels;
        private protected Expedition game;
        readonly List<UnityEngine.Object> made=new();
        readonly Dictionary<string,Matrix4x4> rest=new();

        // One renderer that a level draws, and the body it hangs on.
        internal readonly struct Shown
        {
            internal readonly int Level;
            internal readonly string Path;
            internal readonly string Body;
            internal readonly MeshRenderer Skin;
            internal Shown(int level,string path,string body,MeshRenderer skin) { Level=level; Path=path; Body=body; Skin=skin; }
        }
        // Everything there is to draw, for a friend's ship of the same class.
        internal readonly List<Shown> All=new();
        internal Matrix4x4 Rest(string body) => rest.TryGetValue(body,out var pose) ? pose : Matrix4x4.identity;

        // The lights that stand in the plan, and the lenses of a circuit without them.
        internal abstract IReadOnlyList<(Light light,ChannelPlan.Lamp fitting)> Lights {get;}
        internal abstract void Glow(string circuit,bool on);

        internal void Assemble(KestrelModel parts)
        {
            Parts=parts;
            Rig=parts.Rig.Works;
            foreach(var body in Rig.Plan.motion) rest[body.name]=transform.worldToLocalMatrix*Rig.At(body.name).localToWorldMatrix;
            levels=Array.ConvertAll(Rig.Plan.levels,level=>level.asset==parts.Type.Model ? parts : parts.Level(level.asset));
            Detail=new(Rig.Plan.levels);
            Fit();
            Detail.Refresh(new(0,1,30),1);
        }
        private protected abstract void Fit();

        private protected void Draw(int level,string path,Transform at,MeshRenderer skin)
        {
            Detail.Add(level,path,at,skin);
            All.Add(new(level,path,at==transform ? "" : at.name,skin));
        }

        private protected T Own<T>(T thing) where T:UnityEngine.Object
        {
            made.Add(thing);
            return thing;
        }

        private protected static T Load<T>(string name) where T:UnityEngine.Object => Resources.Load<T>(name) is T found && found ? found :
            throw new System.IO.FileNotFoundException("Missing Resources/"+name);

        internal void Watch(Expedition owner) => game=owner;

        // What moves by itself while she is flown.
        private protected virtual void Tend() {}

        private protected virtual void LateUpdate()
        {
            // A torn hull has only its full level.
            if(game)
            {
                Tend();
                Detail.Torn=game.damage.Integrity<100 || game.damage.LeakCount>0 || game.damage.Debris;
            }
            var eyes=Camera.main;
            if(eyes) Detail.Refresh(eyes.transform.position,2000*Mathf.Tan(.5f*Mathf.Deg2Rad*eyes.fieldOfView)/Mathf.Max(1,eyes.pixelHeight));
        }

        private protected virtual void OnDestroy()
        {
            foreach(var thing in made)
                if(!thing) continue;
                else if(Application.isPlaying) Destroy(thing);
                else DestroyImmediate(thing);
        }
    }
}
