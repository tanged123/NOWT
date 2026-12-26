using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// How the hangar's weapon display paints a part, free of game types so it can be tested: which of a material's
    /// textures is its paint, how light falls on a surface, and what colour glass gets.
    /// </summary>
    public static class PreviewPaint
    {
        // the paint, best first, compared without case: the game's own aircraft shader writes "_Basecolor"
        private static readonly string[] Paint = { "_BaseMap", "_MainTex", "_Livery", "_BaseColor", "_BaseColorMap", "_Albedo", "_AlbedoMap", "_Diffuse", "_DiffuseMap", "_ColorMap", "_Texture" };
        private static readonly string[] NotPaint = { "normal", "bump", "mask", "metal", "rough", "occl", "_ao", "emiss", "detail", "spec", "height", "parallax", "noise", "dmg", "damage", "leak", "lightmap" };

        /// <summary>The textures to try as the part's paint, best first: known names, then any that isn't known to be something else.</summary>
        public static List<string> PaintTextures(IEnumerable<string> shaderTextures)
        {
            var all = new List<string>(shaderTextures);
            var found = new List<string>();
            foreach (string known in Paint)
                foreach (string name in all)
                    if (string.Equals(name, known, StringComparison.OrdinalIgnoreCase)) found.Add(name);
            foreach (string name in all)
            {
                if (found.Contains(name)) continue;
                bool other = false;
                foreach (string part in NotPaint)
                    if (name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) { other = true; break; }
                if (!other) found.Add(name);
            }
            return found;
        }

        /// <summary>Paint is drawn this much brighter where Light shades it, so dark weapons don't sink into the dark display.</summary>
        public const float Exposure = 1.1f;

        // where the display's one lamp stands, seen from the model: high, a little ahead and to the side
        private const float LampX = 0.45f, LampY = 0.80f, LampZ = 0.40f;

        /// <summary>
        /// Brightness (linear, 0 to 1) of a surface facing this way on the turntable, Y up. Soft light from above plus
        /// a lamp that turns with the model, so that a part of one flat colour still shows its shape. Never dark, so
        /// that painted markings can be read all round.
        /// </summary>
        public static float Light(float x, float y, float z)
        {
            float length = (float)Math.Sqrt(x * x + y * y + z * z);
            if (length < 1e-6f || float.IsNaN(length)) return 1f; // no direction, no shade
            float lamp = (x * LampX + y * LampY + z * LampZ) / (length * (float)Math.Sqrt(LampX * LampX + LampY * LampY + LampZ * LampZ));
            float sky = 0.5f + 0.5f * y / length;
            return 0.14f + 0.30f * sky + 0.46f * Math.Max(0f, lamp);
        }

        /// <summary>One channel of a glass part's colour: dark, with a hint of its tint. Drawn solid, glass would be a white cap.</summary>
        public static float Glass(float tint, float alpha) => 0.09f + 0.16f * Clamp(tint) * Clamp(alpha);

        private static float Clamp(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
