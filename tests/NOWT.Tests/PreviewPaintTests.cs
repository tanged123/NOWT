using System;
using System.Linq;
using Xunit;

namespace NOWT.Tests
{
    public class PreviewPaintTests
    {
        [Fact]
        public void The_games_lit_shader_gives_its_base_map()
        {
            string[] lit = { "_MainTex", "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_DetailAlbedoMap", "_EmissionMap", "_OcclusionMap", "_ParallaxMap", "_SpecGlossMap", "unity_Lightmaps" };
            Assert.Equal(new[] { "_BaseMap", "_MainTex" }, PreviewPaint.PaintTextures(lit));
        }

        [Fact]
        public void The_aircraft_skin_gives_its_paint_and_never_the_shade_or_damage_picture()
        {
            string[] skin = { "_Livery", "_Basecolor", "_BasecolorDmg", "_Normal", "_NormalDmg", "_Metallic", "_AO", "unity_Lightmaps", "unity_LightmapsInd", "unity_ShadowMasks" };
            Assert.Equal(new[] { "_Livery", "_Basecolor" }, PreviewPaint.PaintTextures(skin));
        }

        [Fact]
        public void An_unknown_name_is_tried_last()
        {
            Assert.Equal(new[] { "_MainTex", "_Hull" }, PreviewPaint.PaintTextures(new[] { "_Hull", "_NoiseTex", "_MainTex" }));
        }

        [Fact]
        public void Light_shows_the_shape_and_keeps_every_side_readable()
        {
            float top = PreviewPaint.Light(0f, 1f, 0f), side = PreviewPaint.Light(-1f, 0f, 0f), belly = PreviewPaint.Light(0f, -1f, 0f);
            Assert.True(top > side && side > belly, $"{top} {side} {belly}");
            Assert.True(top - belly > 0.4f);
            for (int a = 0; a < 360; a += 5)
                for (int b = -90; b <= 90; b += 5)
                {
                    double yaw = a * Math.PI / 180, pitch = b * Math.PI / 180;
                    float v = PreviewPaint.Light((float)(Math.Cos(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch), (float)(Math.Sin(yaw) * Math.Cos(pitch)));
                    Assert.InRange(v, 0.13f, 1f);
                }
        }

        [Fact]
        public void Light_ignores_the_length_and_a_missing_direction_is_not_shaded()
        {
            Assert.Equal(PreviewPaint.Light(0.1f, 0.2f, 0.3f), PreviewPaint.Light(10f, 20f, 30f), 4);
            Assert.Equal(1f, PreviewPaint.Light(0f, 0f, 0f));
            Assert.Equal(1f, PreviewPaint.Light(float.NaN, 0f, 0f));
        }

        [Fact]
        public void Glass_is_dark_whatever_its_colour()
        {
            foreach (float alpha in new[] { 0f, 0.1f, 1f, 5f })
                Assert.InRange(PreviewPaint.Glass(1f, alpha), 0.05f, 0.3f);
            Assert.True(PreviewPaint.Glass(1f, 1f) > PreviewPaint.Glass(0.1f, 1f));
        }
    }
}
