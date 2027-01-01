using System.Collections.Generic;
using UnityEngine;

namespace TreeWizard
{
    public static partial class TreeMeshBuilder
    {
        // View the base from above. Every root span carries a tapering, rounded
        // ridge into the soil. Sample them together so even close forks share
        // a single surface, without hidden intersections or separate UV islands.
        // Work in trunk radii for the same profile on a sapling and a giant.
        readonly struct RootSpan
        {
            readonly Vector2 origin, delta;
            readonly float inverseLengthSq, width, widthChange, height, heightChange;

            public RootSpan(Vector2 a, Vector2 b, float wa, float wb, float ha, float hb)
            {
                origin = a;
                delta = b - a;
                inverseLengthSq = 1f / Mathf.Max(1e-8f, delta.sqrMagnitude);
                width = wa;
                widthChange = wb - wa;
                height = ha;
                heightChange = hb - ha;
            }

            public float Elevation(Vector2 point)
            {
                var offset = point - origin;
                float t = Mathf.Clamp01(Vector2.Dot(offset, delta) * inverseLengthSq);
                float w = width + t * widthChange;
                float u = (offset - t * delta).sqrMagnitude / (w * w);
                if (u >= 1f) return Soil;
                float profile = (1f - u) * (1f - u);
                return Soil + (height + t * heightChange - Soil) * profile;
            }
        }

        const float Soil = -0.25f;

        static List<RootSpan> TraceRoots(TreeSkeleton skeleton, TreeDefinition def, Vector2 origin, out float reach)
        {
            var spans = new List<RootSpan>();
            float scale = def.trunk.radius;
            reach = 0f;
            foreach (var branch in skeleton.branches)
            {
                if (branch.level != Branch.RootLevel) continue;
                var previous = Vector2.zero;
                float lastWidth = 0f, lastHeight = 0f;
                bool fork = branch.parent != 0;
                for (int i = 0; i < branch.nodes.Count; i++)
                {
                    var node = branch.nodes[i];
                    var point = new Vector2(node.position.x, node.position.z) / scale;
                    float t = i / (float)(branch.nodes.Count - 1);
                    float r = node.radius / scale;
                    float width = Mathf.Max(0.16f, r * (2.24f - 0.61f * t));
                    float lift = fork ? 0.67f : 0.54f + 1.15f * (1f - t) * (1f - t);
                    float height = node.position.y / scale + r * (RootSquash + def.roots.buttress * lift);
                    height = Mathf.Lerp(height, Soil, Mathf.SmoothStep(0f, 1f, (t - 0.8f) / 0.2f));
                    if (i > 0) spans.Add(new RootSpan(previous, point, lastWidth, width, lastHeight, height));
                    reach = Mathf.Max(reach, (point - origin).magnitude + width);
                    previous = point;
                    lastHeight = height;
                    lastWidth = width;
                }
            }
            return spans;
        }

        static void AddFusedRoots(MeshData data, int collar, int upperSides, TreeSkeleton skeleton,
            TreeDefinition def, float tile, Vector3 centre)
        {
            float scale = def.trunk.radius;
            var origin = new Vector2(centre.x, centre.z) / scale;
            var spans = TraceRoots(skeleton, def, origin, out float reach);

            // Split each edge once more at the collar. Lay rings outward in the
            // reverse order expected by JoinRings, following the grain downhill.
            int sides = 2 * upperSides;
            int rows = Mathf.Max(20, def.roots.segments * 2);
            int stride = sides + 1;
            int first = data.vertices.Count;
            var samples = new Vector3[(rows + 1) * stride];
            var texcoords = new Vector2[stride];
            for (int j = 0; j <= sides; j++)
            {
                int upper = collar + j / 2;
                bool halfway = (j & 1) != 0;
                Vector3 lip = data.vertices[upper];
                Vector2 uv = data.uvs[upper];
                if (halfway)
                {
                    lip = (lip + data.vertices[upper + 1]) * 0.5f;
                    uv = (uv + data.uvs[upper + 1]) * 0.5f;
                }
                samples[rows * stride + j] = lip / scale;
                texcoords[j] = uv;
                var plane = new Vector2(lip.x, lip.z) / scale;
                var offset = plane - origin;
                var radial = offset.normalized;
                float length = Mathf.Max(1f, reach - offset.magnitude + 0.1f);
                float spread = Mathf.InverseLerp(1.06f, 1.93f, offset.magnitude);
                for (int i = 0; i < rows; i++)
                {
                    float t = (i + 1f) / rows;
                    float distance = length * t * (0.52f + 0.48f * t);
                    var point = plane + radial * distance;
                    float height = Soil;
                    foreach (var span in spans)
                        height = Mathf.Max(height, span.Elevation(point));
                    // Soften the join between each bank and the trunk, preserving
                    // the bays between roots and fading below the soil at the rim.
                    float fall = Mathf.Sqrt(distance * 2f + 0.09f) - 0.3f;
                    float stem = lip.y / scale - fall * Mathf.Lerp(2.46f, 1.23f, spread);
                    height = Mathf.Min(height, lip.y / scale - 0.25f * distance);
                    float soft = Mathf.Max(0f, 0.31f - Mathf.Abs(stem - height));
                    float y = Mathf.Max(stem, height) + soft * soft / 1.24f;
                    y = Mathf.Lerp(y, Soil, Mathf.SmoothStep(0f, 1f, (t - 0.86f) / 0.14f));

                    samples[(rows - 1 - i) * stride + j] = new Vector3(point.x, y, point.y);
                }
            }

            // Smooth the join between neighbouring spans and the shallow valleys
            // behind a fork. Keep the rim under the ground and the collar fixed.
            for (int i = 0; i < rows; i++)
                for (int j = 0; j <= sides; j++)
                {
                    int row = i * stride;
                    int k = row + j;
                    Vector3 vertex = samples[k];
                    if (i > 0)
                    {
                        float sidesY = samples[row + (j + sides - 1) % sides].y + samples[row + (j + 1) % sides].y;
                        float alongY = samples[k - stride].y + samples[k + stride].y;
                        vertex.y = vertex.y * 0.38f + sidesY * 0.13f + alongY * 0.18f;
                    }
                    data.AddVertex(vertex * scale, Vector3.up, texcoords[j]);
                }

            MapRootGrain(data, first, stride, rows, samples, texcoords, scale, tile, origin);
            JoinRings(data, collar, first, sides, rows);
            for (int j = 0; j <= upperSides; j++)
            {
                int top = collar + j;
                int bottom = first + (rows - 1) * stride + j * 2;
                data.normals[top] = (data.normals[top] + data.normals[bottom]).normalized;
            }
        }

        static void MapRootGrain(MeshData data, int first, int stride, int rows, Vector3[] samples,
            Vector2[] texcoords, float scale, float tile, Vector2 origin)
        {
            // Keep the grain flowing down the shoulder and then along the root.
            // Farther out, ease out the differences in path length on adjacent
            // rays so a sharp bend in one root doesn't kink the whole texture.
            for (int j = 0; j < stride; j++)
            {
                Vector3 lip = samples[rows * stride + j];
                float start = (new Vector2(lip.x, lip.z) - origin).magnitude;
                var previous = lip;
                float arc = 0f, travelled = 0f;
                for (int i = rows - 1; i >= 0; i--)
                {
                    int k = first + i * stride + j;
                    Vector3 vertex = data.vertices[k] / scale;
                    float along = Vector3.Distance(previous, vertex);
                    arc += along;
                    float radial = (new Vector2(vertex.x, vertex.z) - origin).magnitude;
                    float sweep = 0.75f * (lip.y - vertex.y) + 0.84f * (radial - 1.25f);
                    float v = Mathf.Lerp(arc, sweep, 0.79f * Mathf.SmoothStep(0f, 1f, radial - start));
                    // A root can swing back underneath a ray. Never reverse the grain.
                    travelled = Mathf.Max(v, travelled + 0.56f * along);
                    data.uvs[k] = texcoords[j] - Vector2.up * (travelled * scale / tile);
                    previous = vertex;
                }
            }
        }
    }
}
