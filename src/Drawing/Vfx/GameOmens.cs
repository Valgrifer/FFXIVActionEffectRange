using Pictomancy;

namespace ActionEffectRange.Drawing.Vfx
{
    // Shapes drawn with the game's omens (same scales as Pictomancy's
    // VfxRendererExtensions), using the plain omens when that option is on
    internal static class GameOmens
    {
        private const float Height = 7;
        private const string Circle = "general_1bf";
        private const string Line = "general02f";

        private static string Name(string omen)
            => Config.GameVfxPlain ? PlainOmens.Get(omen) : omen;

        public static void AddCircle(VfxRenderer vfx, string id,
            Vector3 centre, float radius, Vector4 colour)
            => vfx.AddOmen(id, Name(Circle), centre, new(radius, Height, radius), 0, colour);

        // Rectangle from start to stop
        public static void AddLine(VfxRenderer vfx, string id,
            Vector3 start, Vector3 stop, float halfWidth, Vector4 colour)
        {
            var rotation = MathF.Atan2(stop.X - start.X, stop.Z - start.Z);
            var length = Vector2.Distance(new(stop.X, stop.Z), new(start.X, start.Z));
            vfx.AddOmen(id, Name(Line), start, new(halfWidth, Height, length), rotation, colour);
        }

        // Only some angles have an omen; rotation as in the rest of the plugin
        public static bool AddCone(VfxRenderer vfx, string id, Vector3 origin,
            float radius, float rotation, int degrees, Vector4 colour)
        {
            var omen = VfxRendererExtensions.GetOmenConeForAngle(degrees);
            if (omen == null) return false;
            vfx.AddOmen(id, Name(omen), origin, new(radius, Height, radius), rotation, colour);
            return true;
        }

        // Only some hole / radius ratios have an omen
        public static bool AddDonut(VfxRenderer vfx, string id, Vector3 centre,
            float innerRadius, float radius, Vector4 colour)
        {
            var omen = VfxRendererExtensions.GetDonutOmenForRadius(innerRadius, radius);
            if (omen == null) return false;
            vfx.AddOmen(id, Name(omen), centre, new(radius, Height, radius), 0, colour);
            return true;
        }
    }
}
