// Standalone static primitive generation and optional editor placement.
using ClickThroughFix;

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

using UnityEngine;

using static PartSculptor.RegisterToolbar;


namespace PartSculptor
{
    internal enum PrimitiveKind
    {
        Box, PolygonPrism, PolygonFrustum, Cylinder, CircularFrustum, TubeSector, SolidHemisphere, HollowHemisphere, Arc, DoorCircle, DoorTriangle, DoorDome, DoorSquare, DoorOctagon, DoorCylinderQuarter, DoorCylinderHalf
    }

    internal sealed class PrimitiveParameters
    {
        internal PrimitiveKind Kind;
        internal float Width = 1.25f, Height = 2f, Depth = 1.25f;
        internal int Sides = 6, Angular = 32, Vertical = 1, Horizontal = 1, Latitude = 8;
        internal float BottomRadius = .625f, TopRadius = .4f, OuterRadius = .625f, InnerRadius = .45f;
        internal float Wall = .1f, Corner = 0f, Chamfer = 0f, Start = 0f, End = 360f;
        internal float BottomX, BottomZ, TopX, TopZ;
        internal bool UseWall, OpenBottom = true, OpenTop = true, Smooth = false;
        internal bool Geodesic;
        internal int GeoFrequency = 4, Petals = 2, PetalNumber = 1, DoorAngular = 24, DoorLatitude = 4;
        internal float DoorRadius = .625f, DoorHeight = 2f, DoorThickness = .05f, DoorAngle = 90f, DoorSpeed = 45f;
        internal float ArcLength = 2f, ArcWidth = .5f, ArcThickness = .1f, ArcHorizontal = 90f, ArcVertical = 0f;
        internal int ArcSegments = 24;
        internal bool Arc => Kind == PrimitiveKind.Arc;
        internal bool Door => (int)Kind >= (int)PrimitiveKind.DoorCircle;
        internal bool CurvedDoor => Kind == PrimitiveKind.DoorCylinderQuarter || Kind == PrimitiveKind.DoorCylinderHalf;
        internal bool Hemisphere => Kind == PrimitiveKind.SolidHemisphere || Kind == PrimitiveKind.HollowHemisphere;
        internal bool HollowHemisphere => Kind == PrimitiveKind.HollowHemisphere;
        internal bool Tube => Kind == PrimitiveKind.TubeSector;
        internal bool Circular => Kind == PrimitiveKind.Cylinder || Kind == PrimitiveKind.CircularFrustum || Tube;
        internal bool Frustum => Kind == PrimitiveKind.PolygonFrustum || Kind == PrimitiveKind.CircularFrustum;
        private static void Range(float n, float lo, float hi, string label)
        {
            if (float.IsNaN(n) || float.IsInfinity(n) || n < lo || n > hi)
            {
                throw new ArgumentException(label + " must be between " + lo + " and " + hi + ".");
            }
        }
        internal void Validate()
        {
            if (Door)
            {
                Range(DoorRadius, .02f, 50, "Door circumradius / outer radius");
                Range(DoorThickness, .001f, DoorRadius - .001f, "Door thickness");
                Range(DoorAngle, 1, 180, "Opening angle");
                Range(DoorSpeed, 1, 360, "Opening speed");
                if (Kind == PrimitiveKind.DoorTriangle || Kind == PrimitiveKind.DoorDome)
                {
                    Range(Petals, 2, 3, "Petals");
                    Range(PetalNumber, 1, Petals, "Petal number");
                }
                if (Kind == PrimitiveKind.DoorDome || Kind == PrimitiveKind.DoorCircle || CurvedDoor)
                {
                    Range(DoorAngular, 8, 64, "Door angular resolution");
                }

                if (Kind == PrimitiveKind.DoorDome)
                {
                    Range(DoorLatitude, 2, 16, "Door latitude subdivisions");
                    if (Mathf.CeilToInt(DoorAngular / (float)Petals) * (2 * DoorLatitude - 1) > 256)
                    {
                        throw new ArgumentException("Dome door exceeds 256 convex wall cells. Reduce angular or latitude resolution.");
                    }
                }
                if (CurvedDoor)
                {
                    Range(DoorHeight, .02f, 100, "Height");
                }

                return;
            }
            if (Arc)
            {
                Range(ArcLength, .02f, 100, "Arc length");
                Range(ArcWidth, .002f, 50, "Arc width");
                Range(ArcThickness, .002f, 50, "Arc thickness");
                Range(ArcHorizontal, -180, 180, "Horizontal bend");
                Range(ArcVertical, -180, 180, "Vertical bend");
                Range(ArcSegments, 1, 128, "Arc segments");
                float bend = (Mathf.Abs(ArcHorizontal) + Mathf.Abs(ArcVertical)) * Mathf.Deg2Rad;
                if (bend / ArcSegments > 15 * Mathf.Deg2Rad)
                {
                    throw new ArgumentException("Increase arc segments so each bend step is at most 15 degrees.");
                }

                if (bend > 0 && .5f * Mathf.Sqrt(ArcWidth * ArcWidth + ArcThickness * ArcThickness) * bend >= .9f * ArcLength)
                {
                    throw new ArgumentException("Arc cross-section is too large for the bend radius. Increase length or reduce width, thickness or bend.");
                }

                return;
            }
            if (Hemisphere)
            {
                Range(OuterRadius, .01f, 50, "Outer radius");
                if (Geodesic)
                {
                    Range(GeoFrequency, 1, 8, "Geodesic subdivision frequency");
                }
                else
                {
                    Range(Angular, 3, 96, "Angular resolution");
                    Range(Latitude, 2, 32, "Latitude subdivisions");
                }
                if (HollowHemisphere)
                {
                    Range(UseWall ? Wall : InnerRadius, .001f, OuterRadius - .001f, UseWall ? "Wall thickness" : "Inner radius");
                    if (!Geodesic && Angular * Latitude > 256)
                    {
                        throw new ArgumentException("Hollow hemisphere exceeds 256 convex wall sections. Reduce angular or latitude resolution.");
                    }
                }
                return;
            }
            Range(Height, .02f, 100, "Height");
            Range(BottomX, -100, 100, "Bottom X offset");
            Range(BottomZ, -100, 100, "Bottom Z offset");
            Range(TopX, -100, 100, "Top X offset");
            Range(TopZ, -100, 100, "Top Z offset");
            Range(Vertical, 1, 32, "Vertical subdivisions");
            Range(Horizontal, 1, 8, "Horizontal subdivisions");
            if (Kind == PrimitiveKind.Box)
            {
                Range(Width, .02f, 100, "Width");
                Range(Depth, .02f, 100, "Depth");
                Range(Corner, 0, Mathf.Min(Width, Depth) * .49f, "Corner radius");
                if (Corner > 0)
                {
                    Range(Angular, 4, 96, "Angular resolution");
                }
            }
            else if (Tube)
            {
                Range(OuterRadius, .01f, 50, "Outer radius");
                Range(UseWall ? Wall : InnerRadius, .001f, OuterRadius - .001f, UseWall ? "Wall thickness" : "Inner radius");
                float thickness = OuterRadius - Bore;
                if ((!OpenTop || !OpenBottom) && thickness * ((OpenTop || OpenBottom) ? 1 : 2) >= Height - .001f)
                {
                    throw new ArgumentException("End caps leave no interior cavity. Reduce wall thickness or increase height.");
                }
            }
            else
            {
                Range(BottomRadius, Frustum ? 0 : .01f, 50, "Bottom radius");
                if (Frustum)
                {
                    Range(TopRadius, 0, 50, "Top radius");
                    if (Mathf.Max(BottomRadius, TopRadius) < .01f)
                    {
                        throw new ArgumentException("At least one frustum radius must be at least 0.01 m.");
                    }
                }
                if (!Circular)
                {
                    Range(Sides, 3, 64, "Number of sides");
                }
            }
            if (Circular)
            {
                Range(Angular, 3, 96, "Angular resolution");
                Range(Start, -360, 360, "Start angle");
                Range(End, -360, 720, "End angle");
                Range(End - Start, 1, 360, "Angular sweep");
            }
            if (!Tube)
            {
                Range(Chamfer, 0, Mathf.Min(Height * .49f, MinRadius * .49f), "Chamfer size");
            }
        }
        internal float Bore => UseWall ? OuterRadius - Wall : InnerRadius;
        internal float MinRadius => Kind == PrimitiveKind.Box ? Mathf.Min(Width, Depth) * .5f : Mathf.Min(BottomRadius, Frustum ? TopRadius : BottomRadius);
    }

    internal sealed class PrimitiveMeshData
    {
        internal readonly List<Vector3> Points = new List<Vector3>();
        internal readonly List<int> Indices = new List<int>();
        internal readonly List<Vector2> UV = new List<Vector2>();
        internal readonly List<int[]> Seams = new List<int[]>();
        internal readonly Dictionary<int, Vector3> NormalOverrides = new Dictionary<int, Vector3>();
        internal int Add(Vector3 p, Vector2 uv)
        {
            int i = Points.Count;
            Points.Add(p);
            UV.Add(uv);
            return i;
        }
        internal void Tri(int a, int b, int c, bool reverse = false)
        {
            // A zero-radius cone end intentionally collapses one triangle of each quad.
            if (Vector3.Cross(Points[b] - Points[a], Points[c] - Points[a]).sqrMagnitude == 0f)
            {
                return;
            }

            if (reverse)
            {
                int t = b;
                b = c;
                c = t;
            }
            Indices.Add(a);
            Indices.Add(b);
            Indices.Add(c);
        }
        internal void Quad(int a, int b, int c, int d, bool reverse = false)
        {
            Tri(a, b, c, reverse);
            Tri(a, c, d, reverse);
        }
        internal Mesh ToMesh(bool visual)
        {
            if (Points.Count > 65535)
            {
                throw new InvalidOperationException("Mesh exceeds the 16-bit vertex limit. Reduce subdivisions.");
            }

            Mesh mesh = new Mesh();
            mesh.SetVertices(Points);
            mesh.SetTriangles(Indices, 0);
            if (visual)
            {
                mesh.SetUVs(0, UV);
                mesh.RecalculateNormals();
                if (Seams.Count > 0 || NormalOverrides.Count > 0)
                {
                    var normals = mesh.normals;
                    foreach (int[] pair in Seams)
                    {
                        var n = (normals[pair[0]] + normals[pair[1]]).normalized;
                        normals[pair[0]] = normals[pair[1]] = n;
                    }
                    foreach (var item in NormalOverrides)
                    {
                        normals[item.Key] = item.Value;
                    }

                    mesh.normals = normals;
                }
            }
            mesh.RecalculateBounds();
            return mesh;
        }
        internal double Volume()
        {
            double sum = 0;
            for (int i = 0; i < Indices.Count; i += 3)
            {
                Vector3 a = Points[Indices[i]], b = Points[Indices[i + 1]], c = Points[Indices[i + 2]];
                sum += (double)a.x * ((double)b.y * c.z - (double)b.z * c.y) + (double)a.y * ((double)b.z * c.x - (double)b.x * c.z) + (double)a.z * ((double)b.x * c.y - (double)b.y * c.x);
            }
            return Math.Abs(sum / 6);
        }
    }

    internal sealed class GeneratedDoorLeaf
    {
        internal Vector3 Pivot, Axis;
        internal readonly PrimitiveMeshData Visual = new PrimitiveMeshData();
        internal readonly List<PrimitiveMeshData> Colliders = new List<PrimitiveMeshData>();
    }

    internal sealed class GeneratedPrimitive
    {
        internal readonly PrimitiveMeshData Visual = new PrimitiveMeshData();
        internal readonly List<PrimitiveMeshData> Colliders = new List<PrimitiveMeshData>();
        internal readonly List<GeneratedDoorLeaf> Leaves = new List<GeneratedDoorLeaf>();
        internal float DoorAngle, DoorSpeed;
        internal Vector3 BottomNode, TopNode;
        internal Vector3 BottomNormal = Vector3.down, TopNormal = Vector3.up;
        internal Vector3 SurfacePoint, SurfaceNormal;
        internal float Diameter, BottomDiameter, TopDiameter;
        internal double MaterialVolume, StorageVolume;
        internal string StorageDescription;
    }

    internal static class ProceduralPartGenerator
    {
        // Perimeter is ordered counter-clockwise in X/Z. A duplicate endpoint is
        // used only in render grids, never as an extra collision sector.
        private static List<Vector2> Outline(PrimitiveParameters p, out bool full)
        {
            full = !p.Circular || Mathf.Abs(p.End - p.Start - 360) < .0001f;
            List<Vector2> points = new List<Vector2>();
            if (p.Kind == PrimitiveKind.Box)
            {
                float x = p.Width / 2, z = p.Depth / 2, r = p.Corner;
                if (r == 0)
                {
                    points.Add(new Vector2(x, -z));
                    points.Add(new Vector2(x, z));
                    points.Add(new Vector2(-x, z));
                    points.Add(new Vector2(-x, -z));
                }
                else
                {
                    int steps = Math.Max(1, (p.Angular + 3) / 4);
                    Vector2[] centers = { new Vector2(x - r, z - r), new Vector2(-x + r, z - r), new Vector2(-x + r, -z + r), new Vector2(x - r, -z + r) };
                    for (int q = 0; q < 4; ++q)
                    {
                        for (int j = 0; j <= steps; ++j)
                        {
                            float a = (q + j / (float)steps) * Mathf.PI / 2;
                            points.Add(centers[q] + r * new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                        }
                    }
                }
            }
            else
            {
                int n = p.Circular ? Math.Max(1, Mathf.CeilToInt(p.Angular * (p.End - p.Start) / 360)) : p.Sides;
                if (full)
                {
                    n = Math.Max(3, n);
                }

                int count = full ? n : n + 1;
                for (int i = 0; i < count; ++i)
                {
                    float a = (p.Circular ? p.Start + (p.End - p.Start) * i / n : 360f * i / n) * Mathf.Deg2Rad;
                    points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                }
            }
            return points;
        }
        private static Vector3 Center(PrimitiveParameters p, float y)
        {
            float t = y / p.Height;
            return new Vector3(Mathf.Lerp(p.BottomX, p.TopX, t), y - p.Height / 2, Mathf.Lerp(p.BottomZ, p.TopZ, t));
        }
        private static float Scale(PrimitiveParameters p, float y, bool inner)
        {
            if (p.Tube)
            {
                return inner ? p.Bore : p.OuterRadius;
            }

            float bevel = p.Chamfer > 0 ? Mathf.Max(0, p.Chamfer - Mathf.Min(y, p.Height - y)) : 0;
            return p.Kind == PrimitiveKind.Box
                ? 1 - bevel / p.MinRadius
                : Mathf.Lerp(p.BottomRadius, p.Frustum ? p.TopRadius : p.BottomRadius, y / p.Height) - bevel;
        }
        private static Vector3 Point(PrimitiveParameters p, Vector2 q, float y, bool inner = false)
        {
            float r = Scale(p, y, inner);
            return Center(p, y) + new Vector3(q.x * r, 0, q.y * r);
        }
        private static List<float> Bands(PrimitiveParameters p)
        {
            List<float> b = new List<float> { 0, p.Height };
            if (!p.Tube && p.Chamfer > 0)
            {
                b.Add(p.Chamfer);
                b.Add(p.Height - p.Chamfer);
            }
            if (p.Tube)
            {
                float t = p.OuterRadius - p.Bore;
                if (!p.OpenBottom)
                {
                    b.Add(t);
                }

                if (!p.OpenTop)
                {
                    b.Add(p.Height - t);
                }
            }
            b.Sort();
            return b;
        }
        private static List<float> Subdivide(List<float> keys, int steps)
        {
            List<float> result = new List<float>();
            for (int k = 0; k < keys.Count - 1; ++k)
            {
                for (int j = 0; j < steps; ++j)
                {
                    result.Add(Mathf.Lerp(keys[k], keys[k + 1], j / (float)steps));
                }
            }

            result.Add(keys[keys.Count - 1]);
            return result;
        }
        private static List<Vector2> RenderOutline(List<Vector2> q, bool full, int steps)
        {
            List<Vector2> result = new List<Vector2>();
            int n = full ? q.Count : q.Count - 1;
            for (int i = 0; i < n; ++i)
            {
                for (int j = 0; j < steps; ++j)
                {
                    result.Add(Vector2.Lerp(q[i], q[(i + 1) % q.Count], j / (float)steps));
                }
            }

            result.Add(full ? q[0] : q[q.Count - 1]);
            return result;
        }
        private static void Side(PrimitiveMeshData m, PrimitiveParameters p, List<Vector2> q, List<float> y, bool inner, bool full)
        {
            if (p.Smooth)
            {
                int start = m.Points.Count;
                for (int k = 0; k < y.Count; ++k)
                {
                    int row = m.Points.Count;
                    for (int i = 0; i < q.Count; ++i)
                    {
                        m.Add(Point(p, q[i], y[k], inner), new Vector2(i / (float)(q.Count - 1), y[k] / p.Height));
                    }

                    if (full)
                    {
                        m.Seams.Add(new[] { row, row + q.Count - 1 });
                    }
                }
                for (int k = 0; k < y.Count - 1; ++k)
                {
                    for (int i = 0; i < q.Count - 1; ++i)
                    {
                        int a = start + k * q.Count + i;
                        m.Quad(a, a + q.Count, a + q.Count + 1, a + 1, inner);
                    }
                }
            }
            else
            {
                for (int k = 0; k < y.Count - 1; ++k)
                {
                    for (int i = 0; i < q.Count - 1; ++i)
                    {
                        int a = m.Points.Count;
                        m.Add(Point(p, q[i], y[k], inner), Vector2.zero);
                        m.Add(Point(p, q[i], y[k + 1], inner), Vector2.up);
                        m.Add(Point(p, q[i + 1], y[k + 1], inner), Vector2.one);
                        m.Add(Point(p, q[i + 1], y[k], inner), Vector2.right);
                        m.Quad(a, a + 1, a + 2, a + 3, inner);
                    }
                }
            }
        }
        private static void Cap(PrimitiveMeshData m, PrimitiveParameters p, List<Vector2> q, float y, bool up, bool annular, bool innerDisk = false)
        {
            if (Scale(p, y, innerDisk) == 0f)
            {
                return;
            }

            for (int i = 0; i < q.Count - 1; ++i)
            {
                Vector3 a = Point(p, q[i], y, innerDisk), b = Point(p, q[i + 1], y, innerDisk);
                int n = m.Points.Count;
                m.Add(annular ? Point(p, q[i], y, true) : Center(p, y), Vector2.zero);
                m.Add(a, Vector2.right);
                m.Add(b, Vector2.one);
                if (annular)
                {
                    m.Add(Point(p, q[i + 1], y, true), Vector2.up);
                    m.Quad(n, n + 1, n + 2, n + 3, up);
                }
                else
                {
                    m.Tri(n, n + 1, n + 2, up);
                }
            }
        }
        private static void CutWall(PrimitiveMeshData m, PrimitiveParameters p, Vector2 q, float lo, float hi, bool hole, bool reverse)
        {
            int n = m.Points.Count;
            m.Add(hole ? Point(p, q, lo, true) : Center(p, lo), Vector2.zero);
            m.Add(hole ? Point(p, q, hi, true) : Center(p, hi), Vector2.up);
            m.Add(Point(p, q, hi), Vector2.one);
            m.Add(Point(p, q, lo), Vector2.right);
            m.Quad(n, n + 1, n + 2, n + 3, reverse);
        }
        private static PrimitiveMeshData ExactHull(List<Vector3> points)
        {
            ProceduralConvexHull hull;
            if (!ProceduralConvexHull.TryExact(points, out hull))
            {
                return null;
            }

            PrimitiveMeshData m = new PrimitiveMeshData();
            m.Points.AddRange(hull.Vertices);
            m.Indices.AddRange(hull.Triangles);
            return m;
        }
        private static bool HoleAt(PrimitiveParameters p, float y, float low, float high)
        {
            return p.Tube && y > low && y < high;
        }
        // A hemisphere is centered vertically between its equator and pole.
        // Inner and outer surfaces share the same sphere center (the equator).
        private static Vector3 DomeDirection(int longitude, int latitude, int angular, int bands)
        {
            if (latitude == bands)
            {
                return Vector3.up;
            }

            float a = 2 * Mathf.PI * (longitude % angular) / angular;
            float b = Mathf.PI * .5f * latitude / bands;
            float r = Mathf.Cos(b);
            return new Vector3(r * Mathf.Cos(a), Mathf.Sin(b), r * Mathf.Sin(a));
        }
        private static Vector3 DomePoint(PrimitiveParameters p, int longitude, int latitude, float radius)
        {
            return Vector3.down * (p.OuterRadius * .5f) + radius * DomeDirection(longitude, latitude, p.Angular, p.Latitude);
        }
        private static int DomeVertex(PrimitiveMeshData m, PrimitiveParameters p, int i, int j, float radius, bool inner)
        {
            int index = m.Add(DomePoint(p, i, j, radius), new Vector2(i / (float)p.Angular, j / (float)p.Latitude));
            if (p.Smooth)
            {
                m.NormalOverrides[index] = (inner ? -1f : 1f) * DomeDirection(i, j, p.Angular, p.Latitude);
            }

            return index;
        }
        private static void DomeSide(PrimitiveMeshData m, PrimitiveParameters p, float radius, bool inner)
        {
            for (int j = 0; j < p.Latitude; ++j)
            {
                for (int i = 0; i < p.Angular; ++i)
                {
                    int a = DomeVertex(m, p, i, j, radius, inner), b = DomeVertex(m, p, i, j + 1, radius, inner);
                    int c = DomeVertex(m, p, i + 1, j + 1, radius, inner), d = DomeVertex(m, p, i + 1, j, radius, inner);
                    m.Quad(a, b, c, d, inner); // coincident pole vertices collapse one triangle
                }
            }
        }
        private static GeneratedPrimitive BuildHemisphere(PrimitiveParameters p)
        {
            GeneratedPrimitive result = new GeneratedPrimitive();
            var m = result.Visual;
            float outer = p.OuterRadius, inner = p.HollowHemisphere ? p.Bore : 0;
            var center = Vector3.down * (outer * .5f);
            DomeSide(m, p, outer, false);
            if (p.HollowHemisphere)
            {
                DomeSide(m, p, inner, true);
            }
            // Close the material at the equator, not the hollow opening.
            for (int i = 0; i < p.Angular; ++i)
            {
                int a = m.Add(p.HollowHemisphere ? DomePoint(p, i, 0, inner) : center, Vector2.zero);
                int b = m.Add(DomePoint(p, i, 0, outer), Vector2.right);
                int c = m.Add(DomePoint(p, i + 1, 0, outer), Vector2.one);
                if (p.HollowHemisphere)
                {
                    int d = m.Add(DomePoint(p, i + 1, 0, inner), Vector2.up);
                    m.Quad(a, b, c, d);
                }
                else
                {
                    m.Tri(a, b, c);
                }
            }
            if (!p.HollowHemisphere)
            {
                // Prefer one exact convex collider when it meets Unity's face limit.
                List<Vector3> cloud = new List<Vector3>();
                for (int j = 0; j <= p.Latitude; ++j)
                {
                    for (int i = 0; i < (j == p.Latitude ? 1 : p.Angular); ++i)
                    {
                        cloud.Add(DomePoint(p, i, j, outer));
                    }
                }

                var hull = p.Angular * p.Latitude * 2 <= 252 ? ExactHull(cloud) : null;
                if (hull != null)
                {
                    result.Colliders.Add(hull);
                }
                // Otherwise split the solid into angular wedges. Each wedge is
                // convex and includes the central axis, unlike hollow sections.
                if (result.Colliders.Count == 0)
                {
                    for (int i = 0; i < p.Angular; ++i)
                    {
                        cloud = new List<Vector3> { center };
                        for (int j = 0; j <= p.Latitude; ++j)
                        {
                            cloud.Add(DomePoint(p, i, j, outer));
                            cloud.Add(DomePoint(p, i + 1, j, outer));
                        }
                        hull = ExactHull(cloud) ?? throw new InvalidOperationException("Cannot construct hemisphere collider. Reduce resolution or increase radius.");

                        result.Colliders.Add(hull);
                    }
                }
            }
            else
            {
                // Each cell spans one longitude and one latitude interval.
                // Its inner face is a planar chord of the rendered inner shell.
                // No hull contains the sphere center or bridges the open bore.
                for (int j = 0; j < p.Latitude; ++j)
                {
                    for (int i = 0; i < p.Angular; ++i)
                    {
                        List<Vector3> cloud = new List<Vector3>();
                        for (int k = j; k <= j + 1; ++k)
                        {
                            for (int l = i; l <= i + 1; ++l)
                            {
                                cloud.Add(DomePoint(p, l, k, outer));
                                cloud.Add(DomePoint(p, l, k, inner));
                            }
                        }

                        var hull = ExactHull(cloud) ?? throw new InvalidOperationException("Cannot construct hollow hemisphere wall collider. Increase wall thickness or reduce resolution.");

                        result.Colliders.Add(hull);
                    }
                }
            }
            result.MaterialVolume = m.Volume();
            if (!(result.MaterialVolume > 0.000000001))
            {
                throw new InvalidOperationException("Generated volume is zero.");
            }

            result.BottomNode = center;
            result.TopNode = Vector3.up * (outer * .5f);
            result.BottomDiameter = result.Diameter = 2 * outer;
            result.TopDiameter = 0;
            Vector3 aMid = DomePoint(p, 0, 0, outer), bMid = DomePoint(p, 1, 0, outer), cMid = DomePoint(p, 0, 1, outer);
            result.SurfacePoint = (aMid + bMid + cMid) / 3;
            result.SurfaceNormal = Vector3.Cross(cMid - aMid, bMid - aMid).normalized;
            return result;
        }
        // A frequency-f subdivision of the four upper octahedron faces gives
        // exactly 4*f*f spherical triangles, with a shared equatorial boundary.
        private static List<Vector3[]> GeodesicTriangles(int f)
        {
            List<Vector3[]> tris = new List<Vector3[]>();
            Vector3[] equator = { Vector3.right, Vector3.forward, Vector3.left, Vector3.back };
            for (int q = 0; q < 4; q++)
            {
                Vector3 a = equator[q], b = Vector3.up, c = equator[(q + 1) % 4];
                for (int i = 0; i < f; i++)
                {
                    for (int j = 0; j < f - i; j++)
                    {
                        Vector3 v = GeoPoint(a, b, c, f, i, j), u = GeoPoint(a, b, c, f, i + 1, j), w = GeoPoint(a, b, c, f, i, j + 1);
                        tris.Add(new[] { v, u, w });
                        if (i + j < f - 1)
                        {
                            tris.Add(new[] { u, GeoPoint(a, b, c, f, i + 1, j + 1), w });
                        }
                    }
                }
            }
            return tris;
        }
        private static Vector3 GeoPoint(Vector3 a, Vector3 b, Vector3 c, int f, int i, int j)
        {
            return (a * (f - i - j) + b * i + c * j).normalized;
        }
        private static void Face(PrimitiveMeshData m, Vector3 a, Vector3 b, Vector3 c, bool reverse = false)
        {
            int i = m.Add(a, Vector2.zero);
            m.Add(b, Vector2.right);
            m.Add(c, Vector2.up);
            m.Tri(i, i + 1, i + 2, reverse);
        }
        private static void CurvedFace(PrimitiveMeshData m, Vector3[] dirs, Vector3 center, float radius, bool inner, bool smooth)
        {
            int i = m.Points.Count;
            foreach (var v in dirs)
            {
                int n = m.Add(center + v * radius, Vector2.zero);
                if (smooth)
                {
                    m.NormalOverrides[n] = inner ? -v : v;
                }
            }
            m.Tri(i, i + 1, i + 2, inner);
        }
        // Triangle shell cells use radial prisms, not a convex hull over the
        // entire dome. Shared edges are omitted from the visual wall closures.
        private static void TriangleShell(List<Vector3[]> tris, Vector3 center, float outer, float inner, bool smooth,
            PrimitiveMeshData visual, List<PrimitiveMeshData> colliders)
        {
            Dictionary<Vector3, List<Vector3>> boundary = new Dictionary<Vector3, List<Vector3>>();
            foreach (var t in tris)
            {
                CurvedFace(visual, t, center, outer, false, smooth);
                if (inner > 0)
                {
                    CurvedFace(visual, t, center, inner, true, smooth);
                }

                List<Vector3> cloud = new List<Vector3>();
                foreach (var v in t)
                {
                    cloud.Add(center + v * outer);
                    if (inner > 0)
                    {
                        cloud.Add(center + v * inner);
                    }
                }
                if (inner == 0)
                {
                    cloud.Add(center);
                }

                var hull = ExactHull(cloud) ?? throw new InvalidOperationException("Cannot construct triangular dome collider. Reduce resolution or increase thickness.");

                colliders.Add(hull);
                for (int k = 0; k < 3; k++)
                {
                    Vector3 a = t[k], b = t[(k + 1) % 3];
                    List<Vector3> list;
                    if (boundary.TryGetValue(b, out list) && list.Remove(a))
                    {
                        continue;
                    }

                    if (!boundary.TryGetValue(a, out list))
                    {
                        list = new List<Vector3>();
                        boundary.Add(a, list);
                    }
                    list.Add(b);
                }
            }
            foreach (var edge in boundary)
            {
                foreach (var b in edge.Value)
                {
                    Vector3 a = edge.Key, oa = center + a * outer, ob = center + b * outer, ia = center + a * inner, ib = center + b * inner;
                    Face(visual, ob, oa, ia);
                    if (inner > 0)
                    {
                        Face(visual, ob, ia, ib);
                    }
                }
            }
        }
        private static GeneratedPrimitive BuildGeodesic(PrimitiveParameters p)
        {
            GeneratedPrimitive result = new GeneratedPrimitive();
            float outer = p.OuterRadius;
            var center = Vector3.down * (outer * .5f);
            var tris = GeodesicTriangles(p.GeoFrequency);
            // Geodesic surfaces are deliberately faceted.
            TriangleShell(tris, center, outer, p.HollowHemisphere ? p.Bore : 0, false, result.Visual, result.Colliders);
            if (!p.HollowHemisphere)
            {
                List<Vector3> cloud = new List<Vector3>();
                foreach (var t in tris)
                {
                    foreach (var v in t)
                    {
                        cloud.Add(center + v * outer);
                    }
                }

                if (tris.Count <= 240)
                {
                    var hull = ExactHull(cloud);
                    if (hull != null)
                    {
                        result.Colliders.Clear();
                        result.Colliders.Add(hull);
                    }
                }
            }
            result.MaterialVolume = result.Visual.Volume();
            result.BottomNode = center;
            result.TopNode = Vector3.up * (outer * .5f);
            result.BottomDiameter = result.Diameter = outer * 2;
            result.TopDiameter = 0;
            var t0 = tris[0];
            result.SurfacePoint = center + (t0[0] + t0[1] + t0[2]) * outer / 3;
            result.SurfaceNormal = Vector3.Cross(t0[1] - t0[0], t0[2] - t0[0]).normalized;
            return result;
        }
        private static void AppendMesh(PrimitiveMeshData target, PrimitiveMeshData source, Vector3 shift)
        {
            int start = target.Points.Count;
            for (int i = 0; i < source.Points.Count; i++)
            {
                target.Add(source.Points[i] + shift, source.UV.Count == source.Points.Count ? source.UV[i] : Vector2.zero);
            }

            foreach (int i in source.Indices)
            {
                target.Indices.Add(start + i);
            }

            foreach (var n in source.NormalOverrides)
            {
                target.NormalOverrides[start + n.Key] = n.Value;
            }

            foreach (int[] pair in source.Seams)
            {
                target.Seams.Add(new[] { start + pair[0], start + pair[1] });
            }
        }
        private static GeneratedDoorLeaf FlatLeaf(Vector3[] outline, float thickness, Vector3 pivot, Vector3 inward)
        {
            GeneratedDoorLeaf leaf = new GeneratedDoorLeaf { Pivot = pivot, Axis = Vector3.Cross(inward, Vector3.up).normalized };
            List<Vector3> cloud = new List<Vector3>();
            foreach (var v in outline)
            {
                cloud.Add(v + Vector3.up * thickness / 2);
                cloud.Add(v - Vector3.up * thickness / 2);
            }
            var hull = ExactHull(cloud) ?? throw new InvalidOperationException("Cannot construct door panel.");
            // Duplicate triangle vertices for flat panel normals.
            for (int i = 0; i < hull.Indices.Count; i += 3)
            {
                Face(leaf.Visual, hull.Points[hull.Indices[i]], hull.Points[hull.Indices[i + 1]], hull.Points[hull.Indices[i + 2]]);
            }

            leaf.Colliders.Add(hull);
            return leaf;
        }
        private static Vector3[] RegularOutline(int n, float r)
        {
            Vector3[] a = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float angle = 2 * Mathf.PI * i / n;
                a[i] = r * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            return a;
        }
        private static GeneratedDoorLeaf DomeLeaf(PrimitiveParameters p, int index, int steps)
        {
            int angular = steps * p.Petals;
            float mid = 2 * Mathf.PI * (index + .5f) / p.Petals;
            Vector3 radial = new Vector3(Mathf.Cos(mid), 0, Mathf.Sin(mid)), center = Vector3.down * p.DoorRadius / 2;
            float rimScale = steps % 2 == 0 ? 1f : Mathf.Cos(Mathf.PI / angular);
            GeneratedDoorLeaf leaf = new GeneratedDoorLeaf { Pivot = center + radial * p.DoorRadius * rimScale, Axis = Vector3.Cross(-radial, Vector3.up) };
            List<Vector3[]> tris = new List<Vector3[]>();
            for (int j = 0; j < p.DoorLatitude; j++)
            {
                for (int k = 0; k < steps; k++)
                {
                    int i = index * steps + k;
                    Vector3 a = DomeDirection(i, j, angular, p.DoorLatitude), b = DomeDirection(i, j + 1, angular, p.DoorLatitude),
                        c = DomeDirection(i + 1, j + 1, angular, p.DoorLatitude), d = DomeDirection(i + 1, j, angular, p.DoorLatitude);
                    if (j < p.DoorLatitude - 1)
                    {
                        tris.Add(new[] { a, b, c });
                    }

                    tris.Add(new[] { a, c, d });
                }
            }

            TriangleShell(tris, center, p.DoorRadius, p.DoorRadius - p.DoorThickness, p.Smooth, leaf.Visual, leaf.Colliders);
            return leaf;
        }
        private static GeneratedPrimitive BuildDoor(PrimitiveParameters p)
        {
            GeneratedPrimitive result = new GeneratedPrimitive { DoorAngle = p.DoorAngle, DoorSpeed = p.DoorSpeed };
            float r = p.DoorRadius;
            if (p.Kind == PrimitiveKind.DoorDome)
            {
                int steps = Mathf.CeilToInt(p.DoorAngular / (float)p.Petals);
                result.Leaves.Add(DomeLeaf(p, p.PetalNumber - 1, steps));
            }
            else if (p.CurvedDoor)
            {
                var sector = Build(new PrimitiveParameters { Kind = PrimitiveKind.TubeSector, Height = p.DoorHeight, OuterRadius = r, UseWall = true, Wall = p.DoorThickness, Angular = p.DoorAngular, Start = 0, End = p.Kind == PrimitiveKind.DoorCylinderQuarter ? 90 : 180, Smooth = p.Smooth });
                GeneratedDoorLeaf leaf = new GeneratedDoorLeaf { Pivot = Vector3.right * (r - p.DoorThickness / 2), Axis = Vector3.up };
                AppendMesh(leaf.Visual, sector.Visual, Vector3.zero);
                leaf.Colliders.AddRange(sector.Colliders);
                result.Leaves.Add(leaf);
            }
            else
            {
                int n = p.Kind == PrimitiveKind.DoorTriangle ? 3 : p.Kind == PrimitiveKind.DoorSquare ? 4 : p.Kind == PrimitiveKind.DoorOctagon ? 8 : p.DoorAngular;
                var v = RegularOutline(n, r);
                if (p.Kind == PrimitiveKind.DoorTriangle)
                {
                    if (p.Petals == 2)
                    {
                        var mid = (v[1] + v[2]) / 2;
                        if (p.PetalNumber == 1)
                        {
                            result.Leaves.Add(FlatLeaf(new[] { v[0], v[1], mid }, p.DoorThickness, (v[0] + v[1]) / 2, Vector3.ProjectOnPlane(mid - (v[0] + v[1]) / 2, v[1] - v[0])));
                        }
                        else
                        {
                            result.Leaves.Add(FlatLeaf(new[] { v[0], mid, v[2] }, p.DoorThickness, (v[0] + v[2]) / 2, Vector3.ProjectOnPlane(mid - (v[0] + v[2]) / 2, v[2] - v[0])));
                        }
                    }
                    else
                    {
                        int i = p.PetalNumber - 1;
                        var pivot = (v[i] + v[(i + 1) % 3]) / 2;
                        result.Leaves.Add(FlatLeaf(new[] { Vector3.zero, v[i], v[(i + 1) % 3] }, p.DoorThickness, pivot, -pivot));
                    }
                }
                else
                {
                    var pivot = (v[0] + v[1]) / 2;
                    result.Leaves.Add(FlatLeaf(v, p.DoorThickness, pivot, -pivot));
                }
            }
            // Preview and material volume use the closed position; MU and live
            // registration use leaf-local meshes and matching moving colliders.
            foreach (var leaf in result.Leaves)
            {
                AppendMesh(result.Visual, leaf.Visual, Vector3.zero);
                result.MaterialVolume += leaf.Visual.Volume();
                foreach (var collider in leaf.Colliders)
                {
                    result.Colliders.Add(collider);
                }

                for (int i = 0; i < leaf.Visual.Points.Count; i++)
                {
                    leaf.Visual.Points[i] -= leaf.Pivot;
                }

                foreach (var collider in leaf.Colliders)
                {
                    for (int i = 0; i < collider.Points.Count; i++)
                    {
                        collider.Points[i] -= leaf.Pivot;
                    }
                }
            }
            if (!(result.MaterialVolume > 1e-9))
            {
                throw new InvalidOperationException("Door material volume is zero.");
            }

            float h = p.Kind == PrimitiveKind.DoorDome ? r : p.CurvedDoor ? p.DoorHeight : p.DoorThickness;
            result.BottomNode = Vector3.down * h / 2;
            result.TopNode = Vector3.up * h / 2;
            result.Diameter = result.BottomDiameter = result.TopDiameter = r * 2;
            result.SurfacePoint = result.Leaves[0].Pivot;
            result.SurfaceNormal = p.CurvedDoor ? Vector3.right : Vector3.up;
            return result;
        }
        // Sweep a rectangular cross-section along a yaw/pitch curve. For a
        // single-axis bend the chord correction gives exact circular stations.
        private static Quaternion ArcFrame(PrimitiveParameters p, float t)
        {
            return Quaternion.AngleAxis(p.ArcHorizontal * t, Vector3.up) * Quaternion.AngleAxis(-p.ArcVertical * t, Vector3.right);
        }
        private static bool InRing(Vector3 v, Vector3[] ring)
        {
            foreach (var q in ring)
            {
                if (v.Equals(q))
                {
                    return true;
                }
            }

            return false;
        }
        private static GeneratedPrimitive BuildArc(PrimitiveParameters p)
        {
            int n = p.ArcSegments;
            Vector3[] centers = new Vector3[n + 1];
            Quaternion[] frames = new Quaternion[n + 1];
            Vector3[][] rings = new Vector3[n + 1][];
            float ds = p.ArcLength / n;
            float halfStep = (Mathf.Abs(p.ArcHorizontal) + Mathf.Abs(p.ArcVertical)) * Mathf.Deg2Rad / (2 * n);
            if ((p.ArcHorizontal == 0 || p.ArcVertical == 0) && halfStep > 1e-6f)
            {
                ds *= Mathf.Sin(halfStep) / halfStep;
            }

            for (int i = 0; i <= n; i++)
            {
                frames[i] = ArcFrame(p, i / (float)n);
                if (i > 0)
                {
                    centers[i] = centers[i - 1] + ArcFrame(p, (i - .5f) / n) * Vector3.forward * ds;
                }
            }
            var origin = (centers[0] + centers[n]) * .5f;
            for (int i = 0; i <= n; i++)
            {
                centers[i] -= origin;
                rings[i] = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    rings[i][k] = centers[i] + frames[i] * new Vector3((k == 0 || k == 3 ? -1 : 1) * p.ArcWidth / 2, (k < 2 ? -1 : 1) * p.ArcThickness / 2, 0);
                }
            }
            GeneratedPrimitive result = new GeneratedPrimitive();
            for (int i = 0; i < n; i++)
            {
                List<Vector3> cloud = new List<Vector3>(rings[i]);
                cloud.AddRange(rings[i + 1]);
                var hull = ExactHull(cloud) ?? throw new InvalidOperationException("Cannot construct arc collision section " + (i + 1) + ". Check bend and dimensions.");

                result.Colliders.Add(hull);
                // Render the exact collision hull faces, excluding internal
                // end caps. Adjacent cells share identical boundary rings.
                for (int j = 0; j < hull.Indices.Count; j += 3)
                {
                    Vector3 a = hull.Points[hull.Indices[j]], b = hull.Points[hull.Indices[j + 1]], c = hull.Points[hull.Indices[j + 2]];
                    if (i > 0 && InRing(a, rings[i]) && InRing(b, rings[i]) && InRing(c, rings[i]))
                    {
                        continue;
                    }

                    if (i < n - 1 && InRing(a, rings[i + 1]) && InRing(b, rings[i + 1]) && InRing(c, rings[i + 1]))
                    {
                        continue;
                    }

                    Face(result.Visual, a, b, c);
                }
            }
            result.MaterialVolume = result.Visual.Volume();
            if (!(result.MaterialVolume > 1e-9))
            {
                throw new InvalidOperationException("Arc material volume is zero.");
            }

            result.BottomNode = centers[0];
            result.TopNode = centers[n];
            result.BottomNormal = -(frames[0] * Vector3.forward);
            result.TopNormal = frames[n] * Vector3.forward;
            // A point on an actual hull side face, not an interpolated curved surface.
            int mid = n / 2;
            var surface = result.Colliders[mid];
            for (int j = 0; j < surface.Indices.Count; j += 3)
            {
                Vector3 a = surface.Points[surface.Indices[j]], b = surface.Points[surface.Indices[j + 1]], c = surface.Points[surface.Indices[j + 2]];
                if ((InRing(a, rings[mid]) && InRing(b, rings[mid]) && InRing(c, rings[mid])) || (InRing(a, rings[mid + 1]) && InRing(b, rings[mid + 1]) && InRing(c, rings[mid + 1])))
                {
                    continue;
                }

                result.SurfacePoint = (a + b + c) / 3;
                result.SurfaceNormal = Vector3.Cross(b - a, c - a).normalized;
                break;
            }
            result.Diameter = result.BottomDiameter = result.TopDiameter = Mathf.Max(p.ArcWidth, p.ArcThickness);
            return result;
        }
        internal static GeneratedPrimitive Build(PrimitiveParameters p)
        {
            var result = BuildGeometry(p);
            // A solid exterior is treated as a virtual tank envelope, not a
            // literal empty cavity. For explicit hollow geometry only a closed
            // cavity is usable, and the rendered polygon (not a circle) sets its area.
            if (p.Door || p.HollowHemisphere)
            {
                return result;
            }

            if (p.Tube)
            {
                bool full;
                var outline = Outline(p, out full);
                if (!full || p.OpenBottom || p.OpenTop)
                {
                    return result;
                }

                double twiceArea = 0;
                for (int i = 0; i < outline.Count; ++i)
                {
                    Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                    twiceArea += (double)a.x * b.y - (double)b.x * a.y;
                }
                double bore = p.Bore, clearHeight = p.Height - 2d * (p.OuterRadius - p.Bore);
                result.StorageVolume = Math.Max(0, Math.Abs(twiceArea) * .5 * bore * bore * clearHeight);
                result.StorageDescription = "modeled internal cavity";
            }
            else
            {
                result.StorageVolume = result.MaterialVolume;
                result.StorageDescription = "virtual tank envelope; reserve space using usable volume %";
            }
            return result;
        }
        private static GeneratedPrimitive BuildGeometry(PrimitiveParameters p)
        {
            p.Validate();
            if (p.Door)
            {
                return BuildDoor(p);
            }

            if (p.Arc)
            {
                return BuildArc(p);
            }

            if (p.Hemisphere && p.Geodesic)
            {
                return BuildGeodesic(p);
            }

            if (p.Hemisphere)
            {
                return BuildHemisphere(p);
            }

            bool full;
            var outline = Outline(p, out full);
            int edges = full ? outline.Count : outline.Count - 1;
            var q = RenderOutline(outline, full, p.Horizontal);
            var bands = Bands(p);
            var y = Subdivide(bands, p.Vertical);
            if ((long)(q.Count - 1) * (y.Count - 1) * 8 + q.Count * 16 > 65000)
            {
                throw new ArgumentException("Too many mesh subdivisions; reduce the resolution.");
            }

            GeneratedPrimitive result = new GeneratedPrimitive();
            var m = result.Visual;
            Side(m, p, q, y, false, full);
            float low = p.Tube && !p.OpenBottom ? p.OuterRadius - p.Bore : 0, high = p.Tube && !p.OpenTop ? p.Height - (p.OuterRadius - p.Bore) : p.Height;
            Cap(m, p, q, 0, false, p.Tube && p.OpenBottom);
            Cap(m, p, q, p.Height, true, p.Tube && p.OpenTop);
            if (p.Tube)
            {
                var innerY = y.FindAll(v => v >= low && v <= high);
                Side(m, p, q, innerY, true, full);
                if (!p.OpenBottom)
                {
                    Cap(m, p, q, low, true, false, true);
                }

                if (!p.OpenTop)
                {
                    Cap(m, p, q, high, false, false, true);
                }
            }
            if (!full)
            {
                for (int k = 0; k < y.Count - 1; ++k)
                {
                    bool hole = HoleAt(p, (y[k] + y[k + 1]) / 2, low, high);
                    CutWall(m, p, q[0], y[k], y[k + 1], hole, false);
                    CutWall(m, p, q[q.Count - 1], y[k], y[k + 1], hole, true);
                }
            }
            // Keep a single exact hull for simple convex solids. Never use a
            // sampled hull: it can shrink below the rendered surface.
            if (full && !p.Tube)
            {
                List<Vector3> cloud = new List<Vector3>();
                foreach (float h in bands)
                {
                    foreach (var v in outline)
                    {
                        cloud.Add(Point(p, v, h));
                    }
                }

                var hull = ExactHull(cloud);
                if (hull != null)
                {
                    result.Colliders.Add(hull);
                }
            }
            if (result.Colliders.Count == 0)
            {
                if (edges * (bands.Count - 1) > 256)
                {
                    throw new ArgumentException("Too many convex collider sections; reduce angular resolution.");
                }

                for (int k = 0; k < bands.Count - 1; ++k)
                {
                    for (int i = 0; i < edges; ++i)
                    {
                        List<Vector3> cloud = new List<Vector3>();
                        Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                        bool hole = HoleAt(p, (bands[k] + bands[k + 1]) / 2, low, high);
                        for (int end = 0; end < 2; ++end)
                        {
                            float h = bands[k + end];
                            cloud.Add(Point(p, a, h));
                            cloud.Add(Point(p, b, h));
                            if (hole)
                            {
                                cloud.Add(Point(p, a, h, true));
                                cloud.Add(Point(p, b, h, true));
                            }
                            else
                            {
                                cloud.Add(Center(p, h));
                            }
                        }
                        var hull = ExactHull(cloud) ?? throw new InvalidOperationException("Cannot construct a solid convex collision section. Check dimensions and offsets.");

                        result.Colliders.Add(hull);
                    }
                }
            }
            result.MaterialVolume = m.Volume();
            if (!(result.MaterialVolume > 0.000000001))
            {
                throw new InvalidOperationException("Generated volume is zero.");
            }

            result.BottomNode = Center(p, 0);
            result.TopNode = Center(p, p.Height);
            Vector3 aMid = Point(p, outline[0], p.Height / 2), bMid = Point(p, outline[1], p.Height / 2);
            result.SurfacePoint = (aMid + bMid) / 2;
            result.SurfaceNormal = Vector3.Cross(Point(p, outline[0], p.Height * .51f) - aMid, bMid - aMid).normalized;
            float span = p.Kind == PrimitiveKind.Box ? Mathf.Max(p.Width, p.Depth) : 2;
            result.BottomDiameter = span * Scale(p, 0, false);
            result.TopDiameter = span * Scale(p, p.Height, false);
            result.Diameter = Mathf.Max(result.BottomDiameter, result.TopDiameter);
            return result;
        }
    }
}

namespace PartSculptor
{
    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    internal sealed class ProceduralPartWindow : MonoBehaviour
    {
        private static ProceduralPartWindow instance;
        private bool visible, configOpen, requestedOpen, requestedClose;
        private bool? requestedConfig;
        private Rect window = new Rect(110, 80, 720, 700);
        private Vector2 scroll, configScroll;
        private readonly Dictionary<string, string> fields = new Dictionary<string, string>();
        private readonly PrimitiveParameters p = new PrimitiveParameters();
        private readonly GeneratedFuelConfig fuelConfig = new GeneratedFuelConfig();
        private GeneratedPrimitive preview;
        private string exportPartName = "ProceduralPart", status = "", geometryKey, generatedConfig, draft, savedConfig, savedBaseline, savedGeometryKey;
        private bool failed, instantiating;
        private EditorLogic lockedEditor;
        private const string CompileLock = "PartSculptorGeneratedPartCompile";
        private GeneratedPrimitive pendingPrimitive;
        private string pendingName, pendingConfig;
        private readonly Texture2D[] shapeImages = new Texture2D[Shapes.Length + Doors.Length];
        private float rotation = 35;
        private bool autoRotate;
        private const float AutoRotateDegreesPerSecond = 12f;
        private const int WindowId = 0x514349;
        private static readonly string[] Shapes = { "Box / rounded box", "Polygonal prism", "Polygonal frustum / pyramid", "Cylinder / solid sector", "Circular frustum / cone", "Hollow tube / sector", "Solid hemisphere", "Hollow hemisphere", "Arc (flat / vertical / combined)" };
        private static readonly string[] Doors = { "Circle door", "Triangle petals", "Dome petals", "Square door", "Octagonal door", "Cylinder side (1/4)", "Cylinder side (1/2)" };
        private PrimitiveKind lastShape, lastDoor = PrimitiveKind.DoorCircle;
        private bool? requestedDoors;
        internal static void Open()
        {
            if (instance == null || !HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            VesselInspectorHost.CloseForGenerator();
            instance.requestedOpen = true;
        }
        private void Awake()
        {
            instance = this;
        }
        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            ReleaseCompileLock();
            foreach (var image in shapeImages)
            {
                if (image != null)
                {
                    Destroy(image);
                }
            }
        }
        private void ReleaseCompileLock()
        {
            lockedEditor?.Unlock(CompileLock);

            lockedEditor = null;
        }
        private void Update()
        {
            // Advance once per frame, not once per IMGUI event.
            if (visible && !configOpen && autoRotate && preview != null && !instantiating && pendingPrimitive == null)
            {
                rotation = Mathf.Repeat(rotation + AutoRotateDegreesPerSecond * Time.unscaledDeltaTime, 360f);
            }

            if (pendingPrimitive == null || instantiating)
            {
                return;
            }

            var geometry = pendingPrimitive;
            string partName = pendingName, cfg = pendingConfig;
            pendingPrimitive = null;
            instantiating = true;
            StartCoroutine(InstantiateGenerated(geometry, partName, cfg));
        }
        private IEnumerator InstantiateGenerated(GeneratedPrimitive geometry, string partName, string cfg)
        {
            string destination = null;
            IEnumerator compile = null;
            try
            {
                if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null || EditorLogic.SelectedPart != null)
                {
                    throw new InvalidOperationException("Finish placing the currently held part first.");
                }

                lockedEditor = EditorLogic.fetch;
                lockedEditor.Lock(true, true, true, CompileLock);
                destination = MorphedPartExporter.SaveGeneratedEditorPart(geometry, partName, cfg);
                compile = GeneratedEditorPart.Register(geometry, partName, destination);
            }
            catch (Exception ex)
            {
                status = destination == null ? ex.Message : "Generated part saved to " + destination + ". Live loading failed: " + ex.Message + ". Restart KSP to use it.";
                failed = true;
                instantiating = false;
                ReleaseCompileLock();
                ScaleDebug.RestoreWarning("Generated editor part: " + ex);
            }
            if (compile == null)
            {
                yield break;
            }

            status = "Compiling generated part for editor placement...";
            failed = false;
            // Run only the one-part compiler; never reload the entire database or editor.
            try
            {
                yield return PartLoader.Instance.StartCoroutine(compile);
            }
            finally { ReleaseCompileLock(); instantiating = false; }
            try
            {
                var info = PartLoader.getPartInfoByName(partName.Replace('_', '.')) ?? PartLoader.getPartInfoByName(partName);
                if (info == null || info.partPrefab == null)
                {
                    throw new InvalidOperationException("KSP did not register a usable part prefab.");
                }

                if (info.partPrefab.FindModuleImplementing<ModulePartSculptor>() == null)
                {
                    throw new InvalidOperationException("The generated part prefab is missing ModulePartSculptor.");
                }

                if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null || EditorLogic.SelectedPart != null)
                {
                    throw new InvalidOperationException("The editor is no longer ready to place a part.");
                }

                if (EditorLogic.RootPart == null)
                {
                    EditorLogic.fetch.OnPodSpawn(info);
                }
                else
                {
                    EditorLogic.fetch.SpawnPart(info);
                }

                status = "Created " + partName + " in the editor. Generated part saved to " + destination;
                failed = false;
                requestedClose = true;
            }
            catch (Exception ex)
            {
                status = "Generated part saved to " + destination + ". Placement failed: " + ex.Message + ". Restart KSP to use it.";
                failed = true;
                ScaleDebug.RestoreWarning("Generated editor placement: " + ex);
            }
            finally { instantiating = false; }
        }
        private void OnGUI()
        {
            if (!HighLogic.LoadedSceneIsEditor)
            {
                return;
            }

            if (Event.current.type == EventType.Layout)
            {
                if (requestedDoors.HasValue)
                {
                    if (requestedDoors.Value && !p.Door)
                    {
                        lastShape = p.Kind;
                        p.Kind = lastDoor;
                    }
                    if (!requestedDoors.Value && p.Door)
                    {
                        lastDoor = p.Kind;
                        p.Kind = lastShape;
                    }
                    requestedDoors = null;
                }
                if (requestedOpen)
                {
                    if (fields.Count == 0)
                    {
                        try
                        {
                            exportPartName = PartExportPaths.SuggestName(null, PartExportKind.Generated);
                        }
                        catch (Exception ex) { status = ex.Message; failed = true; }
                    }
                    visible = true;
                    requestedOpen = false;
                }
                if (requestedClose)
                {
                    visible = false;
                    requestedClose = false;
                    configOpen = false;
                    requestedConfig = null;
                    fuelConfig.CancelPicker();
                }
                if (requestedConfig.HasValue)
                {
                    configOpen = requestedConfig.Value;
                    requestedConfig = null;
                }
            }
            if (!visible)
            {
                return;
            }

            window.width = Mathf.Min(720, Mathf.Max(100, Screen.width - 16));
            window.height = Mathf.Min(740, Mathf.Max(100, Screen.height - 16));
            window.x = Mathf.Clamp(window.x, 0, Screen.width - window.width);
            window.y = Mathf.Clamp(window.y, 0, Screen.height - window.height);
            var old = GUI.skin;
            try
            {
                GUI.skin = ScaleUserSettings.WindowSkin(old);
                window = ClickThruBlocker.GUIWindow(WindowId, window, Draw, "PartSculptor - Procedural part generator");
            }
            finally { GUI.skin = old; }
        }
        private string Field(string label, string initial, bool enabled = true)
        {
            string s;
            if (!fields.TryGetValue(label, out s))
            {
                s = initial;
            }

            bool old = GUI.enabled;
            GUI.enabled = old && enabled;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(208));
                s = GUILayout.TextField(s, GUILayout.Width(90));
            }
            GUI.enabled = old;
            fields[label] = s;
            return s;
        }
        private float Float(string label, float value, bool enabled = true)
        {
            string s = Field(label, value.ToString("R", CultureInfo.InvariantCulture), enabled);
            return enabled ? (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : float.NaN) : value;
        }
        private int Int(string label, int value, bool enabled = true)
        {
            string s = Field(label, value.ToString(CultureInfo.InvariantCulture), enabled);
            return enabled ? (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : 0) : value;
        }
        private bool Toggle(bool value, string label, bool enabled = true)
        {
            bool old = GUI.enabled;
            GUI.enabled = old && enabled;
            bool next = GUILayout.Toggle(value, label);
            GUI.enabled = old;
            return enabled ? next : value;
        }
        private string Key()
        {
            StringBuilder s = new StringBuilder();
            s.Append((int)p.Kind).Append('|').Append(p.UseWall).Append('|').Append(p.OpenBottom).Append('|').Append(p.OpenTop).Append('|').Append(p.Smooth).Append('|').Append(p.Geodesic).Append('|').Append(p.GeoFrequency);
            foreach (var v in fields)
            {
                s.Append('|').Append(v.Key).Append('=').Append(v.Value);
            }

            return s.ToString();
        }
        private void Refresh()
        {
            string key = Key();
            if (key == geometryKey)
            {
                return;
            }

            geometryKey = key;
            preview = null;
            try
            {
                preview = ProceduralPartGenerator.Build(p);
                status = "";
                failed = false;
            }
            catch (Exception ex) { status = ex.Message; failed = true; }
        }
        private string ConfigText()
        {
            return preview == null
                ? throw new InvalidOperationException("Generate valid geometry first.")
                : MorphedPartExporter.BuildGeneratedConfigText(preview, exportPartName, fuelConfig);
        }

        private float shapeHeight = 60;

        private void Draw(int id)
        {
            var wrap = Styles.labelWrap;
            var error = Styles.errorStyle;

            fuelConfig.ApplyPendingChanges();
            if (fuelConfig.PickerOpen)
            {
                fuelConfig.DrawPicker(window, wrap);
                GUI.DragWindow();
                return;
            }
            if (configOpen)
            {
                GUI.Label(new Rect(12, 25, window.width - 24, 28), global::KSP.Localization.Localizer.Format("#PartSculptor_Edit_generated_part_cfg_b"), Styles.internalOverwriteWordWrap);
                GUILayout.BeginArea(new Rect(12, 55, window.width - 24, window.height - 110));
                configScroll = GUILayout.BeginScrollView(configScroll);
                draft = GUILayout.TextArea(draft, GUILayout.ExpandHeight(true));
                GUILayout.EndScrollView();
                GUILayout.Label(status ?? "", failed ? error : Styles.internalOverwriteWordWrap);
                GUILayout.EndArea();
                float w = (window.width - 40) / 3, y = window.height - 42;
                if (GUI.Button(new Rect(10, y, w, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Reset_to_generated")))
                {
                    draft = generatedConfig;
                    status = "";
                }
                if (GUI.Button(new Rect(20 + w, y, w, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Save")))
                {
                    try
                    {
                        GeneratedPartValidator.Validate(draft, exportPartName);
                        fuelConfig.ValidatePreview(draft, generatedConfig);
                        draft = MorphedPartExporter.StripExcludedExportModules(draft);
                        savedConfig = draft;
                        savedBaseline = generatedConfig;
                        savedGeometryKey = geometryKey;
                        requestedConfig = false;
                        status = "Config edits saved.";
                        failed = false;
                    }
                    catch (Exception ex) { status = ex.Message; failed = true; }
                }
                if (GUI.Button(new Rect(30 + 2 * w, y, w, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Cancel")) | WindowCloseButton.Draw(window))
                {
                    requestedConfig = false;
                    status = "";
                    failed = false;
                }
                GUI.DragWindow();
                return;
            }
            bool formEnabled = GUI.enabled;
            GUI.enabled = formEnabled && !instantiating && pendingPrimitive == null;
            GUILayout.BeginArea(new Rect(12, 27, window.width - 24, window.height - 75));
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Generate_a_new_structural"), wrap);
            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_New_part_name_letters_dig"));
            exportPartName = GUILayout.TextField(exportPartName, 80);

            using (new GUILayout.HorizontalScope())
            {
                Log.Info("shapeHeight = " + shapeHeight);
                bool doors = p.Door;
                if (GUILayout.Toggle(!doors, global::KSP.Localization.Localizer.Format("#PartSculptor_Shapes"), GUI.skin.button, GUILayout.Width((window.width - shapeHeight) / 2 - 32)) && doors)
                {
                    requestedDoors = false;
                }

                if (GUILayout.Toggle(doors, global::KSP.Localization.Localizer.Format("#PartSculptor_Doors"), GUI.skin.button, GUILayout.Width((window.width - shapeHeight) / 2 - 32)) && !doors)
                {
                    requestedDoors = true;
                }
            }
            GUILayout.Space(10);
            using (new GUILayout.HorizontalScope())
            {
                float rowHeight = 0;
                using (new GUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
                {
                    // Size both the grid and the illustration from the same button rows.
                    rowHeight = Mathf.Max(22, GUI.skin.button.CalcHeight(new GUIContent(global::KSP.Localization.Localizer.Format("#PartSculptor_Polygonal_frustum_pyramid")), window.width / 3));
                    int shapeRows = (Shapes.Length + 1) / 2;
                    if (p.Door)
                    {
                        shapeRows = (Doors.Length + 1) / 2;
                    }

                    shapeHeight = shapeRows * rowHeight + (shapeRows - 1) * Mathf.Max(GUI.skin.button.margin.top, GUI.skin.button.margin.bottom);
                    Log.Info("shapeHeight = " + shapeHeight + ", rowHeight = " + rowHeight);
                    p.Kind = p.Door
                        ? (PrimitiveKind)((int)PrimitiveKind.DoorCircle + GUILayout.SelectionGrid((int)p.Kind - (int)PrimitiveKind.DoorCircle, Doors, 2, GUILayout.Height(shapeHeight)))
                        : (PrimitiveKind)GUILayout.SelectionGrid((int)p.Kind, Shapes, 2, GUILayout.Height(shapeHeight));
                }
                var thumbnail = GUILayoutUtility.GetRect(shapeHeight, shapeHeight, GUILayout.Width(shapeHeight), GUILayout.Height(shapeHeight));
                if (Event.current.type == EventType.Repaint)
                {
                    DrawShapeThumbnail(thumbnail);
                }
            }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Wireframe_preview"));
                GUILayout.FlexibleSpace();
                autoRotate = GUILayout.Toggle(autoRotate, global::KSP.Localization.Localizer.Format("#PartSculptor_Auto_rotate"));
            }
            bool rotationEnabled = GUI.enabled;
            GUI.enabled = rotationEnabled && !autoRotate;
            rotation = GUILayout.HorizontalSlider(rotation, 0, 360);
            GUI.enabled = rotationEnabled;
            var view = GUILayoutUtility.GetRect(100, 200, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                DrawWireframe(view);
            }

            GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Instantiate_in_editor_cre"), wrap);
            if (p.Door)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Door_parameters"), GUI.skin.box);
                p.DoorRadius = Float("Door circumradius / outer radius", p.DoorRadius);
                p.DoorThickness = Float("Door thickness", p.DoorThickness);
                p.DoorHeight = Float("Door height", p.DoorHeight, p.CurvedDoor);
                p.Petals = Int("Petals (2 or 3)", p.Petals, p.Kind == PrimitiveKind.DoorTriangle || p.Kind == PrimitiveKind.DoorDome);
                p.PetalNumber = Int("Petal number to generate", p.PetalNumber, p.Kind == PrimitiveKind.DoorTriangle || p.Kind == PrimitiveKind.DoorDome);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Only_one_petal_is_generat"), wrap);
                p.DoorAngular = Int("Door angular resolution", p.DoorAngular, p.Kind == PrimitiveKind.DoorCircle || p.Kind == PrimitiveKind.DoorDome || p.CurvedDoor);
                p.DoorLatitude = Int("Door latitude subdivisions", p.DoorLatitude, p.Kind == PrimitiveKind.DoorDome);
                p.DoorAngle = Float("Opening angle", p.DoorAngle);
                p.DoorSpeed = Float("Opening speed (degrees/sec)", p.DoorSpeed);
                p.Smooth = Toggle(p.Smooth, "Smooth curved surfaces", p.Kind == PrimitiveKind.DoorDome || p.CurvedDoor);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Doors_use_moving_model_co"), wrap);
            }
            else if (p.Arc)
            {
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Arc_parameters"), GUI.skin.box);
                p.ArcLength = Float("Arc centerline length (m)", p.ArcLength);
                p.ArcWidth = Float("Arc width (m)", p.ArcWidth);
                p.ArcThickness = Float("Arc thickness (m)", p.ArcThickness);
                p.ArcHorizontal = Float("Horizontal bend (degrees)", p.ArcHorizontal);
                p.ArcVertical = Float("Vertical bend (degrees)", p.ArcVertical);
                p.ArcSegments = Int("Arc segments", p.ArcSegments);
                GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Horizontal_bend_only_flat"), wrap);
            }
            else
            {
                bool box = p.Kind == PrimitiveKind.Box, dome = p.Hemisphere, hollow = p.Tube || p.HollowHemisphere;
                p.Width = Float("Width", p.Width, box);
                p.Height = Float("Height", p.Height, !dome);
                p.Depth = Float("Depth", p.Depth, box);
                p.Sides = Int("Number of sides", p.Sides, !dome && !box && !p.Circular);
                p.BottomRadius = Float("Bottom / prism radius", p.BottomRadius, !dome && !box && !p.Tube);
                p.TopRadius = Float("Top radius", p.TopRadius, p.Frustum);
                p.OuterRadius = Float("Outer radius", p.OuterRadius, p.Tube || dome);
                p.UseWall = Toggle(p.UseWall, "Specify wall thickness instead of inner radius", hollow);
                p.InnerRadius = Float("Inner radius", p.InnerRadius, hollow && !p.UseWall);
                p.Wall = Float("Wall thickness", p.Wall, hollow && p.UseWall);
                p.Corner = Float("Corner radius", p.Corner, box);
                p.Chamfer = Float("End chamfer size", p.Chamfer, !dome && !p.Tube);
                p.Angular = Int("Angular resolution (per 360°)", p.Angular, (dome && !p.Geodesic) || p.Circular || (box && p.Corner > 0));
                p.Vertical = Int("Vertical subdivisions per band", p.Vertical, !dome);
                p.Horizontal = Int("Horizontal subdivisions per edge", p.Horizontal, !dome);
                p.Latitude = Int("Latitude subdivisions (equator to pole)", p.Latitude, dome && !p.Geodesic);
                if (dome)
                {
                    p.Geodesic = Toggle(p.Geodesic, "Geodesic dome (triangular facets)");
                    bool canSelect = GUI.enabled;
                    GUI.enabled = canSelect && p.Geodesic;
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Geodesic_triangles_per_cu"));
                    p.GeoFrequency = 1 + GUILayout.SelectionGrid(p.GeoFrequency - 1, new[] { "4", "16", "36", "64", "100", "144", "196", "256" }, 4);
                    GUI.enabled = canSelect;
                    GUILayout.Label("Curved surface triangles: " + (4L * p.GeoFrequency * p.GeoFrequency) + " (per shell surface; caps excluded)", wrap);
                }
                if (dome)
                {
                    GUILayout.Label(global::KSP.Localization.Localizer.Format("#PartSculptor_Hemisphere_height_equals_"), wrap);
                }

                p.Start = Float("Start angle", p.Start, p.Circular);
                p.End = Float("End angle", p.End, p.Circular);
                p.BottomX = Float("Bottom X offset", p.BottomX, !dome);
                p.BottomZ = Float("Bottom Z offset", p.BottomZ, !dome);
                p.TopX = Float("Top X offset", p.TopX, !dome);
                p.TopZ = Float("Top Z offset", p.TopZ, !dome);
                p.OpenBottom = Toggle(p.OpenBottom, "Open bottom (hollow shapes)", p.Tube);
                p.OpenTop = Toggle(p.OpenTop, "Open top (hollow shapes)", p.Tube);
                p.Smooth = Toggle(p.Smooth, "Smooth shading (off = faceted)", !dome || !p.Geodesic);
            }
            // Rebuild only when parameter text changes, never every GUI repaint.
            if (Event.current.type == EventType.Layout)
            {
                Refresh();
            }

            GUILayout.Label(preview == null ? global::KSP.Localization.Localizer.Format("#PartSculptor_No_valid_geometry") : string.Format(CultureInfo.InvariantCulture, "Solid material volume: {0:F4} m³   |   Triangles: {1}   |   Convex colliders: {2}", preview.MaterialVolume, preview.Visual.Indices.Count / 3, preview.Colliders.Count), wrap);
            fuelConfig.Draw(preview, wrap, error);
            string nameError = PartExportPaths.NameError(exportPartName);
            GUILayout.Label(nameError ?? "", error);
            GUILayout.Label(savedConfig != null ? global::KSP.Localization.Localizer.Format("#PartSculptor_Saved_config_edits_exist_") : "", wrap);
            GUILayout.Label(status ?? "", failed ? error : wrap);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.enabled = formEnabled;
            float buttonWidth = (window.width - 40) / 3, bottom = window.height - 42;
            bool old = GUI.enabled;
            GUI.enabled = old && !instantiating && pendingPrimitive == null && preview != null && nameError == null;
            if (GUI.Button(new Rect(10, bottom, buttonWidth, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Preview_edit_config")))
            {
                try
                {
                    Refresh();
                    generatedConfig = ConfigText();
                    draft = savedConfig ?? generatedConfig;
                    requestedConfig = true;
                    configScroll = Vector2.zero;
                    status = savedConfig != null && (savedBaseline != generatedConfig || savedGeometryKey != geometryKey) ? "Parameters changed: reset to generated or review all values." : "";
                    failed = false;
                }
                catch (Exception ex) { status = ex.Message; failed = true; }
            }
            if (GUI.Button(new Rect(20 + buttonWidth, bottom, buttonWidth, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Instantiate_in_editor")))
            {
                try
                {
                    Refresh();
                    string cfg = ConfigText();
                    if (savedConfig != null && (savedBaseline != cfg || savedGeometryKey != geometryKey))
                    {
                        throw new InvalidOperationException("Saved config is stale. Review it again before instantiation.");
                    }

                    if (EditorLogic.fetch == null || EditorLogic.SelectedPart != null)
                    {
                        throw new InvalidOperationException("Finish placing the currently held part first.");
                    }

                    fuelConfig.ValidatePreview(savedConfig ?? cfg, cfg);
                    pendingPrimitive = preview;
                    pendingName = exportPartName;
                    pendingConfig = savedConfig ?? cfg;
                    status = "Preparing editor part...";
                    failed = false;
                }
                catch (Exception ex) { status = ex.Message; failed = true; ScaleDebug.RestoreWarning("Generated editor part: " + ex); }
                scroll.y = float.MaxValue;
            }
            GUI.enabled = old && !instantiating && pendingPrimitive == null;
            if (GUI.Button(new Rect(30 + 2 * buttonWidth, bottom, buttonWidth, 32), global::KSP.Localization.Localizer.Format("#PartSculptor_Close")) | WindowCloseButton.Draw(window))
            {
                requestedClose = true;
            }

            GUI.enabled = old;
            GUI.DragWindow();
        }
        private void DrawShapeThumbnail(Rect rect)
        {
            int kind = (int)p.Kind;
            if (shapeImages[kind] == null)
            {
                try
                {
                    shapeImages[kind] = MakeShapeThumbnail(p.Kind);
                }
                catch (Exception ex) { ScaleDebug.RestoreWarning("Shape thumbnail: " + ex); return; }
            }
            GUI.DrawTexture(rect, shapeImages[kind], ScaleMode.ScaleToFit);
        }
        private static Texture2D MakeShapeThumbnail(PrimitiveKind kind)
        {
            const int size = 128;
            PrimitiveParameters example = new PrimitiveParameters { Kind = kind, Height = 1.6f, Sides = 5, Angular = 24, Corner = kind == PrimitiveKind.Box ? .12f : 0f };
            var m = ProceduralPartGenerator.Build(example).Visual;
            Vector3[] rotated = new Vector3[m.Points.Count];
            Quaternion view = Quaternion.Euler(kind == PrimitiveKind.HollowHemisphere ? 40 : 25, 35, 0);
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < rotated.Length; i++)
            {
                var v = view * m.Points[i];
                rotated[i] = v;
                Vector2 xy = new Vector2(v.x, v.y);
                lo = Vector2.Min(lo, xy);
                hi = Vector2.Max(hi, xy);
            }
            float scale = 108 / Mathf.Max(.001f, Mathf.Max(hi.x - lo.x, hi.y - lo.y));
            var center = (lo + hi) * .5f;
            Vector2[] projected = new Vector2[rotated.Length];
            for (int i = 0; i < projected.Length; i++)
            {
                projected[i] = new Vector2(64, 64) + (new Vector2(rotated[i].x, rotated[i].y) - center) * scale;
            }

            Color32[] pixels = new Color32[size * size];
            float[] depth = new float[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(23, 27, 34, 255);
                depth[i] = float.PositiveInfinity;
            }
            var light = new Vector3(-.45f, .75f, -1).normalized;
            for (int i = 0; i < m.Indices.Count; i += 3)
            {
                int ia = m.Indices[i], ib = m.Indices[i + 1], ic = m.Indices[i + 2];
                Vector2 a = projected[ia], b = projected[ib], c = projected[ic];
                float det = Cross2(b - a, c - a);
                if (Mathf.Abs(det) < .0001f)
                {
                    continue;
                }

                var normal = Vector3.Cross(rotated[ib] - rotated[ia], rotated[ic] - rotated[ia]).normalized;
                byte shade = (byte)Mathf.Clamp(Mathf.RoundToInt(104 + 115 * Mathf.Max(0, Vector3.Dot(normal, light))), 0, 255);
                Color32 color = new Color32(shade, shade, shade, 255);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)))), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)))), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var q = new Vector2(x + .5f, y + .5f) - a;
                        float u = Cross2(q, c - a) / det, v = Cross2(b - a, q) / det, w = 1 - u - v;
                        if (u < 0 || v < 0 || w < 0)
                        {
                            continue;
                        }

                        float z = w * rotated[ia].z + u * rotated[ib].z + v * rotated[ic].z;
                        int index = y * size + x;
                        if (z < depth[index])
                        {
                            depth[index] = z;
                            pixels[index] = color;
                        }
                    }
                }
            }
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PartSculptor shape " + kind
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
        private static float Cross2(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }
        private void DrawWireframe(Rect rect)
        {
            var old = GUI.color;
            GUI.color = new Color(.08f, .1f, .13f, 1);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
            if (preview == null)
            {
                return;
            }

            var m = preview.Visual;
            Quaternion q = Quaternion.Euler(22, rotation, 0);
            Vector2[] pts = new Vector2[m.Points.Count];
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < pts.Length; ++i)
            {
                var v = q * m.Points[i];
                pts[i] = new Vector2(v.x, -v.y);
                lo = Vector2.Min(lo, pts[i]);
                hi = Vector2.Max(hi, pts[i]);
            }
            float scale = Mathf.Min((rect.width - 20) / Mathf.Max(.001f, hi.x - lo.x), (rect.height - 20) / Mathf.Max(.001f, hi.y - lo.y));
            var center = (lo + hi) / 2;
            for (int i = 0; i < pts.Length; ++i)
            {
                pts[i] = rect.center + (pts[i] - center) * scale;
            }

            int step = Math.Max(1, (m.Indices.Count / 3 + 749) / 750) * 3;
            GUI.color = new Color(.45f, .8f, 1, .7f);
            var matrix = GUI.matrix;
            try
            {
                for (int i = 0; i < m.Indices.Count; i += step)
                {
                    Vector2 a = pts[m.Indices[i]], b = pts[m.Indices[i + 1]], c = pts[m.Indices[i + 2]];
                    Line(a, b, matrix);
                    Line(b, c, matrix);
                    Line(c, a, matrix);
                }
            }
            finally { GUI.matrix = matrix; GUI.color = old; }
        }
        private static void Line(Vector2 a, Vector2 b, Matrix4x4 matrix)
        {
            GUI.matrix = matrix;
            var d = b - a;
            if (d.sqrMagnitude < .01f)
            {
                return;
            }

            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y, d.magnitude, 1), Texture2D.whiteTexture);
        }
    }

    // KSP's per-part compilation is internal. Resolve only its known 1.12
    // signature, and fail without touching the full database on other versions.
    internal static class GeneratedEditorPart
    {
        private static bool SameDirectory(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
            {
                return false;
            }

            var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), comparison);
        }

        // Resolve existing directories by physical identity and URL, not by a
        // relative CreateDirectory call (its identifier handling is internal).
        // The stock directory scanner constructor takes a real DirectoryInfo.
        private static UrlDir CreatePhysicalChild(UrlDir parent, string path)
        {
            var constructor = typeof(UrlDir).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(UrlDir), typeof(DirectoryInfo) }, null);
            return constructor == null
                ? throw new NotSupportedException("KSP does not expose the expected physical UrlDir constructor.")
                : (UrlDir)constructor.Invoke(new object[] { parent, new DirectoryInfo(path) });
        }

        private static string DescribeDirectory(UrlDir directory)
        {
            return directory == null
                ? "<null>"
                : "name='" + directory.name + "' url='" + directory.url + "' path='" + directory.path +
                "' parentUrl='" + (directory.parent == null ? "<null>" : directory.parent.url) + "'";
        }

        internal static UrlDir ResolveGeneratedDirectory(UrlDir root, string url, string destination)
        {
            string gameData = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData"));
            UrlDir current = null;
            if (root != null)
            {
                foreach (var candidate in root.AllDirectories)
                {
                    if (candidate != null && candidate.type == UrlDir.DirectoryType.GameData &&
                        candidate.url == "" && SameDirectory(candidate.path, gameData))
                    {
                        current = candidate;
                        break;
                    }
                }
            }
            if (current == null)
            {
                throw new InvalidOperationException("Cannot find the physical GameData directory in KSP's database: " + gameData);
            }

            string expectedPath = gameData, expectedUrl = "";
            foreach (string segment in url.Split('/'))
            {
                if (string.IsNullOrEmpty(segment) || segment == "." || segment == ".." || segment.IndexOf('\\') >= 0)
                {
                    throw new InvalidOperationException("Invalid generated directory segment: " + segment);
                }

                expectedPath = Path.Combine(expectedPath, segment);
                expectedUrl = expectedUrl.Length == 0 ? segment : expectedUrl + "/" + segment;
                if (!Directory.Exists(expectedPath))
                {
                    throw new DirectoryNotFoundException(expectedPath);
                }

                UrlDir next = null;
                foreach (var child in current.children)
                {
                    if (child != null && (child.url == expectedUrl || SameDirectory(child.path, expectedPath)))
                    {
                        next = child;
                        break;
                    }
                }
                bool created = next == null;
                if (created)
                {
                    if (string.IsNullOrEmpty(current.path))
                    {
                        throw new InvalidOperationException("Generated directory parent has no physical path: " + current.url);
                    }

                    next = CreatePhysicalChild(current, expectedPath);
                }
                if (next == null || next.parent != current || next.url != expectedUrl || !SameDirectory(next.path, expectedPath))
                {
                    if (created && next != null)
                    {
                        current.children.Remove(next);
                    }

                    throw new InvalidOperationException("Unexpected GameDatabase directory: expected url='" + expectedUrl +
                        "' path='" + expectedPath + "' parent=" + DescribeDirectory(current) + "; actual=" + DescribeDirectory(next) +
                        "; parentMatches=" + (next != null && next.parent == current) +
                        " urlMatches=" + (next != null && next.url == expectedUrl) +
                        " pathMatches=" + (next != null && SameDirectory(next.path, expectedPath)));
                }
                // Some implementations register the child while scanning; do
                // not add a second reference if that has already happened.
                if (!current.children.Contains(next))
                {
                    current.children.Add(next);
                }

                ScaleDebug.Write("Generated editor directory segment: " + DescribeDirectory(next) + " created=" + created);
                current = next;
            }
            if (!SameDirectory(current.path, destination))
            {
                throw new InvalidOperationException("Generated database directory does not match saved assets: expected '" + destination + "'; actual " + DescribeDirectory(current));
            }

            ScaleDebug.Write("Generated editor directory: url=" + current.url + " path=" + current.path);
            return current;
        }

        // The physical directory constructor may already have scanned model.mu
        // and part.cfg. Reuse those UrlFiles instead of inserting duplicates.
        internal static UrlDir.UrlFile FindOrCreateFile(UrlDir dir, string url, string path)
        {
            foreach (var file in dir.files)
            {
                if (file != null && file.url == url)
                {
                    return file;
                }
            }

            return new UrlDir.UrlFile(dir, new FileInfo(path));
        }

        internal static IEnumerator Register(GeneratedPrimitive geometry, string name, string destination)
        {
            var loader = PartLoader.Instance;
            var db = GameDatabase.Instance;
            if (loader == null || db == null || !loader.IsReady())
            {
                throw new InvalidOperationException("Part loader is not ready.");
            }

            var compile = typeof(PartLoader).GetMethod("CompileParts", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(UrlDir.UrlConfig[]) }, null);
            if (compile == null || !typeof(IEnumerator).IsAssignableFrom(compile.ReturnType))
            {
                throw new NotSupportedException("This KSP version does not expose the expected single-part compiler.");
            }

            string url = PartExportPaths.GeneratedPartsDirectory + "/" + name;
            if (db.ExistsModel(url + "/model"))
            {
                throw new InvalidOperationException("Generated model is already registered.");
            }

            ConfigNode root = ConfigNode.Load(Path.Combine(destination, "part.cfg"));
            var config = (root == null ? null : (root.name == "PART" ? root : root.GetNode("PART"))) ?? throw new InvalidOperationException("Cannot load generated config.");

            var dir = ResolveGeneratedDirectory(db.root, url, destination);
            var modelFile = FindOrCreateFile(dir, url + "/model", Path.Combine(destination, "model.mu"));
            var configFile = FindOrCreateFile(dir, url + "/part", Path.Combine(destination, "part.cfg"));
            if (modelFile.url != url + "/model" || configFile.url != url + "/part")
            {
                throw new InvalidOperationException("Unexpected GameDatabase URL for generated part.");
            }

            bool addedConfigFile = !dir.files.Contains(configFile), addedModelFile = !dir.files.Contains(modelFile);
            GameObject model = null;
            Material material = null;
            Texture2D texture = null;
            List<Mesh> meshes = new List<Mesh>();
            try
            {
                var shader = Shader.Find("KSP/Diffuse") ?? throw new InvalidOperationException("KSP/Diffuse shader is unavailable.");

                texture = new Texture2D(2, 2, TextureFormat.RGB24, false)
                {
                    name = url + "/generated"
                };
                Color grey = new Color(.74f, .74f, .74f, 1);
                texture.SetPixels(new[] { grey, grey, grey, grey });
                texture.Apply();
                material = new Material(shader) { name = "Generated diffuse", mainTexture = texture };
                model = new GameObject(url + "/model");
                model.SetActive(false);
                if (geometry.Leaves.Count > 0)
                {
                    int leafIndex = 0;
                    foreach (var leaf in geometry.Leaves)
                    {
                        GameObject hinge = new GameObject("door_leaf_" + leafIndex++);
                        hinge.transform.SetParent(model.transform, false);
                        hinge.transform.localPosition = leaf.Pivot;
                        GameObject face = new GameObject("generated_surface");
                        face.transform.SetParent(hinge.transform, false);
                        Mesh leafMesh = leaf.Visual.ToMesh(true);
                        meshes.Add(leafMesh);
                        face.AddComponent<MeshFilter>().sharedMesh = leafMesh;
                        face.AddComponent<MeshRenderer>().sharedMaterial = material;
                        int ci = 0;
                        foreach (var section in leaf.Colliders)
                        {
                            GameObject child = new GameObject("COL_" + ci++);
                            child.transform.SetParent(hinge.transform, false);
                            Mesh mesh = section.ToMesh(false);
                            meshes.Add(mesh);
                            var collider = child.AddComponent<MeshCollider>();
                            collider.convex = true;
                            collider.sharedMesh = mesh;
                        }
                    }
                }
                else
                {
                    GameObject surface = new GameObject("generated_surface");
                    surface.transform.SetParent(model.transform, false);
                    Mesh visual = geometry.Visual.ToMesh(true);
                    meshes.Add(visual);
                    surface.AddComponent<MeshFilter>().sharedMesh = visual;
                    surface.AddComponent<MeshRenderer>().sharedMaterial = material;
                    int index = 0;
                    foreach (var section in geometry.Colliders)
                    {
                        GameObject child = new GameObject("COL_" + index++);
                        child.transform.SetParent(model.transform, false);
                        Mesh mesh = section.ToMesh(false);
                        meshes.Add(mesh);
                        var collider = child.AddComponent<MeshCollider>();
                        collider.convex = true;
                        collider.sharedMesh = mesh;
                    }
                }
                UnityEngine.Object.DontDestroyOnLoad(model);
                UnityEngine.Object.DontDestroyOnLoad(material);
                UnityEngine.Object.DontDestroyOnLoad(texture);
                foreach (var mesh in meshes)
                {
                    UnityEngine.Object.DontDestroyOnLoad(mesh);
                }
                // UrlFile's constructor may parse the CFG automatically. Only add
                // the PART if it has not already been loaded by the scanner.
                if (configFile.configs.Count == 0)
                {
                    configFile.AddConfig(config);
                }

                if (configFile.configs.Count != 1 || configFile.configs[0].config == null ||
                    configFile.configs[0].config.name != "PART" || configFile.configs[0].config.GetValue("name") != name)
                {
                    throw new InvalidOperationException("Unexpected generated PART config at " + configFile.url);
                }

                if (addedConfigFile)
                {
                    dir.files.Add(configFile);
                }

                if (addedModelFile)
                {
                    dir.files.Add(modelFile);
                }

                db.databaseModel.Add(model);
                db.databaseModelFiles.Add(modelFile);
                if (!db.ExistsModel(url + "/model"))
                {
                    throw new InvalidOperationException("The model registry did not recognize the new model URL.");
                }

                var source = configFile.configs[0];
                // The new localization file will be registered on restart; resolve its values for immediate use.
                foreach (string field in new[] { "title", "description" })
                {
                    source.config.SetValue(field, PartExportLocalization.ResolveExportLocalization(destination, source.config.GetValue(field)), true);
                }

                GeneratedFuelConfig.ResolveForLiveCompile(source.config);
                // Live compilation bypasses ModuleManager; keep the disk config conditional.
                const string organizerNode = "VABORGANIZER:NEEDS[VABOrganizer]";
                bool organizerInstalled = false;
                foreach (var assembly in AssemblyLoader.loadedAssemblies)
                {
                    if (assembly.assembly != null && string.Equals(assembly.assembly.GetName().Name, "VABOrganizer", StringComparison.OrdinalIgnoreCase))
                    {
                        organizerInstalled = true;
                        break;
                    }
                }

                var organizerNodes = source.config.GetNodes(organizerNode);
                source.config.RemoveNodes(organizerNode);
                if (organizerInstalled)
                {
                    foreach (var node in organizerNodes)
                    {
                        node.name = "VABORGANIZER";
                        source.config.AddNode(node);
                    }
                }

                IEnumerator work = compile.Invoke(loader, new object[] { new[] { source } }) as IEnumerator;
                return work ?? throw new InvalidOperationException("The part compiler did not return a coroutine.");
            }
            catch
            {
                db.databaseModel.Remove(model);
                db.databaseModelFiles.Remove(modelFile);
                if (addedConfigFile)
                {
                    dir.files.Remove(configFile);
                }

                if (addedModelFile)
                {
                    dir.files.Remove(modelFile);
                }

                if (model != null)
                {
                    UnityEngine.Object.Destroy(model);
                }

                if (material != null)
                {
                    UnityEngine.Object.Destroy(material);
                }

                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }

                foreach (var mesh in meshes)
                {
                    UnityEngine.Object.Destroy(mesh);
                }

                throw;
            }
        }
    }

    // Generated doors have no animation clip dependency; the closed pose is
    // baked into the MU. The same leaf transforms own both mesh and collider.
    public class ModulePartSculptorDoor : PartModule
    {
        [KSPField] public string hingeAxes = "";
        [KSPField] public float openingAngle = 90f;
        [KSPField] public float openingSpeed = 45f;
        [KSPField(isPersistant = true)] public bool doorOpen;
        [KSPField(isPersistant = true)] public float doorPosition;
        private readonly List<Transform> hinges = new List<Transform>();
        private readonly List<Vector3> axes = new List<Vector3>();
        private readonly List<Quaternion> closed = new List<Quaternion>();
        private bool ready;
        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight)
            {
                return;
            }

            ready = false;
            hinges.Clear();
            axes.Clear();
            closed.Clear();
            string[] entries = (hingeAxes ?? "").Split('|');
            for (int i = 0; i < entries.Length; i++)
            {
                string[] xyz = entries[i].Split(',');
                float x, y, z;
                var hinge = part.FindModelTransform("door_leaf_" + i);
                if (hinge == null || xyz.Length != 3 || !float.TryParse(xyz[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) ||
                    !float.TryParse(xyz[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y) || !float.TryParse(xyz[2], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                {
                    ScaleDebug.RestoreWarning("Generated door has invalid hinge definition: " + part.name);
                    return;
                }
                Vector3 axis = new Vector3(x, y, z);
                if (axis.sqrMagnitude < .001f || float.IsNaN(axis.sqrMagnitude) || float.IsInfinity(axis.sqrMagnitude))
                {
                    return;
                }

                hinges.Add(hinge);
                axes.Add(axis.normalized);
                closed.Add(Quaternion.identity);
            }
            ready = hinges.Count > 0;
            if (float.IsNaN(openingAngle) || float.IsInfinity(openingAngle))
            {
                openingAngle = 90f;
            }

            if (float.IsNaN(openingSpeed) || float.IsInfinity(openingSpeed))
            {
                openingSpeed = 45f;
            }

            doorPosition = float.IsNaN(doorPosition) ? 0f : Mathf.Clamp01(doorPosition);
            ApplyPose();
        }
        [KSPEvent(guiActive = true, guiActiveEditor = true, guiName = "#PartSculptor_Open_Close_door")]
        public void ToggleDoor()
        {
            if (ready)
            {
                doorOpen = !doorOpen;
            }
        }
        [KSPAction("Toggle door")]
        public void ToggleDoorAction(KSPActionParam param)
        {
            ToggleDoor();
        }
        private void Update()
        {
            if (!ready || (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight))
            {
                return;
            }

            if (HighLogic.LoadedSceneIsFlight && (part.vessel == null || part.vessel.packed))
            {
                return;
            }

            float next = Mathf.MoveTowards(doorPosition, doorOpen ? 1f : 0f, Time.deltaTime * Mathf.Clamp(openingSpeed, 1f, 360f) / Mathf.Clamp(openingAngle, 1f, 180f));
            if (next != doorPosition)
            {
                doorPosition = next;
                ApplyPose();
            }
        }
        private void ApplyPose()
        {
            if (!ready)
            {
                return;
            }

            for (int i = 0; i < hinges.Count; i++)
            {
                if (hinges[i] != null)
                {
                    hinges[i].localRotation = closed[i] * Quaternion.AngleAxis(Mathf.Clamp(openingAngle, 1f, 180f) * doorPosition, axes[i]);
                }
            }

            Physics.SyncTransforms();
        }
    }

    public partial class ModulePartSculptor
    {
        [KSPEvent(guiActiveEditor = true, guiName = "#PartSculptor_Generate_procedural_part", groupName = GROUP, groupDisplayName = GROUP_TITLE)]
        public void GenerateProceduralPart()
        {
            if (HighLogic.LoadedSceneIsEditor && !IgnoreKerbalOrFlag)
            {
                ProceduralPartWindow.Open();
            }
        }
    }
}
