using System.Collections.Generic;
using UnityEngine;

namespace TreeWizard
{
    /// <summary>
    /// Turns a <see cref="TreeSkeleton"/> into bark geometry and double-sided leaf cards.
    /// With fused buttresses, the roots and lower trunk share a continuous surface.
    /// </summary>
    public static partial class TreeMeshBuilder
    {
        /// <summary>Root cross-sections are this tall for their radius, and wider by <see cref="RootSpread"/>: low, broad ridges.</summary>
        public const float RootSquash = 0.6f;
        public const float RootSpread = 1.25f;

        /// <param name="cells">The cells the skeleton's leaves index into, or null for the whole texture.</param>
        public static MeshData Build(TreeSkeleton skeleton, TreeDefinition def, IReadOnlyList<LeafCell> cells = null)
        {
            var data = new MeshData();
            float buttress = def.roots != null && def.roots.count > 0 ? def.roots.buttress : 0f;
            bool ribs = buttress > 0f && def.roots.ribs > 0f;
            foreach (var branch in skeleton.branches)
            {
                int start = data.vertices.Count;
                bool root = branch.level == Branch.RootLevel;
                if (root && ribs && def.roots.fuseRoots) continue;
                bool ribbed = branch.level == 0 && ribs;
                if (ribbed)
                    AddRibbedTrunk(data, branch, skeleton, def);
                else if (root && buttress > 0f)
                    AddRidge(data, branch, def.mesh, buttress, def.roots.ribs);
                else
                    AddBranch(data, branch, def.mesh, def.trunk.radius);

                // A terrain shader can move each root to the ground directly under
                // it. Ease that offset out along the trunk, well below the crown.
                if (buttress <= 0f) continue;
                if (!ribbed && branch.level == 0) TiltFlareNormals(data, start, branch, def.mesh.radialSegments);
                float radius = Mathf.Max(0.001f, def.trunk.radius);
                for (int i = start; i < data.vertices.Count; i++)
                {
                    float weight = root ? 1f : branch.level != 0 ? 0f :
                        Mathf.SmoothStep(1f, 0f, data.vertices[i].y / (radius * 3.5f));
                    data.ground.Add(new Vector2(weight, radius));
                }
            }
            var canopy = new Canopy(skeleton, def.leaves.canopyNormals);
            foreach (var leaf in skeleton.leaves)
            {
                var cell = cells != null && leaf.cell >= 0 && leaf.cell < cells.Count ? cells[leaf.cell] : LeafCell.FullTexture;
                AddLeaf(data, leaf, cell, def.leaves.shape, canopy);
            }
            return data;
        }

        static void AddBranch(MeshData data, Branch branch, MeshSettings settings, float trunkRadius)
        {
            // Roots are mostly buried, but the ridge that shows needs more than the 4 sides a thin branch gets.
            var radial = branch.level == 0 ? settings.radialSegments
                : branch.level == Branch.RootLevel ? Mathf.Max(Mathf.Min(settings.minRadialSegments, settings.radialSegments), Mathf.CeilToInt(settings.radialSegments * 0.75f))
                : Mathf.Clamp(Mathf.CeilToInt(settings.radialSegments * branch.radius / trunkRadius),
                    Mathf.Min(settings.minRadialSegments, settings.radialSegments), settings.radialSegments);
            bool stub = branch.level == Branch.StubLevel;
            if (stub) radial = Mathf.Clamp(radial, 7, 12);
            var ring = radial + 1; // the seam vertex is duplicated so U can run 0..1
            var circumference = 2f * Mathf.PI * branch.radius;
            var tris = data.Triangles(MeshData.BarkSubmesh);
            var first = data.vertices.Count;

            var root = branch.level == Branch.RootLevel;
            var trunk = branch.level == 0;
            var tiles = trunk ? Mathf.Max(1, settings.trunkTiles) : 1;
            foreach (var node in branch.nodes)
            {
                var binormal = Vector3.Cross(node.tangent, node.normal);
                var v = tiles * node.distance / circumference;
                var strength = trunk ? settings.fluting * Mathf.Exp(-node.distance / (trunkRadius * 3f)) : 0f;
                for (var j = 0; j <= radial; j++)
                {
                    var a = (float)j / radial * 2f * Mathf.PI;
                    var outward = Mathf.Cos(a) * node.normal + Mathf.Sin(a) * binormal;
                    var offset = outward * node.radius;
                    var normal = outward;
                    if (strength > 0f)
                    {
                        // A periodic radial profile keeps the UV seam closed. Its derivative gives
                        // the normal a matching tilt around the trunk, even between ridges.
                        float r = 1f + strength * (0.085f * Mathf.Sin(5f * a) + 0.045f * Mathf.Cos(8f * a));
                        float slope = strength * (0.425f * Mathf.Cos(5f * a) - 0.36f * Mathf.Sin(8f * a));
                        offset *= r;
                        normal = (outward * r - Vector3.Cross(node.tangent, outward) * slope).normalized;
                    }
                    if (root)
                    {
                        // Squash the ring vertically and widen it across: scale along up and along the
                        // horizontal side, and scale normals by the inverse so lighting follows the new shape.
                        var side = Vector3.Cross(Vector3.up, node.tangent).normalized;
                        offset = Squash(offset, side, RootSpread, RootSquash);
                        normal = Squash(outward, side, 1f / RootSpread, 1f / RootSquash).normalized;
                    }
                    data.AddVertex(node.position + offset, normal, new Vector2(tiles * (float)j / radial, v));
                }
            }

            for (var i = 0; i < branch.nodes.Count - 1; i++)
            {
                for (var j = 0; j < radial; j++)
                {
                    var a = first + i * ring + j;
                    var b = a + ring;
                    tris.Add(a); tris.Add(a + 1); tris.Add(b);
                    tris.Add(a + 1); tris.Add(b + 1); tris.Add(b);
                }
            }

            var tip = branch.nodes[branch.nodes.Count - 1];
            var lastRing = first + (branch.nodes.Count - 1) * ring;
            if (stub)
            {
                // Uneven broken rim, split from the bark for a hard edge and a
                // planar UV on the exposed end. Keep both seam vertices together.
                var centre = data.AddVertex(tip.position - tip.tangent * (0.15f * tip.radius), tip.tangent, Vector2.one * 0.5f);
                for (int j = 0; j <= radial; j++)
                {
                    float angle = (j % radial) * (2f * Mathf.PI / radial);
                    float split = 0.4f * Mathf.Sin(angle + tip.position.y) + 0.27f * Mathf.Cos(angle * 3f);
                    data.vertices[lastRing + j] += tip.tangent * (split * Mathf.Min(tip.radius, tip.distance / 5f));
                    if (j == radial) break;
                    var uv = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.28f + Vector2.one * 0.5f;
                    data.AddVertex(data.vertices[lastRing + j], tip.tangent, uv);
                    tris.Add(centre + 1 + j); tris.Add(centre + 1 + (j + 1) % radial); tris.Add(centre);
                }
                return;
            }

            // Close a living tip with a short cone.
            var apex = data.AddVertex(tip.position + tip.tangent * tip.radius, tip.tangent,
                new Vector2(tiles * 0.5f, tiles * (tip.distance + tip.radius) / circumference));
            for (var j = 0; j < radial; j++)
            {
                tris.Add(lastRing + j); tris.Add(lastRing + j + 1); tris.Add(apex);
            }
        }

        // The usual radial normal misses the upward-facing shoulder where
        // the trunk widens rapidly. Keep its fluting, but make it perpendicular
        // to the actual grain direction, including the changing flute depth.
        static void TiltFlareNormals(MeshData data, int start, Branch trunk, int sides)
        {
            int stride = sides + 1;
            for (int i = 0; i < trunk.nodes.Count; i++)
            {
                if (trunk.nodes[i].distance > trunk.radius * 5f) break;
                for (int j = 0; j <= sides; j++)
                {
                    int k = start + i * stride + j;
                    Vector3 along = data.vertices[i + 1 < trunk.nodes.Count ? k + stride : k]
                                  - data.vertices[i > 0 ? k - stride : k];
                    var n = Vector3.ProjectOnPlane(data.normals[k], along);
                    if (n.sqrMagnitude > 1e-8f) data.normals[k] = n.normalized;
                }
            }
        }

        // Rings stay vertical even where the root dives. Their broad feet reach
        // below the soil, with a thinner crest and a seam on the buried underside.
        static void AddRidge(MeshData data, Branch branch, MeshSettings settings, float strength, float ribs)
        {
            bool fork = branch.parent != 0;
            int sides = Mathf.Clamp(settings.radialSegments / 2, 8, fork ? 10 : 18);
            int stride = sides + 1;
            int start = data.vertices.Count;
            var nodes = branch.nodes;
            var tris = data.Triangles(MeshData.BarkSubmesh);
            // Match the grain to the exposed midsection instead of the
            // oversized, mostly hidden first ring.
            float tile = Mathf.Max(0.01f, 2f * Mathf.PI * branch.radius * 0.72f);
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                float u = i / (float)(nodes.Count - 1);
                var side = Vector3.Cross(Vector3.up, node.tangent).normalized;
                // The ridge tapers faster vertically than horizontally. A little
                // asymmetry keeps the crest from being a perfectly straight pipe.
                float high = RootSquash + strength * (fork ? 0.27f : 0.38f + 0.9f * (1f - u) * (1f - u));
                // The raised spine reaches the foot of its trunk rib and fades well
                // before the buried tip. Leave small trailing forks alone.
                if (!fork) high += 1.8f * strength * ribs * Mathf.SmoothStep(1f, 0f, u / 0.72f);
                float low = Mathf.Max(RootSquash * node.radius, node.position.y + 0.35f * node.radius);
                float lean = 0.14f * strength * Mathf.Sin(u * 13.7f + branch.radius * 8f);
                for (int j = 0; j <= sides; j++)
                {
                    float a = (j % sides / (float)sides - 0.25f) * (2f * Mathf.PI);
                    float h = Mathf.Sin(a);
                    float w = Mathf.Cos(a) * (RootSpread - strength * (0.21f + 0.38f * h));
                    float groove = 1f + strength * (0.075f * Mathf.Sin(5f * a + 2f * u) + 0.04f * Mathf.Cos(3f * a));
                    float x = node.radius * (w * groove + lean * Mathf.Max(h, 0f));
                    float y = h * (h > 0f ? high * node.radius * groove : low);
                    // At the very end the whole ring disappears beneath the ground.
                    y -= strength * branch.radius * 0.18f * u * u * u * u;
                    var point = node.position + side * x + Vector3.up * y;
                    data.AddVertex(point, Vector3.zero, new Vector2(j / (float)sides, node.distance / tile));
                }
            }

            // Derive the normals from the actual changing cross sections. Wrap both
            // sides of the texture seam onto the same neighbour pair.
            for (int i = 0; i < nodes.Count; i++)
            {
                int row = start + i * stride;
                for (int j = 0; j <= sides; j++)
                {
                    int a = row + j;
                    var across = data.vertices[row + (j + 1) % sides] - data.vertices[row + (j + sides - 1) % sides];
                    var along = data.vertices[i + 1 < nodes.Count ? a + stride : a] - data.vertices[i > 0 ? a - stride : a];
                    // Normalise the two directions first. Small sapling forks
                    // can have a cross product below Unity's normalisation epsilon.
                    data.normals[a] = Vector3.Cross(across.normalized, along.normalized).normalized;
                    if (i == 0 || j == sides) continue;
                    tris.Add(a - stride); tris.Add(a - stride + 1); tris.Add(a);
                    tris.Add(a - stride + 1); tris.Add(a + 1); tris.Add(a);
                }
            }
            int last = start + (nodes.Count - 1) * stride;
            for (int j = 1; j < sides - 1; j++)
            {
                tris.Add(last); tris.Add(last + j); tris.Add(last + j + 1);
            }
        }

        static Vector3 Squash(Vector3 v, Vector3 side, float across, float up)
        {
            var s = Vector3.Dot(v, side);
            v += side * (s * (across - 1f));
            v.y *= up;
            return v;
        }

        static void AddLeaf(MeshData data, in Leaf leaf, in LeafCell cell, LeafShape shape, Canopy canopy)
        {
            if (shape == LeafShape.Spray)
            {
                AddSpray(data, leaf, cell, canopy);
                return;
            }
            AddCard(data, leaf.position, leaf.up, leaf.width, leaf.normal, leaf.size, cell, canopy);
            if (shape == LeafShape.Cross)
                AddCard(data, leaf.position, leaf.up, leaf.normal, -leaf.width, leaf.size, cell, canopy);
        }

        /// <summary>
        /// Rounds leaf lighting: blends each leaf vertex normal towards the direction out from the
        /// crown's centre, so the canopy shades like one volume rather than many flat cards.
        /// </summary>
        sealed class Canopy
        {
            readonly Vector3 _center;
            readonly Vector3 _inverseExtents;
            readonly float _blend;

            public Canopy(TreeSkeleton skeleton, float blend)
            {
                _blend = blend;
                if (skeleton.leaves.Count == 0)
                    return;
                var bounds = new Bounds(skeleton.leaves[0].position, Vector3.zero);
                foreach (var leaf in skeleton.leaves)
                    bounds.Encapsulate(leaf.position);
                _center = bounds.center;
                // Measure direction in a space where the crown is a sphere, so tall or flat crowns shade evenly.
                var e = Vector3.Max(bounds.extents, Vector3.one * 0.01f);
                _inverseExtents = new Vector3(1f / e.x, 1f / e.y, 1f / e.z);
            }

            public Vector3 Normal(Vector3 position, Vector3 cardNormal)
            {
                if (_blend <= 0f)
                    return cardNormal;
                var outward = Vector3.Scale(position - _center, _inverseExtents);
                if (outward.sqrMagnitude < 1e-8f)
                    return cardNormal;
                return Vector3.Lerp(cardNormal, outward.normalized, _blend).normalized;
            }
        }

        // A 3x3 grid bends along the stem and dips at the sides, so foliage still has depth
        // viewed edge-on. The bend is piecewise linear and zero at the atlas pivot, including
        // off-centre stems. The two sides keep separate normals for export.
        static void AddSpray(MeshData data, in Leaf leaf, in LeafCell cell, Canopy canopy)
        {
            var uv = cell.uvRect;
            var tris = data.Triangles(MeshData.LeafSubmesh);
            const float arch = 0.3f, fold = 0.4f;
            for (int side = 1; side >= -1; side -= 2)
            {
                var first = data.vertices.Count;
                for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                {
                    float u = col * 0.5f, v = row * 0.5f;
                    float x = (u - cell.pivot.x) * cell.aspect;
                    float y = v - cell.pivot.y;
                    float bend = arch * (Mathf.Abs(cell.pivot.y - 0.5f) - Mathf.Abs(v - 0.5f))
                               + fold * cell.aspect * (Mathf.Abs(cell.pivot.x - 0.5f) - Mathf.Abs(u - 0.5f));
                    var offset = leaf.width * x + leaf.up * y + leaf.normal * bend;
                    var p = leaf.position + leaf.size * offset;
                    var n = (leaf.normal + leaf.width * ((col - 1) * fold) + leaf.up * ((row - 1) * arch)).normalized;
                    data.AddVertex(p, canopy.Normal(p, n * side), new Vector2(uv.x + u * uv.width, uv.y + v * uv.height));
                    if (row == 0 || col == 0) continue;
                    int a = first + row * 3 + col - 4;
                    int b = side > 0 ? a + 3 : a + 1;
                    int c = side > 0 ? a + 1 : a + 3;
                    tris.Add(a); tris.Add(b); tris.Add(a + 4);
                    tris.Add(a); tris.Add(a + 4); tris.Add(c);
                }
            }
        }

        // Double-sided: the back is separate geometry rather than a two-sided material, so it
        // survives export to tools that ignore material culling settings.
        static void AddCard(MeshData data, Vector3 position, Vector3 up, Vector3 width, Vector3 normal, float size, in LeafCell cell, Canopy canopy)
        {
            // The cell's pivot (the stem) lands on the branch.
            var across = width * (size * cell.aspect);
            var height = up * size;
            var v0 = position - across * cell.pivot.x - height * cell.pivot.y;
            var v1 = v0 + height;
            var v2 = v0 + across + height;
            var v3 = v0 + across;
            var uv = cell.uvRect;
            var tris = data.Triangles(MeshData.LeafSubmesh);

            foreach (var side in new[] { 1f, -1f })
            {
                var n = normal * side;
                var i0 = data.AddVertex(v0, canopy.Normal(v0, n), new Vector2(uv.xMin, uv.yMin));
                data.AddVertex(v1, canopy.Normal(v1, n), new Vector2(uv.xMin, uv.yMax));
                data.AddVertex(v2, canopy.Normal(v2, n), new Vector2(uv.xMax, uv.yMax));
                data.AddVertex(v3, canopy.Normal(v3, n), new Vector2(uv.xMax, uv.yMin));
                if (side > 0f)
                {
                    tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
                    tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3);
                }
                else
                {
                    tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                    tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2);
                }
            }
        }
    }
}
