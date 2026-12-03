using Pictomancy;
using System.Collections.Generic;

namespace ActionEffectRange.Drawing
{
    // Optional DirectX renderer using the Pictomancy library (Config.UsePictomancy).
    // Started and stopped when the option changes; if it fails to start or to draw,
    // it is turned off until the option is toggled again and the default ImGui
    // renderer is used instead.
    internal static class PictomancyRenderer
    {
        private static PctContext? context;
        private static bool failed;

        public static bool IsActive => context != null;

        // Called every frame before drawing
        public static void Update()
        {
            if (!Config.UsePictomancy)
            {
                failed = false;
                if (context != null) Shutdown();
                return;
            }
            if (context == null && !failed) Initialize();
        }

        private static void Initialize()
        {
            try
            {
                // Buffers sized for this plugin (a few shapes at a time), VFX unused
                context = PctService.Initialize(PluginInterface, new PctOptions
                {
                    EnableVfxRenderer = false,
                    MaxFans = 256,
                    // Projected outlines are bands of quads (2 triangles per segment)
                    MaxTriangleVertices = 8192 * 3,
                    MaxStrokeSegments = 64 * 1024,
                    MaxClipZones = 64,
                    MaxSpheres = 16,
                    MaxImages = 16,
                    MaxSprites = 16,
                });
                PluginLog.Information("Pictomancy renderer started");
            }
            catch (Exception e)
            {
                Fail("start", e);
            }
        }

        // Returns false if Pictomancy could not draw (the caller then uses ImGui)
        public static bool TryDraw(IEnumerable<DrawData> drawData)
        {
            if (context == null) return false;
            try
            {
                using var drawList = PctService.Draw(hints: new PctDrawHints
                {
                    // Forced (as Avarice does): Pictomancy's Default disables the mask
                    //  when 3D resolution scaling is on, as it may not line up then
                    UIMask = Config.PictomancyHideUnderUi
                        ? UIMask.BackbufferAlpha : UIMask.None,
                    MaxAlpha = (byte)Math.Clamp(Config.PictomancyMaxAlpha, 0, 255),
                    // Occlusion by the scene depth (characters, scenery); by default
                    //  (OccludedAlpha = 1) shapes are drawn over everything
                    DefaultParams = DrawParams(),
                });
                // null: nothing should be drawn now (cutscene, screen fade...)
                if (drawList == null) return true;
                foreach (var data in drawData)
                    data.DrawPct(drawList);
                return true;
            }
            catch (Exception e)
            {
                Fail("draw", e);
                return false;
            }
        }

        private static PctDxParams DrawParams()
        {
            var p = Config.PictomancyOcclusion
                ? new PctDxParams
                {
                    OccludedAlpha = Math.Clamp(Config.PictomancyOccludedAlpha, 0, 1),
                    OcclusionTolerance = MathF.Max(0, Config.PictomancyOcclusionTolerance),
                }
                : new PctDxParams();
            // Projection: fills (not outlines) are projected onto the scene geometry
            //  within this height above/below the shape, skipping character pixels
            if (Config.PictomancyProjection)
                p = p with { ProjectionHeight = MathF.Max(.1f, Config.PictomancyProjectionHeight) };
            return p;
        }

        private static void Fail(string stage, Exception e)
        {
            failed = true;
            PluginLog.Error($"Pictomancy failed to {stage}, using the default renderer " +
                $"until \"Use Pictomancy library\" is turned on again: {e}");
            Shutdown();
        }

        public static void Shutdown()
        {
            var ctx = context;
            context = null;
            if (ctx == null) return;
            try
            {
                ctx.Dispose();
                PluginLog.Information("Pictomancy renderer stopped");
            }
            catch (Exception e)
            {
                PluginLog.Error($"Error while stopping Pictomancy: {e}");
            }
        }
    }
}
