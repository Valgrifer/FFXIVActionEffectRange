using ActionEffectRange.Actions.EffectRange;
using Dalamud.Bindings.ImGui;
using System.Collections.Generic;
using System.Numerics;

namespace ActionEffectRange.Drawing.Workers
{
    public interface IDrawWorker
    {
        public DrawTrigger Trigger { get; }

        public void RefreshConfig();
        public void Clear();
        public void Reset();
        public void QueueDrawing(uint sequence, EffectRangeData effectRangeData,
            Vector3 originPos, Vector3 targetPos, float rotation);
        public void CleanupOld();
        public bool HasDataToDraw();
        // Adds the drawings to show this frame
        public void CollectVisible(List<DrawData> visible);
    }
}
