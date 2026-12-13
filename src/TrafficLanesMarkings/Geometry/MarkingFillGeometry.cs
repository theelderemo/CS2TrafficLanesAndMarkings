using System.Collections.Generic;
using Unity.Mathematics;
using TrafficLanesMarkings.Components;

namespace TrafficLanesMarkings.Geometry
{
    /// <summary>
    /// Stripes of a line fill (<see cref="MarkingFillKind"/>): straight pieces of line clipped to
    /// an area's outline, which MarkingFillEmissionSystem paints with a line style. Angles are
    /// measured against the outline's longest edge, so a fill keeps its look when the junction
    /// is rotated. Stripe families are laid out from the outline's centroid, so a fill is
    /// symmetric and the two halves of a chevron meet on its axis.
    /// </summary>
    public static class MarkingFillGeometry
    {
        // Pulled in from the outline at both ends, so the paint does not overhang the edge.
        private const float kInsetM = 0.1f;
        // Shorter pieces are dropped.
        private const float kMinStripeM = 0.25f;
        private const float kMinAngleDeg = 10f;
        private const float kMaxAngleDeg = 170f;

        public static void Build(List<float3> ring, MarkingFillKind kind, float angleDeg, float spacingM, List<(float3 a, float3 b)> into)
        {
            into.Clear();
            if (ring == null || ring.Count < 3) return;
            float spacing = math.clamp(spacingM, MarkingArea.kMinFillSpacingM, MarkingArea.kMaxFillSpacingM);
            float angle = math.radians(math.clamp(angleDeg, kMinAngleDeg, kMaxAngleDeg));

            float2 u = LongestEdgeDirection(ring);
            float2 v = new float2(-u.y, u.x);
            float3 c3 = PolygonUtils.CentroidXZ(ring);
            float2 centroid = c3.xz;

            switch (kind)
            {
                case MarkingFillKind.Stripes:
                    Family(ring, Rotate(u, angle), centroid, spacing, default, false, into);
                    break;
                case MarkingFillKind.Grid:
                    Family(ring, Rotate(u, angle), centroid, spacing, default, false, into);
                    Family(ring, Rotate(u, angle + math.PI * 0.5f), centroid, spacing, default, false, into);
                    break;
                case MarkingFillKind.Chevron:
                    // +angle on the left of the axis (centroid along u), -angle on the right.
                    Family(ring, Rotate(u, angle), centroid, spacing, v, true, into);
                    Family(ring, Rotate(u, -angle), centroid, spacing, -v, true, into);
                    break;
            }
        }

        private static float2 Rotate(float2 d, float a)
        {
            math.sincos(a, out float s, out float c);
            return new float2(d.x * c - d.y * s, d.x * s + d.y * c);
        }

        private static float2 LongestEdgeDirection(List<float3> ring)
        {
            float best = -1f;
            float2 dir = new float2(1f, 0f);
            for (int i = 0; i < ring.Count; i++)
            {
                float2 e = ring[(i + 1) % ring.Count].xz - ring[i].xz;
                float l = math.lengthsq(e);
                if (l > best) { best = l; dir = e; }
            }
            return math.normalizesafe(dir, new float2(1f, 0f));
        }

        /// <summary>Parallel lines along <paramref name="d"/>, <paramref name="spacing"/> apart,
        /// one through the centroid, clipped to the ring by the even-odd rule. With
        /// <paramref name="halfPlane"/> only the part on the <paramref name="side"/> of the axis
        /// through the centroid is kept.</summary>
        private static void Family(List<float3> ring, float2 d, float2 centroid, float spacing, float2 side, bool halfPlane, List<(float3, float3)> into)
        {
            float2 n = new float2(-d.y, d.x);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < ring.Count; i++)
            {
                float p = math.dot(ring[i].xz, n);
                min = math.min(min, p);
                max = math.max(max, p);
            }
            float cc = math.dot(centroid, n);
            int kMin = (int)math.ceil((min - cc) / spacing);
            int kMax = (int)math.floor((max - cc) / spacing);
            var hits = new List<(float s, float3 p)>(8);
            for (int k = kMin; k <= kMax; k++)
            {
                float c = cc + k * spacing;
                hits.Clear();
                for (int i = 0; i < ring.Count; i++)
                {
                    float3 a = ring[i];
                    float3 b = ring[(i + 1) % ring.Count];
                    float fa = math.dot(a.xz, n) - c;
                    float fb = math.dot(b.xz, n) - c;
                    if ((fa > 0f) == (fb > 0f)) continue;
                    float t = fa / (fa - fb);
                    float3 p = math.lerp(a, b, t);
                    hits.Add((math.dot(p.xz, d), p));
                }
                hits.Sort((x, y) => x.s.CompareTo(y.s));
                for (int h = 0; h + 1 < hits.Count; h += 2)
                {
                    float3 p0 = hits[h].p, p1 = hits[h + 1].p;
                    if (halfPlane && !ClipToSide(ref p0, ref p1, centroid, side)) continue;
                    float len = math.distance(p0.xz, p1.xz);
                    if (len < kMinStripeM + 2f * kInsetM) continue;
                    float3 dir = (p1 - p0) / len;
                    into.Add((p0 + dir * kInsetM, p1 - dir * kInsetM));
                }
            }
        }

        /// <summary>Clips the segment to the half-plane dot(p - origin, side) >= 0. False when
        /// nothing is left.</summary>
        private static bool ClipToSide(ref float3 p0, ref float3 p1, float2 origin, float2 side)
        {
            float f0 = math.dot(p0.xz - origin, side);
            float f1 = math.dot(p1.xz - origin, side);
            if (f0 < 0f && f1 < 0f) return false;
            if (f0 >= 0f && f1 >= 0f) return true;
            float t = f0 / (f0 - f1);
            float3 m = math.lerp(p0, p1, t);
            if (f0 < 0f) p0 = m; else p1 = m;
            return true;
        }
    }
}
