using System;

namespace KanjiBrush
{
    // Pure dynamics shared by desktop input, XR contact, and verification.
    public static class ShodoDynamics
    {
        public static float Pressure(float current, float target, float seconds, float rate)
        {
            float step = Math.Max(0, Math.Min(seconds, .1f)) * rate;
            return current < target ? Math.Min(target, current + step) : Math.Max(target, current - step);
        }

        public static float Radius(float brushSize, float pressure)
        {
            double p = Math.Max(0, Math.Min(1, pressure));
            return .45f + brushSize * 1.45f * (float)Math.Pow(p, .8);
        }

        // An asymmetric pointed tuft, with flatter shoulders when compressed.
        public static float Footprint(float along, float across, float pressure)
        {
            float q = Math.Max(0, Math.Min(1, pressure));
            float shifted = across + along * (.16f + .12f * q);
            float diamond = Math.Abs(along) + Math.Abs(shifted);
            float rounded = along * along + shifted * shifted;
            return diamond + (rounded - diamond) * (.2f + .4f * q);
        }
    }
}
