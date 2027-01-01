using System.Collections.Generic;
using UnityEngine;

namespace TreeWizard
{
    public static partial class TreeMeshBuilder
    {
        // Trace the roots where they leave the flare, including their first turn.
        // The thinnest roots have the lowest crests. No new skeleton nodes or RNG
        // draws, so old designs retain their branches and leaf placement.
        readonly struct Rib
        {
            readonly Vector3 _foot;
            readonly float _width, _size, _height, _lean;

            public Rib(Branch root, float radius, int index)
            {
                var p = root.Sample(Mathf.Min(0.58f, 1.55f * radius / root.Length)).position;
                _foot = Vector3.ProjectOnPlane(p, Vector3.up).normalized;
                float mass = Mathf.Clamp(root.radius / radius, 0.12f, 0.65f);
                _width = 0.08f + mass * 0.17f;
                _size = Mathf.Min(1f, mass * 1.85f);
                _height = (2.45f + 4.8f * mass) * (0.83f + 0.17f * Mathf.Sin(12.7f * mass + 2.4f * index));
                _lean = Mathf.Sin(9f * mass + index * 3.7f);
            }

            public float Rise(Vector3 outward, float altitude)
            {
                if (altitude >= _height) return 0f;
                float t = altitude / _height;
                var along = Vector3.Cross(Vector3.up, _foot);
                float bend = _lean * (0.28f * t + 0.038f * Mathf.Sin(9f * t));
                float d = (outward - (_foot + along * bend)).sqrMagnitude;
                float w = _width * (1f - 0.4f * t);
                return _size * Mathf.Exp(-0.5f * d / (w * w)) * (1f - t) * (1f - t);
            }
        }

        static void AddRibbedTrunk(MeshData data, Branch trunk, TreeSkeleton skeleton, TreeDefinition definition)
        {
            var mesh = definition.mesh;
            var ribs = new List<Rib>();
            foreach (var root in skeleton.branches)
                if (root.level == Branch.RootLevel && root.parent == 0)
                    ribs.Add(new Rib(root, trunk.radius, ribs.Count));

            // End on an existing ring. Use the regular trunk all the way up from
            // here and spend the extra sides only on the first few metres.
            float reach = Mathf.Min(5.8f * trunk.radius, 0.46f * trunk.Length);
            int join = 1;
            while (join < trunk.nodes.Count - 1 && trunk.nodes[join].distance < reach) join++;
            float height = trunk.nodes[join].distance;
            int upper = data.vertices.Count;
            var shaft = new Branch { level = 0, radius = trunk.radius };
            for (int i = join; i < trunk.nodes.Count; i++) shaft.nodes.Add(trunk.nodes[i]);
            AddBranch(data, shaft, mesh, trunk.radius);

            int first = data.vertices.Count;
            int sides = 2 * mesh.radialSegments;
            int stride = sides + 1;
            int rows = Mathf.Max(join, 11);
            float strength = definition.roots.ribs * definition.roots.buttress;
            float tiles = Mathf.Max(1, mesh.trunkTiles);
            float tile = 2f * Mathf.PI * trunk.radius / tiles;
            float fold = definition.roots.fuseRoots ? Mathf.Min(height * 0.32f, 1.12f * trunk.radius) : 0f;
            for (int i = 0; i < rows; i++)
            {
                float t = i / (float)rows;
                var node = trunk.Sample((fold + t * (height - fold)) / trunk.Length);
                var across = Vector3.Cross(node.tangent, node.normal);
                float h = node.distance / trunk.radius;
                float flute = mesh.fluting * Mathf.Exp(-h / 3f);
                float weight = strength * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.68f, 1f, t));
                // Draw the bays between the ribs inward by part of the original
                // flare. Nearby ribs share a shoulder instead of stacking up.
                float flare = Mathf.Max(0f, node.radius - trunk.radius);
                float used = 0f;
                for (int j = 0; j <= sides; j++)
                {
                    float a = (j % sides) * (2f * Mathf.PI / sides);
                    var outward = Mathf.Cos(a) * node.normal + Mathf.Sin(a) * across;
                    float profile = 1f + flute * (0.085f * Mathf.Sin(5f * a) + 0.045f * Mathf.Cos(8f * a));
                    float valley = 1f;
                    foreach (var rib in ribs) valley *= 1f - rib.Rise(outward, h);
                    float extension = trunk.radius * (1.54f + 0.18f * Mathf.Cos(a * 9f)) * (1f - valley);
                    if (definition.roots.fuseRoots) extension *= 1f + 0.28f * (1f - t) * (1f - t);
                    float r = node.radius * profile + weight * (extension - 0.69f * flare);
                    Vector3 point = node.position + outward * r;
                    if (j > 0) used += Vector3.Distance(data.vertices[data.vertices.Count - 1], point);
                    data.AddVertex(point, outward, new Vector2(used, node.distance / tile));
                }
                // Stretch the grain less across steep projections. Always end the
                // seam on a whole repeat, blending back to the regular trunk UVs.
                int row = first + i * stride;
                for (int j = 0; j <= sides; j++)
                {
                    var uv = data.uvs[row + j];
                    uv.x = tiles * Mathf.Lerp(j / (float)sides, uv.x / used, weight * 0.6f);
                    data.uvs[row + j] = uv;
                }
            }
            JoinRings(data, upper, first, sides, rows);
            if (definition.roots.fuseRoots)
                AddFusedRoots(data, first, sides, skeleton, definition, tile, trunk.Sample(fold / trunk.Length).position);
        }

        static void JoinRings(MeshData data, int upper, int first, int sides, int rows)
        {
            var tris = data.Triangles(MeshData.BarkSubmesh);
            var p = data.vertices;
            int stride = sides + 1;
            for (int i = 0; i < rows; i++)
            {
                int row = first + i * stride;
                bool last = i + 1 == rows;
                for (int j = 0; j <= sides; j++)
                {
                    int a = row + j;
                    int b = upper + j / 2;
                    var across = p[row + (j + 1) % sides] - p[row + (j + sides - 1) % sides];
                    var above = !last ? p[a + stride] : j % 2 == 0 ? p[b] : (p[b] + p[b + 1]) * 0.5f;
                    var along = above - p[i == 0 ? a : a - stride];
                    var n = Vector3.Cross(across.normalized, along.normalized);
                    if (n.sqrMagnitude > 1e-8f) data.normals[a] = n.normalized;
                    if (j == sides) continue;
                    if (!last)
                    {
                        tris.Add(a); tris.Add(a + 1); tris.Add(a + stride);
                        tris.Add(a + 1); tris.Add(a + stride + 1); tris.Add(a + stride);
                    }
                    else if (j % 2 == 0)
                    {
                        // Three triangles bridge two lower edges to a single upper
                        // edge. There is no loose midpoint at the resolution change.
                        tris.Add(a); tris.Add(a + 1); tris.Add(b);
                        tris.Add(a + 1); tris.Add(b + 1); tris.Add(b);
                        tris.Add(a + 1); tris.Add(a + 2); tris.Add(b + 1);
                    }
                }
            }
        }
    }
}
