using UnityEngine;

namespace Heliopause
{
    // Cabin light. The game and launchers share these six sRGB values.
    // Both IMGUI and instrument vertices take linear light. Convert once here.
    internal static class CabinLight
    {
        internal const int HullRgb = 0x101C25;
        internal const int PorcelainRgb = 0xF5F3EB;
        internal const int RainRgb = 0xA9BEC8;
        internal const int SoundingRgb = 0x88DBDC;
        internal const int CabinRgb = 0xFFC47D;
        internal const int FlareRgb = 0xFF8269;

        internal static readonly Color Hull = Rgb(HullRgb).linear;             // instrument surface and ink on light controls
        internal static readonly Color Porcelain = Rgb(PorcelainRgb).linear;   // primary text
        internal static readonly Color Rain = Rgb(RainRgb).linear;             // secondary labels
        internal static readonly Color Sounding = Rgb(SoundingRgb).linear;     // live readings and progress
        internal static readonly Color Cabin = Rgb(CabinRgb).linear;           // action and focus
        internal static readonly Color Flare = Rgb(FlareRgb).linear;           // hazards and destructive actions

        // Keep the dark face under text, including when a control gains focus.
        internal static readonly Color Recess = Mix(0,.30f);
        internal static readonly Color Raised = Mix(RainRgb,.055f);
        internal static readonly Color Rule = Mix(RainRgb,.23f);
        internal static readonly Color Focus = Mix(CabinRgb,.12f);
        internal static readonly Color Selected = Mix(SoundingRgb,.15f);
        internal static readonly Color Danger = Mix(FlareRgb,.10f);
        internal static readonly Color Overlay = Alpha(Hull,.97f);

        internal static Color Alpha(Color color,float opacity)
        {
            color.a=opacity;
            return color;
        }

        static Color Mix(int tint,float amount) =>
            Color.Lerp(Rgb(HullRgb),Rgb(tint),amount).linear;

        static Color Rgb(int value) =>
            new Color32((byte)(value>>16),(byte)((value>>8)&255),(byte)(value&255),255);
    }
}
