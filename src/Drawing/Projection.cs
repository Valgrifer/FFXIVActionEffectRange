using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;

namespace ActionEffectRange.Drawing
{
    internal unsafe static class Projection
    {
        // Camera and screen of the current frame, read once per frame
        //  (shapes project many points)
        private static Matrix4x4 viewProjection;
        private static Vector2 windowPos;
        private static float width, height;
        private static bool valid;

        // Called once per frame before drawing
        public static void BeginFrame()
        {
            var control = Control.Instance();
            var device = Device.Instance();
            valid = control != null && device != null;
            if (!valid) return;
            viewProjection = control->ViewProjectionMatrix;
            windowPos = ImGuiHelpers.MainViewport.Pos;
            width = device->Width;
            height = device->Height;
        }

        public static bool WorldToScreen(Vector3 worldPos, out Vector2 screenPos)
            => WorldToScreen(worldPos, out screenPos, out _);

        // Same as Dalamud's IGameGui.WorldToScreen, but also returns the raw
        // clip-space coords (X, Y, W as Z) so callers can discard points behind the camera.
        internal static bool WorldToScreen(
            Vector3 worldPos, out Vector2 screenPos, out Vector3 pCoordsRaw)
        {
            if (!valid)
            {
                screenPos = default;
                pCoordsRaw = default;
                return false;
            }

            // The game uses a reversed-Z infinite projection: clip-space Z is constant,
            // the depth is in W (> 0 in front of the camera).
            var clip = Vector4.Transform(worldPos, viewProjection);
            // Callers use .Z as the depth to discard points behind the camera
            var pCoords = new Vector3(clip.X, clip.Y, clip.W);
            pCoordsRaw = pCoords;

            screenPos = new Vector2(
                pCoords.X / MathF.Abs(pCoords.Z),
                pCoords.Y / MathF.Abs(pCoords.Z));

            screenPos.X = (0.5f * width * (screenPos.X + 1f)) + windowPos.X;
            screenPos.Y = (0.5f * height * (1f - screenPos.Y)) + windowPos.Y;

            return pCoords.Z > 0
                && screenPos.X > windowPos.X && screenPos.X < windowPos.X + width
                && screenPos.Y > windowPos.Y && screenPos.Y < windowPos.Y + height;
        }
    }
}
