using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class FloraView
    {
        internal const int BroomSlot=9;
        FloraHoarbroom broom;
        AudioSource brush;
        AudioClip hiss;
        float fallenLeft,fallenRight,fall,drip;
        int weather;
        bool capturing;
        static readonly (float hour,float temperature,float fog)[] PanWeather={
            (3,-8,0),(4,-8,1),(8,4,0),(11,39,0)
        };

        void StartBroom()
        {
            hidden=true;
            pitch=5;
            zoom=1.15f;
            species=BroomSlot;
            stage.Show(1,species,variant,0,false,false,2,default);
            stage.Camera.gameObject.AddComponent<AudioListener>();
            AudioListener.volume=1;
            brush=gameObject.AddComponent<AudioSource>();
            // Viewer-only foley. The flight sound belongs to Sound (hp-ljv6q).
            var samples=new float[14400];
            var noise=new System.Random(74);
            float last=0;
            for(int i=0;i<samples.Length;i++)
            {
                float value=(float)noise.NextDouble()-.5f;
                samples[i]=(value-last)*Mathf.Min(1,i/300f)*Mathf.Exp(-4f*i/samples.Length);
                last=value;
            }
            hiss=AudioClip.Create("Ice on straw",samples.Length,1,32000,false);
            hiss.SetData(samples,0);
            Debug.Log("Hoarbroom: 1 dry night, 2 freezing fog, 3 thaw, 4 heat, W reverse wind, B brush, Space pause.");
        }

        void Shed()
        {
            if(broom.Ice<=0) return;
            fallenLeft=broom.Left;
            fallenRight=broom.Right;
            fall=0;
            brush.PlayOneShot(hiss,broom.Brush()*.36f);
        }

        void BroomInput(Keyboard k)
        {
            if(capturing) return;
            if(k!=null)
            {
                if(k.digit1Key.wasPressedThisFrame) weather=0;
                if(k.digit2Key.wasPressedThisFrame) weather=1;
                if(k.digit3Key.wasPressedThisFrame) weather=2;
                if(k.digit4Key.wasPressedThisFrame) weather=3;
                if(k.wKey.wasPressedThisFrame) bearing=360-bearing;
                if(k.spaceKey.wasPressedThisFrame) paused=!paused;
                if(!paused && k.bKey.wasPressedThisFrame) Shed();
            }
            if(paused) return;
            float dt=Mathf.Min(.05f,Time.unscaledDeltaTime);
            var (hour,temp,fog)=PanWeather[weather];
            float ice=broom.Ice, leaves=broom.Leaves;
            bool falling=fallenLeft+fallenRight>0;
            if(falling && (fall+=dt)>.72f) fallenLeft=fallenRight=0;
            drip+=dt;
            broom.Advance(dt*(temp<0?1:.35f),hour,temp,falling?0:fog,bearing==90?speed:-speed);
            if(falling || ice!=broom.Ice || leaves!=broom.Leaves)
                stage.Weather(broom,fallenLeft,fallenRight,fall,temp>0?drip:-1);
        }

        IEnumerable CheckHoarbroom(string folder)
        {
            capturing=paused=true;
            void Require(bool ok,string step)
            {
                if(!ok) throw new InvalidOperationException("Hoarbroom "+step);
            }
            var test=new FloraHoarbroom();
            test.Advance(4,3,-8,1,0);
            test.Advance(4,3,2,1,7);
            Require(test.Ice==0 && test.Brush()==0,"calm and warm fog");
            test.Advance(1,4,-8,1,-7);
            test.Advance(1,4,-8,1,7);
            Require(test.Right==.25f && test.Left==.25f,"wind reversal");
            Require(test.Brush()==.5f && test.Brush()==0,"one release");
            test.Advance(1,8,18,0,7);
            Require(test.Leaves==1,"morning");
            test.Advance(1,8,1,0,7);
            Require(test.Leaves==0,"before frost");
            test.Advance(1,14,18,0,7);
            Require(test.Leaves==0,"afternoon");
            string[] names={"dry","white","thaw","withdrawn"};
            for(int i=0;i<names.Length;i++)
            {
                var (hour,temp,fog)=PanWeather[i];
                broom.Advance(i==2?.32f:4,hour,temp,fog,speed);
                Require(i switch {
                    0=>broom.Ice==0 && broom.Leaves==0,
                    1=>broom.Left==1 && broom.Right==0 && broom.Leaves==0,
                    2=>broom.Left>0 && broom.Left<1 && broom.Leaves==1,
                    _=>broom.Ice==0 && broom.Leaves==0
                },names[i]);
                stage.Weather(broom,0,0,0,i==2?.2f:-1);
                Debug.Log($"HOARBROOM {names[i]} {stage.Height:F2} m {stage.Triangles} triangles");
                for(int j=0;j<6;j++) yield return null;
                string file=Path.Combine(folder,names[i]+".png");
                ScreenCapture.CaptureScreenshot(file);
                double start=Time.realtimeSinceStartupAsDouble;
                while(!PngComplete(file))
                {
                    if(Time.realtimeSinceStartupAsDouble-start>15) throw new TimeoutException(file);
                    yield return null;
                }
            }
        }
    }
}
