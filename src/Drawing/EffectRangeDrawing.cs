using ActionEffectRange.Actions;
using ActionEffectRange.Actions.EffectRange;
using ActionEffectRange.Actions.Enums;
using ActionEffectRange.Drawing.Types;
using ActionEffectRange.Drawing.Workers;
using Dalamud.Interface.Utility;
using Dalamud.Bindings.ImGui;
using System.Collections.Generic;

namespace ActionEffectRange.Drawing
{
    public static class EffectRangeDrawing
    {
        private static readonly List<IDrawWorker> workers = new();
        // Drawings of the current frame (reused)
        private static readonly List<DrawData> visible = new();
        // Drawings of the current game tick, for the game omens (reused)
        private static readonly List<DrawData> vfxVisible = new();


        static EffectRangeDrawing()
        {
            workers.Add(new DrawWorker());
            workers.Add(new CastingDrawWorker());
        }

        public static void RefreshConfig()
            => workers.ForEach(worker => worker.RefreshConfig());

        private static void Clear()
            => workers.ForEach(worker => worker.Clear());

        public static void Reset()
            => workers.ForEach(worker => worker.Reset());

        // Game omens are also added on each game tick: Pictomancy removes those not
        //  added since its previous tick, and some plugins run several ticks per
        //  drawn frame (e.g. FfxivVR, once per eye), which removed them every frame.
        // Adding an omen twice in a tick is ignored, so OnTick may add them again.
        // Subscribed only while the game VFX renderer runs (PictomancyRenderer).
        public static void OnFrameworkUpdate(Dalamud.Plugin.Services.IFramework _)
        {
            if (!Config.Enabled || !IsPlayerLoaded || !HasDataToDraw()) return;
            vfxVisible.Clear();
            foreach (var worker in workers) worker.CollectVisible(vfxVisible);
            PictomancyRenderer.DrawVfx(vfxVisible);
        }

        public static void OnTick()
        {
            Config.SaveIfRequested();
            PictomancyRenderer.Update();

            if (!Config.Enabled) return;

            if (!IsPlayerLoaded)
            {
                Clear();
                return;
            }

            foreach (var worker in workers) worker.CleanupOld();

            if (!HasDataToDraw()) return;

            visible.Clear();
            foreach (var worker in workers) worker.CollectVisible(visible);
            // Game omens first; shapes without a matching omen are drawn below
            if (PictomancyRenderer.IsVfxActive)
                PictomancyRenderer.DrawVfx(visible);
            if (visible.Count == 0) return;
            Projection.BeginFrame();

            // Pictomancy draws only when there is something to draw
            if (PictomancyRenderer.IsActive && PictomancyRenderer.TryDraw(visible))
                return;

            ImGui.SetNextWindowSize(ImGui.GetMainViewport().Size);
            ImGuiHelpers.ForceNextWindowMainViewport();
            ImGuiHelpers.SetNextWindowPosRelativeMainViewport(Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            ImGui.Begin("EffectRangeOverlay", 
                ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoBringToFrontOnFocus
                | ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoDocking 
                | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoInputs);
            try
            {
                // Unset the AntiAliasedFill flag so
                // compound shapes won't have ugly lines when filled
                ImGui.GetWindowDrawList().Flags &= ~ImDrawListFlags.AntiAliasedFill;

                var drawList = ImGui.GetWindowDrawList();
                foreach (var data in visible)
                    data.Draw(drawList);
            }
            catch (Exception e)
            {
                PluginLog.Error($"{e}");
            }
            finally
            {
                ImGui.End();
                ImGui.PopStyleVar();
            }
        }

        public static void AddEffectRangeToDraw(uint sequence,
            DrawTrigger trigger, EffectRangeData effectRangeData,
            Vector3 originPos, Vector3 targetPos, float rotation)
            => workers.ForEach(worker => 
            { 
                if (worker.Trigger == trigger) 
                    worker.QueueDrawing(sequence, effectRangeData, 
                        originPos, targetPos, rotation);
            });
        
        // Remove the casting drawing of this cast (its effect was received)
        public static void OnCastValidated(uint sequence)
        {
            foreach (var worker in workers)
                if (worker is CastingDrawWorker castingWorker)
                    castingWorker.OnCastValidated(sequence);
        }

        // Draw an action's effect range as if the local player had just used it
        //  on themselves (centred on / facing from the player)
        public static bool DrawTest(uint actionId)
        {
            var player = ObjectTable.LocalPlayer;
            if (!IsPlayerLoaded || player == null) return false;
            var erdata = EffectRangeDataManager.NewData(actionId);
            if (erdata == null) return false;
            erdata = EffectRangeDataManager.CustomiseEffectRangeData(erdata);
            foreach (var worker in workers)
                if (worker is DrawWorker drawWorker)
                    drawWorker.QueueTestDrawing(erdata,
                        player.Position, player.Position, player.Rotation);
            return true;
        }

        // Draw a sample circle around the local player with the global style and
        //  the default beneficial or harmful colour
        public static bool DrawColourTest(bool beneficial)
        {
            var player = ObjectTable.LocalPlayer;
            if (!IsPlayerLoaded || player == null) return false;
            var erdata = EffectRangeData.Create(0, 0, false,
                beneficial ? ActionHarmfulness.Beneficial : ActionHarmfulness.Harmful,
                0, 8, 0, (byte)ActionAoEType.Circle);
            foreach (var worker in workers)
                if (worker is DrawWorker drawWorker)
                    drawWorker.QueueTestDrawing(erdata,
                        player.Position, player.Position, player.Rotation);
            return true;
        }

        public static DrawData? GenerateDrawData(
            EffectRangeData effectRangeData, uint ringCol, uint fillCol,
            Vector3 originPos, Vector3 targetPos, float rotation, DrawStyle style)
        {
            var drawData = GenerateDrawData(effectRangeData, ringCol, fillCol,
                originPos, targetPos, rotation);
            if (drawData != null) drawData.Style = style;
            return drawData;
        }

        private static DrawData? GenerateDrawData(
            EffectRangeData effectRangeData, uint ringCol, uint fillCol,
            Vector3 originPos, Vector3 targetPos, float rotation)
        {
            switch (effectRangeData)
            {
                case CircleAoEEffectRangeData circleData:
                    return new CircleAoEDrawData(
                        targetPos, circleData.EffectRange, circleData.XAxisModifier,
                        ringCol, fillCol);
                case ConeAoEEffectRangeData coneData:
                    return originPos == targetPos 
                        ? new FacingDirectedConeAoEDrawData(originPos,
                            rotation + coneData.RotationOffset,
                            coneData.EffectRange, coneData.XAxisModifier,
                            coneData.CentralAngleCycles, ringCol, fillCol) 
                        : new TargetDirectedConeAoEDrawData(originPos, targetPos,
                            coneData.EffectRange, coneData.XAxisModifier,
                            coneData.CentralAngleCycles, coneData.RotationOffset,
                            ringCol, fillCol);
                case LineAoEEffectRangeData lineData:
                    return originPos == targetPos
                        ? new FacingDirectedLineAoEDrawData(
                            originPos, rotation, lineData.EffectRange,
                            lineData.XAxisModifier, lineData.RotationOffset, 
                            ringCol, fillCol)
                        : new TargetDirectedLineAoEDrawData(
                            originPos, targetPos, lineData.EffectRange,
                            lineData.XAxisModifier, lineData.RotationOffset, 
                            ringCol, fillCol);
                case BidirectedLineAoEEffectRangeData biDirLineData:
                    return new BidirectedLineAoEDrawData(
                        originPos, rotation, biDirLineData.EffectRange,
                        biDirLineData.XAxisModifier, biDirLineData.RotationOffset,
                        ringCol, fillCol);
                case DashAoEEffectRangeData dashData:
                    return new DashAoEDrawData(
                        originPos, targetPos, dashData.EffectRange,
                        dashData.XAxisModifier, ringCol, fillCol);
                case DonutAoEEffectRangeData donutData:
                    return new DonutAoEDrawData(
                        targetPos, donutData.EffectRange,
                        donutData.XAxisModifier, donutData.InnerRadius,
                        ringCol, fillCol);
                case CrossAoEEffectRangeData crossData:
                    return new CrossAoEDrawData(
                        originPos, targetPos, crossData.EffectRange,
                        crossData.XAxisModifier, crossData.RotationOffset, 
                        ringCol, fillCol);
                default:
                    LogUserDebug(
                        $"---No DrawData created for Action#{effectRangeData.ActionId}: " +
                        $"created {effectRangeData.GetType().Name} from unknown AoE type");
                    return null;
            };
        }

        private static bool HasDataToDraw()
        {
            foreach (var worker in workers)
                if (worker.HasDataToDraw()) return true;
            return false;
        }
    }
}
