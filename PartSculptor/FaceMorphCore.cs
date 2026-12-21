// Pure C# version of the deformation arithmetic, shared with the executable
// offline RegressionRunner (no Unity or KSP assembly needed).
using System;
using System.Collections.Generic;
namespace PartSculptor
{
    internal struct MorphPoint
    {
        internal double X, Y, Z;
        internal MorphPoint(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }
    // Local angular orientation of a morphed end face, measured relative to
    // an un-tilted X/Z plane. X and Z are signed component inclinations;
    // Total is the unsigned angular deviation of the face normal from Y.
    internal struct FaceTiltAngles
    {
        internal double X, Z, Total;
        internal FaceTiltAngles(double x, double z, double total)
        {
            X = x;
            Z = z;
            Total = total;
        }
    }
    internal static class FaceMorphCore
    {
        // TiltX/TiltZ are local Y displacement per *native* X/Z unit, NOT
        // angles. The deformed end-plane tangents are (width, tiltX, 0)
        // and (0, tiltZ, depth). Include the current X/Y/Z stretch to
        // report the actual angle of the scaled face, rather than atan(tilt)
        // (which is incorrect when a face is resized or an axis stretched).
        // Rigid rotation of the whole part is intentionally excluded.
        internal static FaceTiltAngles GetTiltDegrees(double width, double depth,
            double tiltX, double tiltZ, double scaleX, double scaleY, double scaleZ)
        {
            double xSpan = width * scaleX;
            double zSpan = depth * scaleZ;
            if (Math.Abs(xSpan) < 1e-12d || Math.Abs(zSpan) < 1e-12d)
            {
                return new FaceTiltAngles(0d, 0d, 0d);
            }

            double slopeX = tiltX * scaleY / xSpan;
            double slopeZ = tiltZ * scaleY / zSpan;
            const double radToDeg = 180d / Math.PI;
            return new FaceTiltAngles(
                Math.Atan(slopeX) * radToDeg,
                Math.Atan(slopeZ) * radToDeg,
                Math.Atan(Math.Sqrt(slopeX * slopeX + slopeZ * slopeZ)) * radToDeg);
        }

        // Inverse of GetTiltDegrees: an absolute face angle sets the local
        // slope, not the rigid rotation of the Part. Preserve resized face
        // dimensions and independent X/Y/Z scaling. Reject impossible limits
        // rather than silently clamp to a different degree value.
        internal static bool TryTiltFromDegrees(double width, double depth,
            double scaleX, double scaleY, double scaleZ,
            double degreesX, double degreesZ, double maxFaceTilt,
            out double tiltX, out double tiltZ)
        {
            tiltX = tiltZ = 0d;
            if (!Finite(width) || !Finite(depth) ||
                !Finite(scaleX) || !Finite(scaleY) || !Finite(scaleZ) ||
                !Finite(degreesX) || !Finite(degreesZ) || !Finite(maxFaceTilt) ||
                width <= 0d || depth <= 0d || scaleX <= 0d ||
                scaleY <= 0d || scaleZ <= 0d || maxFaceTilt <= 0d ||
                Math.Abs(degreesX) >= 89d || Math.Abs(degreesZ) >= 89d)
            {
                return false;
            }

            double x = Math.Tan(degreesX * Math.PI / 180d) * width * scaleX / scaleY;
            double z = Math.Tan(degreesZ * Math.PI / 180d) * depth * scaleZ / scaleY;
            if (!Finite(x) || !Finite(z) || Math.Abs(x) > maxFaceTilt + 1e-8d ||
                Math.Abs(z) > maxFaceTilt + 1e-8d)
            {
                return false;
            }

            tiltX = x;
            tiltZ = z;
            return true;
        }

        private static bool Finite(double value)
        {
            return !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        // Copy mode may rigidly rotate an edited child by twice the local
        // face tilt to follow its newly mirrored parent joint.  The visible
        // motion at that child's touching edge then has the opposite sign
        // from its local morph.  Correct the *pointer* sign only in that case.
        // No effect on actual mirrored step/attachment rotation calculations.
        internal static int TiltDragSign(bool copyAttachedSteps,
            bool childParentConnectionFace)
        {
            return copyAttachedSteps && childParentConnectionFace ? -1 : 1;
        }

        // Edge midpoint handles on either face follow the same X-/X+/Z-/Z+
        // ordering. The axis perpendicular to a selected edge is the only
        // axis changed by a regular unlocked drag (or Alt tilt).
        internal static int EdgeWidthSign(int edge)
        {
            return edge == 0 ? -1 : edge == 1 ? 1 : 0;
        }
        internal static int EdgeDepthSign(int edge)
        {
            return edge == 2 ? -1 : edge == 3 ? 1 : 0;
        }

        // Convert a mouse movement in pixels to the selected projected
        // handle's parameter movement. Projection onto the handle's screen
        // tangent removes camera-angle foreshortening, unlike a world-plane
        // ray displacement used directly as a parameter delta.
        internal static double ProjectedHandleParameterDelta(
            double mouseX, double mouseY, double probePixelsX,
            double probePixelsY, double probeParameterStep)
        {
            double squared = probePixelsX * probePixelsX +
                probePixelsY * probePixelsY;
            return squared < 1e-8d || double.IsNaN(squared) ||
                double.IsInfinity(squared)
                ? 0d
                : (mouseX * probePixelsX + mouseY * probePixelsY) /
                squared * probeParameterStep;
        }

        // Kept for existing callers and craft migration tests; an older morph
        // contains no offsets, so it still produces the original geometry.
        internal static MorphPoint Transform(MorphPoint p, MorphPoint min, MorphPoint max,
            double bottomX, double bottomZ, double bottomTiltX, double bottomTiltZ,
            double topX, double topZ, double topTiltX, double topTiltZ)
        {
            return Transform(p, min, max, bottomX, bottomZ, bottomTiltX, bottomTiltZ,
                topX, topZ, topTiltX, topTiltZ, 0d, 0d, 0d, 0d);
        }

        // Offset values are normalized to half of the native X/Z bounds.
        // The same offset applies to every corner of a face, so translating
        // it never changes that face's width, depth or tilt.
        internal static MorphPoint Transform(MorphPoint p, MorphPoint min, MorphPoint max,
            double bottomX, double bottomZ, double bottomTiltX, double bottomTiltZ,
            double topX, double topZ, double topTiltX, double topTiltZ,
            double bottomOffsetX, double bottomOffsetZ,
            double topOffsetX, double topOffsetZ)
        {
            double t = Math.Max(0d, Math.Min(1d,
                (p.Y - min.Y) / Math.Max(0.001d, max.Y - min.Y)));
            double x = p.X - (min.X + max.X) * .5d;
            double z = p.Z - (min.Z + max.Z) * .5d;
            double sx = bottomX + (topX - bottomX) * t;
            double sz = bottomZ + (topZ - bottomZ) * t;
            double ax = bottomTiltX + (topTiltX - bottomTiltX) * t;
            double az = bottomTiltZ + (topTiltZ - bottomTiltZ) * t;
            double ox = bottomOffsetX + (topOffsetX - bottomOffsetX) * t;
            double oz = bottomOffsetZ + (topOffsetZ - bottomOffsetZ) * t;
            return new MorphPoint((min.X + max.X) * .5d + x * sx +
                    (max.X - min.X) * .5d * ox,
                p.Y + x * ax + z * az,
                (min.Z + max.Z) * .5d + z * sz +
                    (max.Z - min.Z) * .5d * oz);
        }
        // Transform an attach-node SURFACE NORMAL by the inverse-transpose
        // of the local deformation Jacobian. Transforming a direction as two
        // points is incorrect for a tilted face: the Y-edge can remain vertical
        // even though the end face is no longer perpendicular to Y.
        //
        // Using the cofactor matrix avoids an explicit inverse and gives the
        // correct perpendicular normal for top/bottom AND side attach nodes.
        // At an end face, its normal depends on that face's own width/depth
        // and tilt, not on an opposite-face translation or taper.
        internal static MorphPoint TransformNormal(MorphPoint p, MorphPoint normal,
            MorphPoint min, MorphPoint max,
            double bottomX, double bottomZ, double bottomTiltX, double bottomTiltZ,
            double topX, double topZ, double topTiltX, double topTiltZ,
            double bottomOffsetX, double bottomOffsetZ,
            double topOffsetX, double topOffsetZ)
        {
            double height = Math.Max(0.001d, max.Y - min.Y);
            double t = Math.Max(0d, Math.Min(1d, (p.Y - min.Y) / height));
            double x = p.X - (min.X + max.X) * .5d;
            double z = p.Z - (min.Z + max.Z) * .5d;
            double sx = bottomX + (topX - bottomX) * t;
            double sz = bottomZ + (topZ - bottomZ) * t;
            double ax = bottomTiltX + (topTiltX - bottomTiltX) * t;
            double az = bottomTiltZ + (topTiltZ - bottomTiltZ) * t;

            // Columns of the Jacobian: derivatives of the deformed point
            // with respect to original x, y, z (in the part's local frame).
            MorphPoint dx = new MorphPoint(sx, ax, 0d);
            MorphPoint dy = new MorphPoint(
                (x * (topX - bottomX) +
                    (max.X - min.X) * .5d * (topOffsetX - bottomOffsetX)) / height,
                1d + (x * (topTiltX - bottomTiltX) +
                    z * (topTiltZ - bottomTiltZ)) / height,
                (z * (topZ - bottomZ) +
                    (max.Z - min.Z) * .5d * (topOffsetZ - bottomOffsetZ)) / height);
            MorphPoint dz = new MorphPoint(0d, az, sz);

            var nx = Cross(dy, dz);
            var ny = Cross(dz, dx);
            var nz = Cross(dx, dy);
            MorphPoint result = new MorphPoint(
                normal.X * nx.X + normal.Y * ny.X + normal.Z * nz.X,
                normal.X * nx.Y + normal.Y * ny.Y + normal.Z * nz.Y,
                normal.X * nx.Z + normal.Y * ny.Z + normal.Z * nz.Z);
            double length = Math.Sqrt(result.X * result.X +
                result.Y * result.Y + result.Z * result.Z);
            return length < 1e-10d || double.IsNaN(length) || double.IsInfinity(length)
                ? normal
                : new MorphPoint(result.X / length, result.Y / length,
                result.Z / length);
        }

        private static MorphPoint Cross(MorphPoint a, MorphPoint b)
        {
            return new MorphPoint(a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }

        // Snap the change from the initial drag, not the saved starting value.
        // This prevents any jump when Shift is pressed without mouse movement.
        internal static double SnapDelta(double delta, double increment)
        {
            return increment <= 0d || double.IsNaN(increment) ||
                double.IsInfinity(increment)
                ? delta
                : Math.Round(delta / increment, 0, MidpointRounding.AwayFromZero) * increment;
        }

        // Ctrl+Alt linked-radial resize. Mouse movement along the picked
        // corner's ORIGINAL radial direction produces a uniform factor for
        // both face dimensions. Orthogonal movement produces no resize.
        // With Shift, snap the common factor (not each dimension separately)
        // so existing non-square faces keep their original aspect ratio.
        // Clamp the factor so BOTH width and depth remain within morph bounds.
        // Pure C# for use by the offline regression runner.
        internal static double RadialScaleFactor(double radiusX, double radiusZ,
            double deltaX, double deltaZ, double initialWidth, double initialDepth,
            double snapIncrement)
        {
            double radiusSquared = radiusX * radiusX + radiusZ * radiusZ;
            if (radiusSquared < 1e-12d || initialWidth <= 0d || initialDepth <= 0d ||
                double.IsNaN(radiusSquared) || double.IsInfinity(radiusSquared))
            {
                return 1d;
            }

            double delta = (radiusX * deltaX + radiusZ * deltaZ) / radiusSquared;
            if (double.IsNaN(delta) || double.IsInfinity(delta))
            {
                return 1d;
            }

            if (snapIncrement > 0d)
            {
                delta = SnapDelta(delta, snapIncrement);
            }

            double lower = Math.Max(0.25d / initialWidth, 0.25d / initialDepth);
            double upper = Math.Min(4d / initialWidth, 4d / initialDepth);
            return Math.Max(lower, Math.Min(upper, 1d + delta));
        }

        internal static double VolumeFactor(double bx, double bz, double tx, double tz)
        {
            return (2d * bx * bz + bx * tz + tx * bz + 2d * tx * tz) / 6d;
        }
    }
}

// Geometric readout only: never use collider hulls or resource scaling factors.
// The mesh must describe its inner walls for material volume to be measurable.
namespace PartSculptor
{
    internal struct PartVolumeResult
    {
        internal double Volume;
        internal int ClosedShells;
        internal bool Partial;
        internal bool BudgetExceeded;
        internal bool RepairedSeams;
        internal int RejectedShells;
        internal int BoundaryEdges, NonManifoldEdges, WindingConflicts;
        internal bool ColliderEstimate, HullEstimate;
    }

    internal static class PartVolumeCore
    {
        internal const int MaxVertices = 100000;
        internal const int MaxIndices = 300000;
        private sealed class WorkBudget
        {
            private int remaining = 2000000;
            internal bool Exhausted
            {
                get; private set;
            }
            private readonly int milliseconds;
            private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            internal WorkBudget(int milliseconds)
            {
                this.milliseconds = milliseconds;
            }
            internal bool Spend()
            {
                if (Exhausted)
                {
                    return false;
                }

                Exhausted = --remaining < 0 || (milliseconds > 0 && (remaining & 127) == 0 && clock.ElapsedMilliseconds >= milliseconds);
                return !Exhausted;
            }
        }
        private static PartVolumeResult TooComplex()
        {
            return new PartVolumeResult { Partial = true, BudgetExceeded = true };
        }

        private sealed class Shell
        {
            internal readonly List<int> Faces = new List<int>();
            internal MorphPoint Min, Max;
            internal double Volume;
        }

        private struct EdgeUse
        {
            internal int Face, Direction;
            internal EdgeUse(int face, int direction)
            {
                Face = face;
                Direction = direction;
            }
        }

        private static bool Finite(double x)
        {
            return !double.IsNaN(x) && !double.IsInfinity(x);
        }
        private static MorphPoint Sub(MorphPoint a, MorphPoint b)
        {
            return new MorphPoint(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }
        private static double Dot(MorphPoint a, MorphPoint b)
        {
            return a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        }
        private static MorphPoint Cross(MorphPoint a, MorphPoint b)
        {
            return new MorphPoint(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        }
        private static double Length(MorphPoint a)
        {
            return Math.Sqrt(Dot(a, a));
        }
        private static long Key(int a, int b)
        {
            return ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
        }

        private static void AddEdge(Dictionary<long, List<EdgeUse>> edges, int a, int b, int face)
        {
            long key = Key(a, b);
            List<EdgeUse> uses;
            if (!edges.TryGetValue(key, out uses))
            {
                edges.Add(key, uses = new List<EdgeUse>(2));
            }

            uses.Add(new EdgeUse(face, a < b ? 1 : -1));
        }

        // Exact positional welding reconnects normal/UV/material seams without
        // merging nearby but distinct inner and outer walls of thin shells.
        internal static PartVolumeResult Measure(IList<MorphPoint> input, IList<int> indices, bool partial = false, int milliseconds = 0)
        {
            if (input.Count > MaxVertices || indices.Count > MaxIndices)
            {
                return TooComplex();
            }

            WorkBudget budget = new WorkBudget(milliseconds);
            var exact = MeasurePass(input, indices, partial, budget, false);
            if (exact.ClosedShells != 0 || exact.BudgetExceeded || indices.Count == 0)
            {
                return exact;
            }
            // Some imported meshes have tiny positional discrepancies at UV seams
            // or duplicate triangles. Retry only when exact topology yields no solid.
            var repaired = MeasurePass(input, indices, partial, budget, true);
            if (repaired.ClosedShells > 0)
            {
                repaired.RepairedSeams = true;
            }

            return repaired;
        }

        // Fallbacks are for the informational display only. Keep Measure's
        // strict closed-shell contract for other callers and regression tests.
        internal static PartVolumeResult Estimate(PartVolumeResult visual,
            IList<MorphPoint> points, IList<int> triangles,
            IList<MorphPoint> colliderPoints, IList<int> colliderTriangles)
        {
            if (visual.ClosedShells > 0)
            {
                return visual;
            }

            var collider = Measure(colliderPoints, colliderTriangles);
            if (collider.ClosedShells > 0 && !collider.Partial)
            {
                visual.Volume = collider.Volume;
                visual.ClosedShells = collider.ClosedShells;
                visual.ColliderEstimate = true;
                visual.BudgetExceeded = false;
                return visual;
            }
            var hull = ConvexHull(points, triangles);
            if (hull.ClosedShells > 0)
            {
                visual.Volume = hull.Volume;
                visual.ClosedShells = 1;
                visual.HullEstimate = true;
                visual.BudgetExceeded = false;
            }
            else
            {
                visual.BudgetExceeded |= hull.BudgetExceeded || collider.BudgetExceeded;
            }

            return visual;
        }

        private struct HullFace
        {
            internal int A, B, C;
            internal MorphPoint Normal;
            internal HullFace(int a, int b, int c, IList<MorphPoint> p, MorphPoint inside)
            {
                A = a;
                B = b;
                C = c;
                Normal = Cross(Sub(p[b], p[a]), Sub(p[c], p[a]));
                if (Dot(Normal, Sub(inside, p[a])) > 0d)
                {
                    B = c;
                    C = b;
                    Normal = Cross(Sub(p[B], p[A]), Sub(p[C], p[A]));
                }
                double length = Length(Normal);
                if (length > 0d)
                {
                    Normal = new MorphPoint(Normal.X / length, Normal.Y / length, Normal.Z / length);
                }
            }
            internal double Distance(IList<MorphPoint> p, MorphPoint point)
            {
                return Dot(Normal, Sub(point, p[A]));
            }
        }

        private static void HullEdge(Dictionary<long, Tuple<int, int>> horizon, int a, int b)
        {
            long key = Key(a, b);
            if (!horizon.Remove(key))
            {
                horizon.Add(key, Tuple.Create(a, b));
            }
        }

        // Incremental convex hull, with an interior point fixing face orientation.
        // Only referenced, finite visual vertices participate. Concavity and
        // cavities are intentionally not represented by this last-resort estimate.
        internal static PartVolumeResult ConvexHull(IList<MorphPoint> input, IList<int> indices)
        {
            if (input.Count > MaxVertices || indices.Count > MaxIndices)
            {
                return TooComplex();
            }

            WorkBudget budget = new WorkBudget(0);
            List<MorphPoint> p = new List<MorphPoint>();
            HashSet<Tuple<double, double, double>> seen = new HashSet<Tuple<double, double, double>>();
            foreach (int i in indices)
            {
                if (!budget.Spend())
                {
                    return TooComplex();
                }

                if (i < 0 || i >= input.Count)
                {
                    continue;
                }

                var v = input[i];
                if (Finite(v.X) && Finite(v.Y) && Finite(v.Z) && seen.Add(Tuple.Create(v.X, v.Y, v.Z)))
                {
                    p.Add(v);
                }
            }
            if (p.Count < 4)
            {
                return new PartVolumeResult();
            }

            int a = 0, b = 0, c = 0, d = 0;
            for (int i = 1; i < p.Count; i++)
            {
                if (p[i].X < p[a].X)
                {
                    a = i;
                }
            }

            double extent = 0d;
            for (int i = 0; i < p.Count; i++)
            {
                double dist = Length(Sub(p[i], p[a]));
                if (dist > extent)
                {
                    extent = dist;
                    b = i;
                }
            }
            if (!Finite(extent) || extent <= 0d)
            {
                return new PartVolumeResult();
            }

            double eps = extent * 1e-9;
            var axis = Sub(p[b], p[a]);
            double best = 0d;
            for (int i = 0; i < p.Count; i++)
            {
                double dist = Length(Cross(axis, Sub(p[i], p[a]))) / extent;
                if (dist > best)
                {
                    best = dist;
                    c = i;
                }
            }
            if (best <= eps)
            {
                return new PartVolumeResult();
            }

            var normal = Cross(axis, Sub(p[c], p[a]));
            double norm = Length(normal);
            best = 0d;
            for (int i = 0; i < p.Count; i++)
            {
                double dist = Math.Abs(Dot(normal, Sub(p[i], p[a]))) / norm;
                if (dist > best)
                {
                    best = dist;
                    d = i;
                }
            }
            if (best <= eps)
            {
                return new PartVolumeResult();
            }

            MorphPoint inside = new MorphPoint((p[a].X + p[b].X + p[c].X + p[d].X) / 4d,
                (p[a].Y + p[b].Y + p[c].Y + p[d].Y) / 4d, (p[a].Z + p[b].Z + p[c].Z + p[d].Z) / 4d);
            List<HullFace> faces = new List<HullFace> { new HullFace(a,b,c,p,inside), new HullFace(a,d,b,p,inside),
                new HullFace(a,c,d,p,inside), new HullFace(b,d,c,p,inside) };
            for (int i = 0; i < p.Count; i++)
            {
                if (i == a || i == b || i == c || i == d)
                {
                    continue;
                }

                Dictionary<long, Tuple<int, int>> horizon = new Dictionary<long, Tuple<int, int>>();
                List<HullFace> retained = new List<HullFace>();
                foreach (var f in faces)
                {
                    if (!budget.Spend())
                    {
                        return TooComplex();
                    }

                    if (f.Distance(p, p[i]) > eps)
                    {
                        HullEdge(horizon, f.A, f.B);
                        HullEdge(horizon, f.B, f.C);
                        HullEdge(horizon, f.C, f.A);
                    }
                    else
                    {
                        retained.Add(f);
                    }
                }
                if (horizon.Count == 0)
                {
                    continue;
                }

                foreach (var edge in horizon.Values)
                {
                    if (!budget.Spend())
                    {
                        return TooComplex();
                    }

                    HullFace f = new HullFace(edge.Item1, edge.Item2, i, p, inside);
                    if (Length(f.Normal) == 0d)
                    {
                        return new PartVolumeResult();
                    }

                    retained.Add(f);
                }
                faces = retained;
            }
            // Validate closure and integrate using the original interior point.
            Dictionary<long, int> counts = new Dictionary<long, int>();
            double volume = 0d;
            foreach (var f in faces)
            {
                if (!budget.Spend())
                {
                    return TooComplex();
                }

                foreach (long key in new[] { Key(f.A, f.B), Key(f.B, f.C), Key(f.C, f.A) })
                {
                    int n;
                    counts.TryGetValue(key, out n);
                    counts[key] = n + 1;
                }
                volume += Dot(Sub(p[f.A], inside), Cross(Sub(p[f.B], inside), Sub(p[f.C], inside))) / 6d;
            }
            foreach (int n in counts.Values)
            {
                if (n != 2)
                {
                    return new PartVolumeResult();
                }
            }

            return !Finite(volume) || volume <= 0d
                ? new PartVolumeResult()
                : new PartVolumeResult { Volume = volume, ClosedShells = 1, HullEstimate = true };
        }

        private static PartVolumeResult MeasurePass(IList<MorphPoint> input, IList<int> indices,
            bool partial, WorkBudget budget, bool repair)
        {
            PartVolumeResult result = new PartVolumeResult { Partial = partial };
            List<MorphPoint> vertices = new List<MorphPoint>();
            Dictionary<Tuple<double, double, double>, int> weld = new Dictionary<Tuple<double, double, double>, int>();
            int[] remap = new int[input.Count];
            for (int i = 0; i < input.Count; i++)
            {
                if (!budget.Spend())
                {
                    return TooComplex();
                }

                var p = input[i];
                if (!Finite(p.X) || !Finite(p.Y) || !Finite(p.Z))
                {
                    remap[i] = -1;
                    result.Partial = true;
                    continue;
                }
                // One micrometre in part-local coordinates; never bridge a real gap.
                // Quantization is used only on the recovery pass.
                var key = repair ? Tuple.Create(Math.Round(p.X * 1e6), Math.Round(p.Y * 1e6), Math.Round(p.Z * 1e6))
                    : Tuple.Create(p.X, p.Y, p.Z);
                int id;
                if (!weld.TryGetValue(key, out id))
                {
                    id = vertices.Count;
                    weld.Add(key, id);
                    vertices.Add(p);
                }
                remap[i] = id;
            }
            List<int> faces = new List<int>();
            var uniqueFaces = repair ? new HashSet<Tuple<int, int, int>>() : null;
            Dictionary<long, List<EdgeUse>> edges = new Dictionary<long, List<EdgeUse>>();
            if (indices.Count % 3 != 0)
            {
                result.Partial = true;
            }

            for (int i = 0; i + 2 < indices.Count; i += 3)
            {
                if (!budget.Spend())
                {
                    return TooComplex();
                }

                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= remap.Length || b >= remap.Length || c >= remap.Length)
                {
                    result.Partial = true;
                    continue;
                }
                a = remap[a];
                b = remap[b];
                c = remap[c];
                if (a < 0 || b < 0 || c < 0)
                {
                    result.Partial = true;
                    continue;
                }
                if (a == b || b == c || a == c)
                {
                    continue;
                }

                var normal = Cross(Sub(vertices[b], vertices[a]), Sub(vertices[c], vertices[a]));
                if (Dot(normal, normal) == 0d)
                {
                    continue;
                }

                if (uniqueFaces != null)
                {
                    int lo = Math.Min(a, Math.Min(b, c)), hi = Math.Max(a, Math.Max(b, c));
                    int mid = a + b + c - lo - hi;
                    if (!uniqueFaces.Add(Tuple.Create(lo, mid, hi)))
                    {
                        continue;
                    }
                }
                int face = faces.Count / 3;
                faces.Add(a);
                faces.Add(b);
                faces.Add(c);
                AddEdge(edges, a, b, face);
                AddEdge(edges, b, c, face);
                AddEdge(edges, c, a, face);
            }
            foreach (var edge in edges.Values)
            {
                if (!budget.Spend())
                {
                    return TooComplex();
                }

                if (edge.Count == 1)
                {
                    result.BoundaryEdges++;
                }
                else if (edge.Count > 2)
                {
                    result.NonManifoldEdges++;
                }
            }
            int[] signs = new int[faces.Count / 3];
            List<Shell> shells = new List<Shell>();
            Queue<int> queue = new Queue<int>();
            for (int seed = 0; seed < signs.Length; seed++)
            {
                if (signs[seed] != 0)
                {
                    continue;
                }

                signs[seed] = 1;
                queue.Enqueue(seed);
                Shell shell = new Shell();
                var origin = vertices[faces[3 * seed]];
                shell.Min = shell.Max = origin;
                bool closed = true;
                double signed = 0d;
                while (queue.Count != 0)
                {
                    int f = queue.Dequeue();
                    shell.Faces.Add(f);
                    MorphPoint a = vertices[faces[3 * f]], b = vertices[faces[3 * f + 1]], c = vertices[faces[3 * f + 2]];
                    signed += signs[f] * Dot(Sub(a, origin), Cross(Sub(b, origin), Sub(c, origin))) / 6d;
                    for (int j = 0; j < 3; j++)
                    {
                        int v = faces[3 * f + j], w = faces[3 * f + (j + 1) % 3];
                        var p = vertices[v];
                        shell.Min = new MorphPoint(Math.Min(shell.Min.X, p.X), Math.Min(shell.Min.Y, p.Y), Math.Min(shell.Min.Z, p.Z));
                        shell.Max = new MorphPoint(Math.Max(shell.Max.X, p.X), Math.Max(shell.Max.Y, p.Y), Math.Max(shell.Max.Z, p.Z));
                        var uses = edges[Key(v, w)];
                        if (uses.Count != 2)
                        {
                            closed = false;
                        }

                        int direction = v < w ? 1 : -1;
                        foreach (var use in uses)
                        {
                            if (!budget.Spend())
                            {
                                return TooComplex();
                            }

                            if (use.Face == f)
                            {
                                continue;
                            }

                            int expected = -signs[f] * direction * use.Direction;
                            if (signs[use.Face] == 0)
                            {
                                signs[use.Face] = expected;
                                queue.Enqueue(use.Face);
                            }
                            else if (signs[use.Face] != expected)
                            {
                                closed = false;
                                result.WindingConflicts++;
                            }
                        }
                    }
                }
                // Repair inconsistent triangle winding by propagation; never
                // assign a volume to an open or non-manifold component.
                if (!closed || !Finite(signed) || Math.Abs(signed) <= 0d)
                {
                    result.Partial = true;
                    result.RejectedShells++;
                    continue;
                }
                shell.Volume = Math.Abs(signed);
                shells.Add(shell);
            }
            result.ClosedShells = shells.Count;
            // Even/odd nesting: a closed inner shell is a cavity; a solid
            // island inside that cavity is added back. Orientation is irrelevant.
            // Separate overlapping solids are not Boolean-unioned; callers
            // label multi-shell readings approximate.
            foreach (var shell in shells)
            {
                int depth = 0;
                foreach (var outer in shells)
                {
                    if (!budget.Spend())
                    {
                        return TooComplex();
                    }

                    if (outer == shell || outer.Volume <= shell.Volume || !BoundsContain(outer, shell))
                    {
                        continue;
                    }

                    if (Contains(outer, shell, vertices, faces, signs, budget))
                    {
                        depth++;
                    }

                    if (budget.Exhausted)
                    {
                        return TooComplex();
                    }
                }
                result.Volume += (depth % 2 == 0 ? 1d : -1d) * shell.Volume;
            }
            if (!Finite(result.Volume) || result.Volume <= 0d)
            {
                result.Volume = 0d;
                result.ClosedShells = 0;
            }
            return result;
        }

        private static bool BoundsContain(Shell a, Shell b)
        {
            return a.Min.X <= b.Min.X && a.Min.Y <= b.Min.Y && a.Min.Z <= b.Min.Z &&
                a.Max.X >= b.Max.X && a.Max.Y >= b.Max.Y && a.Max.Z >= b.Max.Z;
        }

        // Solid-angle winding test avoids ray/edge degeneracies. Sample inner
        // vertices, rejecting crossing candidates detectable at those points.
        // Bound the expensive work for dense models.
        private static bool Contains(Shell outer, Shell inner, List<MorphPoint> vertices, List<int> faces, int[] signs, WorkBudget budget)
        {
            HashSet<int> seen = new HashSet<int>();
            // A bounded, evenly spaced sample for unusually dense shells.
            int stride = Math.Max(1, inner.Faces.Count / 32);
            for (int i = 0; i < inner.Faces.Count; i += stride)
            {
                for (int j = 0; j < 3; j++)
                {
                    int v = faces[3 * inner.Faces[i] + j];
                    if (seen.Add(v) && !Inside(outer, vertices[v], vertices, faces, signs, budget))
                    {
                        return false;
                    }
                }
            }

            return seen.Count > 0;
        }
        private static bool Inside(Shell shell, MorphPoint p, List<MorphPoint> vertices, List<int> faces, int[] signs, WorkBudget budget)
        {
            double angle = 0d;
            foreach (int f in shell.Faces)
            {
                if (!budget.Spend())
                {
                    return false;
                }

                MorphPoint a = Sub(vertices[faces[3 * f]], p), b = Sub(vertices[faces[3 * f + 1]], p), c = Sub(vertices[faces[3 * f + 2]], p);
                double la = Length(a), lb = Length(b), lc = Length(c);
                if (la == 0d || lb == 0d || lc == 0d)
                {
                    return false;
                }

                double denominator = la * lb * lc + Dot(a, b) * lc + Dot(b, c) * la + Dot(c, a) * lb;
                angle += signs[f] * 2d * Math.Atan2(Dot(a, Cross(b, c)), denominator);
            }
            return Math.Abs(angle) > 2d * Math.PI;
        }
    }
}

