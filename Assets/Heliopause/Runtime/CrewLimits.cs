using System;
using UnityEngine;

namespace Heliopause
{
    // How many may play is a property of the machine that hosts and of its
    // line. Nothing in the code counts players.
    internal static class CrewLimits
    {
        // Milliseconds of a frame the host may spend on the others.
        // The server draws nothing. Reserve 4.7 ms of a 60 Hz update for
        // work outside Tick and Exchange, including ground and engine work.
        internal const double Work=4, ServerWork=12;
        const double Hitch=1;

        // What a frame costs lately. A single slow frame says nothing about how
        // many people fit. Several friends who join at the same moment cause a
        // few, and used to find the session full. So a frame counts for at most
        // a millisecond more than usual. A real load gets there in seconds.
        internal static double Learn(double work,double spent,float dt) =>
            work+Math.Min(Hitch,spent-work)*Math.Min(1,.5*Math.Min(dt,.1));

        // Bytes a second this machine may send in all. A home network by
        // default. Someone who hosts across the internet sets their own.
        static double upload;
        internal static double Upload
        {
            get => upload>0 ? upload : upload=Mathf.Max(100,PlayerPrefs.GetFloat("Heliopause.Crew.Upload",12500))*1000d;
            set => upload=value;
        }

        // Another guest fits if everybody still gets the least that is smooth.
        internal static bool Admits(int guests,double work) => Admits(guests,work,Upload);
        internal static bool Admits(int guests,double work,double upload,bool server=false) =>
            guests*CrewBudget.Floor<=upload && work<(server?ServerWork:Work);
    }
}
