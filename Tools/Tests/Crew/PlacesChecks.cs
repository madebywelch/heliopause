using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckPlacePackets()
        {
            static bool Read(byte[] packet,out List<(int world,Landmark place)> places)
            {
                using var stream=new MemoryStream(packet);
                using var reader=new BinaryReader(stream,new System.Text.UTF8Encoding(false,true));
                places=null;
                try { return CrewPlaces.Read(reader,out places) && stream.Position==stream.Length; }
                catch(Exception e) when(e is IOException or ArgumentException) { return false; }
            }
            var sent=new List<(int world,Landmark place)>
            {
                (0,new Landmark { Latitude=-Math.PI/2,Longitude=Math.PI,Name="Où est l'été",Kind=PlaceKind.View }),
                (3,new Landmark { Latitude=.123456789,Longitude=-2.4829861272,Name=new string('W',Landmark.NameLimit),Kind=PlaceKind.Home })
            };
            var bytes=CrewPlaces.Encode(sent);
            if(!Read(bytes,out var got) || got.Count!=2 || got[0].place.Name!="Où est l'été" || got[1].world!=3 ||
                got[1].place.Kind!=PlaceKind.Home || Math.Abs(got[1].place.Longitude-sent[1].place.Longitude)*OceanWorld.Radius>.01 ||
                got[0].place.Longitude>Math.PI) throw new InvalidOperationException("Shared places changed on the wire");
            // Every single damaged byte either still gives valid places or is refused.
            for(int i=0;i<bytes.Length;i++)
            for(int bit=0;bit<8;bit++)
            {
                var damaged=(byte[])bytes.Clone();
                damaged[i]^=(byte)(1<<bit);
                if(Read(damaged,out var odd) && odd.Any(p=>!Landmark.ValidName(p.place.Name) ||
                    !StarMap.ValidSurfacePin(p.world,p.place.Latitude,p.place.Longitude)))
                    throw new InvalidOperationException("A damaged place was accepted");
            }
            foreach(string name in new[]{""," Home","Home\n","a\u202eb","<size=99>x","\u3164",new string('a',Landmark.NameLimit+1),"..."})
            {
                sent[0]=(0,new Landmark { Name=name });
                if(Read(CrewPlaces.Encode(sent),out _)) throw new InvalidOperationException("Unsafe place name accepted: "+name);
            }
            sent.Clear();
            for(int i=0;i<=StarMap.ShareLimit;i++) sent.Add((0,new Landmark { Latitude=.01*i,Name="Place "+i }));
            if(Read(CrewPlaces.Encode(sent),out _)) throw new InvalidOperationException("Too many shared places accepted");
            Debug.Log($"CREW PASS place names and coordinates, {bytes.Length} bytes for two");
        }

        IEnumerator SharedPlaces()
        {
            var map=game.Map;
            var places=crew.Get<CrewPlaces>();
            string mine=IsHost?"Host camp":"Guest camp", theirs=IsHost?"Guest camp":"Host camp";
            map.ClearSurfacePins();
            map.AddPlace(2,.2,.3,"Private "+mine,PlaceKind.Home);
            int open=map.AddPlace(0,IsHost?.01:.02,.5,mine,PlaceKind.Camp);
            Verify(map.Share(0,open,true),"share one of two places");
            yield return Wait("the other pilot's shared place arrives with its owner",()=>
                places.On(0).Any(p=>p.place.Name==theirs && p.owner==(IsHost?Visitor:Captain) && p.place.Kind==PlaceKind.Camp));
            Verify(!places.On(2).Any(),"a private place stays on its own machine");
            yield return Sync("place-received");
            yield return Tap(Key.M);
            Verify(map.Open,"the map opens in a crew flight");
            IEnumerator Edit(string name)
            {
                // Homes stand above the places in the list.
                for(int row=0;row<3+Land.Sites.Count && !(map.Naming && map.Draft==name);row++)
                {
                    if(map.Naming) yield return Tap(Key.Escape);
                    var at=new MouseState { position=map.RowPixels(row).center };
                    InputSystem.QueueStateEvent(Mouse.current,at.WithButton(MouseButton.Right));
                    InputSystem.Update();
                    yield return null;
                    InputSystem.QueueStateEvent(Mouse.current,at.WithButton(MouseButton.Right,false));
                    InputSystem.Update();
                    yield return null;
                }
                Verify(map.Naming && map.Draft==name,"right-click a crew mate's place");
            }
            yield return Edit(theirs);
            yield return Tap(Key.Escape);
            Verify(!map.Naming && map.SurfacePinCount(0)==1,"looking at it and leaving keeps nothing");
            yield return Edit(theirs);
            yield return Tap(Key.Enter);
            Verify(map.SurfacePinCount(0)==2 && map.Place(0,1).Name==theirs && !map.Place(0,1).Shared,"Enter keeps a private copy");
            map.Close();
            // Only the host has a saved flight. Discard and Enter can both write it
            // synchronously. Give those local edits their own budget before unsharing.
            yield return Sync("place-shared",60);
            map.Share(0,open,false);
            yield return Wait("a place taken back disappears",()=>!places.On(0).Any());
            yield return Sync("place-private");
            map.ClearSurfacePins();
        }
    }
}
