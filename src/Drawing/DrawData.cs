using Dalamud.Bindings.ImGui;
using ActionEffectRange.Drawing.Vfx;
using Pictomancy;
using System.Collections.Generic;

namespace ActionEffectRange.Drawing
{
    public abstract class DrawData
    {
        public readonly uint RingColour;
        public readonly uint FillColour;
        public DrawStyle Style { get; set; } = DrawStyle.Global;

        public DrawData(uint ringColour, uint fillColour)
        {
            RingColour = ringColour;
            FillColour = fillColour;
        }


        private readonly DateTime createTime = DateTime.Now;
        public float ElapsedSeconds 
            => (float)(DateTime.Now - createTime).TotalSeconds;


        public abstract void Draw(ImDrawListPtr drawList);

        // Same shape drawn in world space with the Pictomancy renderer
        public abstract void DrawPct(PctDrawList drawList);

        // Same shape drawn with the game's omen VFX (in the 3D scene, so also in VR).
        // Returns false if no omen matches the shape: it is then drawn the usual way.
        public virtual bool DrawVfx(VfxRenderer vfx) => false;

        // Identifies this drawing's omens across frames
        private static uint nextVfxId;
        private readonly uint vfxId = ++nextVfxId;
        protected string VfxId(int part = 0) => $"aer{vfxId}.{part}";

        // Fill colour with Pictomancy: in the game markers mode only the shapes
        //  without a marker are drawn with it, with the fallback fill opacity
        protected uint PctFillColour
            => Config.PictomancyMode == PictomancyMode.GameMarkers
                ? (FillColour & 0x00FFFFFF)
                    | ((uint)(Math.Clamp(Config.GameVfxFallbackFillAlpha, 0, 1) * 255) << 24)
                : FillColour;

        // Omen colour: the outline colour with the fill opacity, converted to
        //  the VFX alpha scale (as Pictomancy does: about x3.2, above 1 is brighter)
        protected Vector4 VfxColour
        {
            get
            {
                var c = ImGui.ColorConvertU32ToFloat4(RingColour);
                c.W = ImGui.ColorConvertU32ToFloat4(FillColour).W;
                c.W = c.W <= .31372549f ? c.W * 3.1875f : 1 + (c.W - .31372549f) * 1.96f;
                return c;
            }
        }

        // Rectangle from the near end to the far end, of this full width
        protected bool DrawRectVfx(VfxRenderer vfx, int part, float width,
            Vector3 nearEndWorldPos, Vector3 farEndWorldPos)
        {
            GameOmens.AddLine(vfx, VfxId(part), nearEndWorldPos, farEndWorldPos, width / 2, VfxColour);
            return true;
        }


        protected static float CalcRotation(Vector3 origin, Vector3 target)
            => MathF.Atan2(target.X - origin.X, target.Z - origin.Z);

        protected static float ArcSegmentAngle 
            => 2 * MathF.PI / Config.NumSegments;


        protected static Vector3 CalcDirection(Vector3 origin, Vector3 target, 
            float rotationOffset = 0, bool ignoreY = true)
        {
            var dir = Vector3.Normalize(target - origin);
            // Further rotate by offset
            if (rotationOffset > .0001f || rotationOffset < -.0001f)
                dir = new(
                MathF.Cos(rotationOffset) * dir.X
                        - MathF.Sin(rotationOffset) * dir.Z,
                dir.Y,
                MathF.Cos(rotationOffset) * dir.Z
                        + MathF.Sin(rotationOffset) * dir.X);
            if (ignoreY) dir.Y = 0;
            return dir;
        }

        // Return the world position of the far-end of the AoE shape;
        //  for rectangular shape this is the midpoint on the farthest side
        protected static Vector3 CalcFarEndWorldPos(
            Vector3 origin, Vector3 direction, float length)
            => direction * length + origin;

        protected static (Vector3 P1, Vector3 P2, Vector3 P3, Vector3 P4)
            CalcRectCornersWorldPos(
                Vector3 nearEnd, Vector3 farEnd, Vector3 direction, float halfWidth)
            => (Vector3.Normalize(new(direction.Z, 0, -direction.X)) 
                    * halfWidth + nearEnd,
                Vector3.Normalize(new(direction.Z, 0, -direction.X)) 
                    * halfWidth + farEnd,
                Vector3.Normalize(new(-direction.Z, 0, direction.X)) 
                    * halfWidth + farEnd,
                Vector3.Normalize(new(-direction.Z, 0, direction.X)) 
                    * halfWidth + nearEnd);


        #region DrawComponent

        protected void DrawRect(ImDrawListPtr drawList, float width, 
            Vector3 nearEndWorldPos, Vector3 farEndWorldPos, Vector3 direction)
        {
#if DEBUG
            Projection.WorldToScreen(farEndWorldPos, out var pe, out var per);
            drawList.AddCircleFilled(pe, Style.Thickness * 2, RingColour);
#endif

            var w2 = width / 2;
            var (p1w, p2w, p3w, p4w) = CalcRectCornersWorldPos(
                nearEndWorldPos, farEndWorldPos, direction, w2);

            Projection.WorldToScreen(p1w, out var p1s, out var p1r);
            Projection.WorldToScreen(p2w, out var p2s, out var p2r);
            Projection.WorldToScreen(p3w, out var p3s, out var p3r);
            Projection.WorldToScreen(p4w, out var p4s, out var p4r);

            // don't draw the whole range if some of the points
            // may be projected to a weird position
            if (p1r.Z < -1 || p2r.Z < -1 || p3r.Z < -1 || p4r.Z < -1) return;

            if (Style.Filled)
                drawList.AddQuadFilled(p1s, p2s, p3s, p4s, FillColour);
            if (Style.OuterRing)
                StrokeInside(drawList, [p1s, p2s, p3s, p4s]);
        }

        protected void DrawRectPct(PctDrawList drawList, float width,
            Vector3 nearEndWorldPos, Vector3 farEndWorldPos, Vector3 direction)
        {
            var (p1, p2, p3, p4) = CalcRectCornersWorldPos(
                nearEndWorldPos, farEndWorldPos, direction, width / 2);
            if (Style.Filled)
                drawList.AddQuadFilled(p1, p2, p3, p4, PctFillColour);
            if (Style.OuterRing)
                StrokeInsidePct(drawList, [p1, p2, p3, p4]);
        }

        // Points on a horizontal arc, angles as in the rest of the plugin
        //  (0 = +Z, i.e. (sin a, cos a))
        protected static List<Vector3> ArcPoints(Vector3 centre, float radius,
            float startAngle, float endAngle, int segments, bool includeEnd)
        {
            segments = Math.Max(segments, 1);
            var points = new List<Vector3>(segments + 1);
            var step = (endAngle - startAngle) / segments;
            var count = includeEnd ? segments + 1 : segments;
            for (var i = 0; i < count; i++)
            {
                var a = startAngle + i * step;
                points.Add(new(centre.X + radius * MathF.Sin(a), centre.Y,
                    centre.Z + radius * MathF.Cos(a)));
            }
            return points;
        }

        // Pictomancy counterpart of StrokeInside: the polygon is horizontal (world
        //  XZ plane) and the outline thickness is in pixels, so each point is moved
        //  inwards by half the thickness converted to metres at that point.
        protected void StrokeInsidePct(PctDrawList drawList,
            IReadOnlyList<Vector3> polygon, bool outward = false)
        {
            var points = new List<Vector3>(polygon.Count);
            foreach (var p in polygon)
                if (points.Count == 0 || Vector3.DistanceSquared(points[^1], p) > 1e-6f)
                    points.Add(p);
            if (points.Count > 1 && Vector3.DistanceSquared(points[0], points[^1]) <= 1e-6f)
                points.RemoveAt(points.Count - 1);
            var n = points.Count;
            if (n < 2) return;

            var area = 0f;
            for (var i = 0; i < n; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % n];
                area += a.X * b.Z - b.X * a.Z;
            }
            var sign = area >= 0 ? 1f : -1f;
            if (outward) sign = -sign;
            var half = Style.Thickness / 2f;

            // Projected onto the terrain: strokes cannot be projected, so the outline
            //  is a filled band (projected like the fill) along the inside of the border
            if (Config.PictomancyDxMode() == PictomancyMode.Projection)
            {
                FillBandInsidePct(drawList, points, sign);
                return;
            }

            for (var i = 0; i < n; i++)
            {
                var cur = points[i];
                var prev = points[(i - 1 + n) % n];
                var next = points[(i + 1) % n];
                var e1 = Vector2.Normalize(new(cur.X - prev.X, cur.Z - prev.Z));
                var e2 = Vector2.Normalize(new(next.X - cur.X, next.Z - cur.Z));
                var n1 = sign * new Vector2(-e1.Y, e1.X);
                var n2 = sign * new Vector2(-e2.Y, e2.X);
                var m = n1 + n2;
                m = m.LengthSquared() < 1e-6f ? n1 : Vector2.Normalize(m);
                var miter = 1 / MathF.Max(Vector2.Dot(m, n1), .25f);
                var dir = new Vector3(m.X, 0, m.Y);
                var metres = MathF.Min(half * miter * MetresPerPixel(cur, dir), 1f);
                drawList.PathLineTo(cur + dir * metres);
            }
            drawList.PathStroke(RingColour, PctStrokeFlags.Closed, Style.Thickness);
        }

        // Band of the outline width (pixels converted to metres at the shape) between
        //  the polygon and the polygon moved inwards
        private void FillBandInsidePct(PctDrawList drawList, List<Vector3> points, float sign)
        {
            var n = points.Count;
            if (n < 3) return;
            var centre = Vector3.Zero;
            foreach (var p in points) centre += p;
            centre /= n;
            var width = OutlineWidthMetres(centre, Style.Thickness);
            if (width <= 0) return;

            var inner = new Vector3[n];
            for (var i = 0; i < n; i++)
            {
                var cur = points[i];
                var prev = points[(i - 1 + n) % n];
                var next = points[(i + 1) % n];
                var e1 = Vector2.Normalize(new(cur.X - prev.X, cur.Z - prev.Z));
                var e2 = Vector2.Normalize(new(next.X - cur.X, next.Z - cur.Z));
                var n1 = sign * new Vector2(-e1.Y, e1.X);
                var n2 = sign * new Vector2(-e2.Y, e2.X);
                var m = n1 + n2;
                m = m.LengthSquared() < 1e-6f ? n1 : Vector2.Normalize(m);
                var miter = 1 / MathF.Max(Vector2.Dot(m, n1), .25f);
                inner[i] = cur + new Vector3(m.X, 0, m.Y) * width * miter;
            }
            for (var i = 0; i < n; i++)
            {
                var j = (i + 1) % n;
                drawList.AddQuadFilled(points[i], points[j], inner[j], inner[i], RingColour);
            }
        }

        // Outline thickness in metres at a point: pixels times the size of a pixel
        //  along the less foreshortened horizontal axis
        private static float OutlineWidthMetres(Vector3 point, float pixels)
        {
            var mx = MetresPerPixel(point, Vector3.UnitX);
            var mz = MetresPerPixel(point, Vector3.UnitZ);
            var m = mx > 0 && mz > 0 ? MathF.Min(mx, mz) : MathF.Max(mx, mz);
            return MathF.Min(pixels * m, 2f);
        }

        // World length of one screen pixel at a point, along a direction
        private static float MetresPerPixel(Vector3 point, Vector3 direction)
        {
            const float step = .1f;
            Projection.WorldToScreen(point, out var s0, out var r0);
            Projection.WorldToScreen(point + direction * step, out var s1, out var r1);
            if (r0.Z <= 0 || r1.Z <= 0) return 0;
            var pixels = Vector2.Distance(s0, s1);
            return pixels < 1e-3f ? 0 : step / pixels;
        }

        // Stroke a closed polygon (screen space) with the outline lying entirely
        //  inside the shape, so that its outer edge is the border of the area.
        // With outward, the outline lies outside the polygon instead
        //  (e.g. the hole of a donut).
        protected void StrokeInside(ImDrawListPtr drawList,
            IReadOnlyList<Vector2> polygon, bool outward = false)
        {
            // Drop invalid and duplicate points
            var points = new List<Vector2>(polygon.Count);
            foreach (var p in polygon)
                if (!float.IsNaN(p.X) && !float.IsNaN(p.Y)
                    && (points.Count == 0 || Vector2.DistanceSquared(points[^1], p) > .0001f))
                    points.Add(p);
            if (points.Count > 1 && Vector2.DistanceSquared(points[0], points[^1]) <= .0001f)
                points.RemoveAt(points.Count - 1);
            var n = points.Count;
            if (n < 2) return;

            var area = 0f;
            for (var i = 0; i < n; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % n];
                area += a.X * b.Y - b.X * a.Y;
            }
            // Interior is on the left of the edges (-dy, dx) when area > 0
            var sign = area >= 0 ? 1f : -1f;
            if (outward) sign = -sign;
            var half = Style.Thickness / 2f;

            for (var i = 0; i < n; i++)
            {
                var prev = points[(i - 1 + n) % n];
                var cur = points[i];
                var next = points[(i + 1) % n];
                var e1 = Vector2.Normalize(cur - prev);
                var e2 = Vector2.Normalize(next - cur);
                var n1 = sign * new Vector2(-e1.Y, e1.X);
                var n2 = sign * new Vector2(-e2.Y, e2.X);
                var m = n1 + n2;
                m = m.LengthSquared() < 1e-6f ? n1 : Vector2.Normalize(m);
                // Miter offset, limited at very sharp corners
                var dist = half / MathF.Max(Vector2.Dot(m, n1), .25f);
                drawList.PathLineTo(cur + m * dist);
            }
            drawList.PathStroke(RingColour, ImDrawFlags.Closed, Style.Thickness);
        }

        #endregion
    }
}
