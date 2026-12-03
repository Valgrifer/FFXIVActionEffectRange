using ActionEffectRange.Drawing.Vfx;
using Pictomancy;
using System.Collections.Generic;

namespace ActionEffectRange.Drawing
{
    // Optional renderers using the Pictomancy library (Config.UsePictomancy):
    // its DirectX renderer, plus its game VFX renderer in the game markers mode
    // (shapes without a matching marker are drawn with the DirectX renderer).
    // Started, restarted and stopped when the options change; if it fails to start
    // or to draw, it is turned off until an option is toggled again and the
    // default ImGui renderer is used instead.
    internal static class PictomancyRenderer
    {
        private static PctContext? context;
        private static bool failed;
        // Renderers enabled in the running context
        private static bool dxEnabled;
        private static bool vfxEnabled;
        // Options seen at the previous update
        private static bool lastWantDx;
        private static bool lastWantVfx;

        public static bool IsActive => context != null && dxEnabled;
        public static bool IsVfxActive => context != null && vfxEnabled;

        // Called every frame before drawing
        public static void Update()
        {
            var wantDx = Config.UsePictomancy;
            var wantVfx = Config.UsePictomancy
                && Config.PictomancyMode == PictomancyMode.GameMarkers;
            // An option changed: retry after a failure, restart with the new renderers
            if (wantDx != lastWantDx || wantVfx != lastWantVfx)
            {
                lastWantDx = wantDx;
                lastWantVfx = wantVfx;
                failed = false;
                if (context != null) Shutdown();
            }
            if (context == null && !failed && (wantDx || wantVfx))
                Initialize(wantDx, wantVfx);
        }

        private static void Initialize(bool dx, bool vfx)
        {
            try
            {
                // Buffers sized for this plugin (a few shapes at a time)
                context = PctService.Initialize(PluginInterface, new PctOptions
                {
                    EnableDxRenderer = dx,
                    EnableVfxRenderer = vfx,
                    MaxFans = 256,
                    // Projected outlines are bands of quads (2 triangles per segment)
                    MaxTriangleVertices = 8192 * 3,
                    MaxStrokeSegments = 64 * 1024,
                    MaxClipZones = 64,
                    MaxSpheres = 16,
                    MaxImages = 16,
                    MaxSprites = 16,
                });
                dxEnabled = dx;
                vfxEnabled = vfx;
                if (vfx)
                {
                    // Plain omens are local files the game is made to load
                    OmenFileRedirect.Enable();
                    Framework.Update += EffectRangeDrawing.OnFrameworkUpdate;
                }
                PluginLog.Information($"Pictomancy renderer started (DirectX: {dx}, game VFX: {vfx})");
            }
            catch (Exception e)
            {
                Fail("start", e);
            }
        }

        // Draws the shapes that have a matching game omen and removes them from
        //  the list (the others are drawn the usual way).
        // Omens must be added every frame (by a stable id) or they are removed.
        public static void DrawVfx(List<DrawData> drawData)
        {
            var vfx = context != null && vfxEnabled ? PctService.VfxRenderer : null;
            if (vfx == null) return;
            try
            {
                var kept = 0;
                for (var i = 0; i < drawData.Count; i++)
                    if (!drawData[i].DrawVfx(vfx)) drawData[kept++] = drawData[i];
                drawData.RemoveRange(kept, drawData.Count - kept);
            }
            catch (Exception e)
            {
                Fail("draw game VFX", e);
            }
        }

        // Returns false if Pictomancy could not draw (the caller then uses ImGui)
        public static bool TryDraw(IEnumerable<DrawData> drawData)
        {
            if (!IsActive) return false;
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
            var p = Config.PictomancyDxMode() == PictomancyMode.Overlay && Config.PictomancyOcclusion
                ? new PctDxParams
                {
                    OccludedAlpha = Math.Clamp(Config.PictomancyOccludedAlpha, 0, 1),
                    OcclusionTolerance = MathF.Max(0, Config.PictomancyOcclusionTolerance),
                }
                : new PctDxParams();
            // Projection: fills (not outlines) are projected onto the scene geometry
            //  within this height above/below the shape, skipping character pixels
            if (Config.PictomancyDxMode() == PictomancyMode.Projection)
                p = p with { ProjectionHeight = MathF.Max(.1f, Config.PictomancyProjectionHeight) };
            return p;
        }

        private static void Fail(string stage, Exception e)
        {
            failed = true;
            PluginLog.Error($"Pictomancy failed to {stage}, using the default renderer " +
                $"until a Pictomancy option is turned on again: {e}");
            Shutdown();
        }

        public static void Shutdown()
        {
            var ctx = context;
            context = null;
            Framework.Update -= EffectRangeDrawing.OnFrameworkUpdate;
            dxEnabled = vfxEnabled = false;
            if (ctx == null) return;
            try
            {
                ctx.Dispose();
                OmenFileRedirect.Disable();
                PluginLog.Information("Pictomancy renderer stopped");
            }
            catch (Exception e)
            {
                PluginLog.Error($"Error while stopping Pictomancy: {e}");
            }
        }
    }
}
