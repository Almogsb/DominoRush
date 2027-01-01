using System;
using System.Collections.Generic;
using UnityEngine;

namespace DominoRush.Core.Boot
{
    // The shapes the world is built from. Edges are cut and shaded smoothly, so they catch the light on a 4K screen
    // the way a moulded toy does; the cut keeps one width however the part is stretched.
    public static class ShapeMeshes
    {
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        private sealed class Builder
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> triangles = new List<int>();

            public int Add(Vector3 position, Vector3 normal, float u, float v)
            {
                vertices.Add(position);
                normals.Add(normal.normalized);
                uv.Add(new Vector2(u, v));
                return vertices.Count - 1;
            }

            // Winding follows the normals, so callers give corners in any order.
            public void Tri(int a, int b, int c)
            {
                var facing = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                var outward = Vector3.Dot(facing, normals[a] + normals[b] + normals[c]) >= 0f;
                triangles.Add(a);
                triangles.Add(outward ? b : c);
                triangles.Add(outward ? c : b);
            }

            public void Quad(int a, int b, int c, int d)
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private static Mesh Cached(string key, Func<Mesh> make)
        {
            Mesh mesh;
            if (Cache.TryGetValue(key, out mesh) && mesh != null) return mesh;
            return Cache[key] = make();
        }

        // Share of each axis the cut takes, in steps of 1/50 so similar parts share a mesh.
        private static int Share(float cut, float size)
        {
            return Mathf.Clamp(Mathf.RoundToInt(50f * cut / Mathf.Max(0.001f, Mathf.Abs(size))), 1, 20);
        }

        // A unit cube with cut edges, made for the scale it will be shown at.
        public static Mesh Box(Vector3 scale)
        {
            var cut = Mathf.Min(0.09f, 0.16f * Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            var x = Share(cut, scale.x);
            var y = Share(cut, scale.y);
            var z = Share(cut, scale.z);
            return Cached("box:" + x + ":" + y + ":" + z, () => MakeBox(new Vector3(x, y, z) / 50f));
        }

        private static Mesh MakeBox(Vector3 cut)
        {
            var b = new Builder();
            var index = new int[3, 8]; // the vertex of corner c that belongs to the face across axis a
            for (var a = 0; a < 3; a++)
            {
                for (var c = 0; c < 8; c++)
                {
                    var sign = new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f);
                    var p = Vector3.zero;
                    for (var k = 0; k < 3; k++) p[k] = sign[k] * (k == a ? 0.5f : 0.5f - cut[k]);
                    var n = Vector3.zero;
                    n[a] = sign[a];
                    index[a, c] = b.Add(p, n, (a == 0 ? p.z : p.x) + 0.5f, (a == 1 ? p.z : p.y) + 0.5f);
                }
            }

            for (var a = 0; a < 3; a++)
            {
                var u = 1 << ((a + 1) % 3);
                var v = 1 << ((a + 2) % 3);
                for (var side = 0; side < 2; side++)
                {
                    var c = side << a;
                    b.Quad(index[a, c], index[a, c | u], index[a, c | u | v], index[a, c | v]);
                }

                // The four edges along this axis join the two other faces.
                var f = (a + 1) % 3;
                var g = (a + 2) % 3;
                for (var e = 0; e < 4; e++)
                {
                    var c = ((e & 1) == 0 ? 0 : u) | ((e & 2) == 0 ? 0 : v);
                    var d = c | (1 << a);
                    b.Quad(index[f, c], index[f, d], index[g, d], index[g, c]);
                }
            }

            for (var c = 0; c < 8; c++) b.Tri(index[0, c], index[1, c], index[2, c]);
            return b.Build("SoftBox");
        }

        // Unity's cylinder (radius 0.5, two units high) with cut rims; big ones get more sides.
        public static Mesh Cylinder(Vector3 scale)
        {
            var width = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var cut = Mathf.Min(0.07f, 0.12f * Mathf.Min(width, Mathf.Abs(scale.y) * 2f));
            var side = Share(cut, width);
            var rim = Share(cut, scale.y);
            var sides = width > 6f ? 96 : width > 1.5f ? 48 : width > 0.5f ? 28 : width > 0.2f ? 16 : 12;
            return Cached("cylinder:" + sides + ":" + side + ":" + rim, () => MakeCylinder(sides, side / 50f, rim / 50f));
        }

        private static Mesh MakeCylinder(int sides, float side, float rim)
        {
            var b = new Builder();
            var top = b.Add(Vector3.up, Vector3.up, 0.5f, 0.5f);
            var bottom = b.Add(Vector3.down, Vector3.down, 0.5f, 0.5f);
            var previous = new int[4];
            for (var i = 0; i <= sides; i++)
            {
                var a = Mathf.PI * 2f * i / sides;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var cap = outward * (0.5f - side);
                var u = i / (float)sides;
                var ring = new[]
                {
                    b.Add(cap + Vector3.up, Vector3.up, cap.x + 0.5f, cap.z + 0.5f),
                    b.Add((outward * 0.5f) + (Vector3.up * (1f - rim)), outward, u, 1f),
                    b.Add((outward * 0.5f) - (Vector3.up * (1f - rim)), outward, u, 0f),
                    b.Add(cap + Vector3.down, Vector3.down, cap.x + 0.5f, cap.z + 0.5f),
                };
                if (i > 0)
                {
                    b.Tri(top, previous[0], ring[0]);
                    for (var k = 0; k < 3; k++) b.Quad(previous[k], ring[k], ring[k + 1], previous[k + 1]);
                    b.Tri(bottom, previous[3], ring[3]);
                }

                previous = ring;
            }

            return b.Build("SoftCylinder");
        }

        // A six-sided crystal with a slanted tip and hard facets, in a unit cube.
        public static Mesh Crystal()
        {
            return Cached("crystal", () =>
            {
                var b = new Builder();
                var tip = new Vector3(0.08f, 0.5f, 0.05f);
                for (var i = 0; i < 6; i++)
                {
                    var a = Mathf.PI * i / 3f;
                    var c = Mathf.PI * (i + 1) / 3f;
                    var p = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
                    var q = new Vector3(Mathf.Cos(c) * 0.5f, 0f, Mathf.Sin(c) * 0.5f);
                    var low = Vector3.down * 0.5f;
                    var high = Vector3.up * 0.24f;
                    var n = p + q;
                    b.Quad(b.Add((p * 0.8f) + low, n, 0f, 0f), b.Add((q * 0.8f) + low, n, 1f, 0f), b.Add(q + high, n, 1f, 0.7f), b.Add(p + high, n, 0f, 0.7f));
                    var slope = Vector3.Cross(q - p, tip - (p + high));
                    if (slope.y < 0f) slope = -slope;
                    b.Tri(b.Add(p + high, slope, 0f, 0.7f), b.Add(q + high, slope, 1f, 0.7f), b.Add(tip, slope, 0.5f, 1f));
                }

                return b.Build("Crystal");
            });
        }

        // A prism, pyramid or anything between, with flat sides, in a unit cube. `top` is the upper width as a share of the lower.
        public static Mesh Taper(int sides, float top)
        {
            return Cached("taper:" + sides + ":" + top, () =>
            {
                var b = new Builder();
                var low = Vector3.down * 0.5f;
                var high = Vector3.up * 0.5f;
                for (var i = 0; i < sides; i++)
                {
                    var a = Mathf.PI * 2f * i / sides;
                    var c = Mathf.PI * 2f * (i + 1) / sides;
                    var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.5f;
                    var q = new Vector3(Mathf.Cos(c), 0f, Mathf.Sin(c)) * 0.5f;
                    var n = (p + q).normalized + (Vector3.up * (1f - top) * 0.5f);
                    b.Quad(b.Add(p + low, n, 0f, 0f), b.Add(q + low, n, 1f, 0f), b.Add((q * top) + high, n, 1f, 1f), b.Add((p * top) + high, n, 0f, 1f));
                    b.Tri(b.Add(low, Vector3.down, 0.5f, 0.5f), b.Add(p + low, Vector3.down, 0f, 0f), b.Add(q + low, Vector3.down, 1f, 0f));
                    if (top > 0f) b.Tri(b.Add(high, Vector3.up, 0.5f, 0.5f), b.Add((p * top) + high, Vector3.up, 0f, 0f), b.Add((q * top) + high, Vector3.up, 1f, 0f));
                }

                return b.Build("Taper");
            });
        }

        // One band of the rainbow: half an ellipse with a square section.
        public static Mesh Arch(float radius, float height, float thickness, float depth)
        {
            return Cached("arch:" + radius + ":" + height + ":" + thickness + ":" + depth, () => MakeArch(radius, height, thickness, depth));
        }

        private static Mesh MakeArch(float radius, float height, float thickness, float depth)
        {
            const int steps = 56;
            var b = new Builder();
            var previous = new int[8];
            for (var i = 0; i <= steps; i++)
            {
                var a = Mathf.PI * i / steps;
                var n = new Vector3(Mathf.Cos(a), Mathf.Sin(a) * height, 0f);
                var outer = n * radius;
                var inner = n * (radius - thickness);
                var back = Vector3.forward * (depth * 0.5f);
                var u = i / (float)steps;
                var ring = new[]
                {
                    b.Add(outer - back, n, u, 1f), b.Add(outer + back, n, u, 1f),
                    b.Add(outer + back, Vector3.forward, u, 1f), b.Add(inner + back, Vector3.forward, u, 0f),
                    b.Add(inner + back, -n, u, 0f), b.Add(inner - back, -n, u, 0f),
                    b.Add(inner - back, Vector3.back, u, 0f), b.Add(outer - back, Vector3.back, u, 1f),
                };
                for (var k = 0; i > 0 && k < 8; k += 2) b.Quad(previous[k], ring[k], ring[k + 1], previous[k + 1]);
                previous = ring;
            }

            return b.Build("Arch");
        }
    }
}
