using System;
using System.Collections.Generic;
using UnityEngine;

namespace TreeWizard
{
    public struct BranchNode
    {
        public Vector3 position;
        /// <summary>Direction of growth.</summary>
        public Vector3 tangent;
        /// <summary>Perpendicular to the tangent, parallel-transported so rings don't twist.</summary>
        public Vector3 normal;
        public float radius;
        /// <summary>Distance from the start of the branch.</summary>
        public float distance;
    }

    public class Branch
    {
        /// <summary>0 for the trunk, 1+ for live branches, negative for roots and broken limbs.</summary>
        public int level;

        public const int RootLevel = -1;
        public const int StubLevel = -2;
        /// <summary>Index of the parent in <see cref="TreeSkeleton.branches"/>, -1 for the trunk.</summary>
        public int parent = -1;
        /// <summary>Base radius, ignoring trunk flare. Drives how many sides the mesh gets.</summary>
        public float radius;
        public readonly List<BranchNode> nodes = new List<BranchNode>();

        public float Length => nodes[nodes.Count - 1].distance;

        /// <summary>Interpolated node at <paramref name="t"/> along the branch's length (0 = base, 1 = tip).</summary>
        public BranchNode Sample(float t)
        {
            var d = Mathf.Clamp01(t) * Length;
            var i = 1;
            while (i < nodes.Count - 1 && nodes[i].distance < d)
                i++;

            var a = nodes[i - 1];
            var b = nodes[i];
            var span = b.distance - a.distance;
            var f = span > 0f ? Mathf.Clamp01((d - a.distance) / span) : 0f;
            var tangent = Vector3.Slerp(a.tangent, b.tangent, f).normalized;
            return new BranchNode
            {
                position = Vector3.Lerp(a.position, b.position, f),
                tangent = tangent,
                normal = Vector3.ProjectOnPlane(Vector3.Slerp(a.normal, b.normal, f), tangent).normalized,
                radius = Mathf.Lerp(a.radius, b.radius, f),
                distance = d,
            };
        }
    }

    public struct Leaf
    {
        /// <summary>Where the leaf's stem meets the branch.</summary>
        public Vector3 position;
        /// <summary>Direction from stem to leaf tip.</summary>
        public Vector3 up;
        /// <summary>Across the leaf. Front face normal is cross(up, width).</summary>
        public Vector3 width;
        public Vector3 normal;
        public float size;
        /// <summary>Index into the leaf cells, or -1 for the whole texture.</summary>
        public int cell;
    }

    /// <summary>
    /// The tree as center lines and leaf placements, before any mesh is built.
    /// </summary>
    public class TreeSkeleton
    {
        const float GoldenAngle = 137.50776f;
        const float BranchTipRadius = 0.2f;   // fraction of a branch's base radius
        const float MinRadius = 0.002f;
        const float MaxWobble = 1.5f;         // radians, spread over a branch's segments
        const int LeafStream = 1000;
        const int LeafCountStream = 1001;
        const int CrownStream = 1242;
        const int StubStream = 1500;
        const int DeadwoodStream = 1501;
        const int RootStream = 2000;
        const int ForkStream = 2001;
        const float RootTipRadius = 0.3f;     // fraction of a root's base radius
        const float MaxRootTurn = 100f;       // degrees of sideways snaking per root at full crookedness

        public readonly List<Branch> branches = new List<Branch>();
        public readonly List<Leaf> leaves = new List<Leaf>();

        /// <param name="cells">Leaf atlas cells to pick from, or null to use the whole leaf texture.</param>
        public static TreeSkeleton Generate(TreeDefinition def, IReadOnlyList<LeafCell> cells = null)
        {
            var skeleton = new TreeSkeleton();
            var trunk = def.trunk;
            skeleton.branches.Add(Grow(0, -1, Vector3.zero, Vector3.up, trunk.height, trunk.radius, trunk.segments,
                trunk.crookedness, 0f, t => TrunkRadius(trunk, t), new Rng(Rng.Combine(def.seed, 0))));

            // Each level grows off every branch of the previous one: [levelStart, levelEnd).
            int levelStart = 0, levelEnd = 1;
            var levels = Mathf.Min(def.branchLevels?.Length ?? 0, TreeDefinition.MaxBranchLevels);
            for (var level = 1; level <= levels; level++)
            {
                var settings = def.branchLevels[level - 1];
                if (settings == null || settings.count <= 0)
                    break;

                var next = skeleton.branches.Count;
                for (var p = levelStart; p < levelEnd; p++)
                    skeleton.AddChildren(p, level, settings, def.seed, level == 1 ? trunk.crownVariation : 0f);

                if (skeleton.branches.Count == next)
                    break;
                levelStart = next;
                levelEnd = skeleton.branches.Count;
            }

            if (def.leaves.enabled)
            {
                var picker = new CellPicker(cells, def.leaves.cellWeights);
                var longest = 0f;
                for (var b = levelStart; b < levelEnd; b++)
                    longest = Mathf.Max(longest, skeleton.branches[b].Length);
                for (var b = levelStart; b < levelEnd; b++)
                    skeleton.AddLeaves(b, def.leaves, def.seed, picker, longest);
            }

            if (trunk.stubs > 0)
            {
                var first = levels > 0 ? def.branchLevels[0] : null;
                float crown = first != null && first.count > 0 ? Mathf.Min(first.start, first.end) : 1f;
                skeleton.AddStubs(trunk, crown, def.seed);
            }

            if (def.roots != null && def.roots.count > 0)
                skeleton.AddRoots(def.trunk, def.roots, def.seed);

            return skeleton;
        }

        static float TrunkRadius(TrunkSettings trunk, float t)
        {
            var r = Mathf.Lerp(trunk.radius, trunk.radius * trunk.tipRadius, t);
            if (trunk.flareHeight > 0f && t < trunk.flareHeight)
            {
                var f = 1f - t / trunk.flareHeight;
                r *= 1f + trunk.flare * f * f;
            }
            return Mathf.Max(r, MinRadius);
        }

        // A shared envelope lets neighbouring limbs respond to the same opening in the
        // stand. Its own stream keeps whole-tree variation independent of twig placement.
        readonly struct CrownProfile
        {
            readonly float facing, width, skirt, band, phase;

            public CrownProfile(int seed)
            {
                var rng = new Rng(Rng.Combine(seed, CrownStream));
                facing = rng.Range(0f, 2f * Mathf.PI);
                width = rng.Range(0.93f, 1.28f);
                band = rng.Range(2.8f, 5.6f) * (2f * Mathf.PI);
                phase = rng.Range(0f, 2f * Mathf.PI);
                skirt = rng.Range(-0.14f, 0.36f);
            }

            public float Reach(float height, float azimuth)
            {
                float side = Mathf.Cos(azimuth * Mathf.Deg2Rad - facing + height * 1.7f);
                float gap = Mathf.Cos(height * band + phase + side * 1.3f);
                float edge = Mathf.SmoothStep(0.42f, 1f, (height - skirt + side * 0.09f) / 0.24f + 0.74f);
                float length = width * (0.99f + 0.28f * side + 0.19f * gap) * edge;
                // Leave the leader intact above the last tier.
                return Mathf.Lerp(Mathf.Clamp(length, 0.26f, 1.36f), 1f, height * height * height);
            }
        }

        void AddChildren(int parentIndex, int level, BranchLevelSettings s, int seed, float variation)
        {
            var parent = branches[parentIndex];
            var crown = variation > 0f ? new CrownProfile(seed) : default;
            var rng = new Rng(Rng.Combine(Rng.Combine(seed, level), parentIndex));
            var start = Mathf.Min(s.start, s.end);
            var end = Mathf.Max(s.start, s.end);
            var azimuthOffset = rng.Range(0f, 360f);

            for (var i = 0; i < s.count; i++)
            {
                var f = Mathf.Clamp01((i + 0.5f + rng.Range(-0.4f, 0.4f)) / s.count);
                var t = Mathf.Lerp(start, end, f);
                var at = parent.Sample(t);

                var azimuth = azimuthOffset + i * GoldenAngle + rng.Range(-15f, 15f);
                var angle = s.angle + rng.Range(-s.angleVariance, s.angleVariance);
                // Keep low limbs spreading. The last few reach upward around the leader.
                angle *= 1f - s.tipLift * f * f;
                var direction = AwayFrom(at, azimuth, angle);
                if (s.flatten > 0f)
                    direction = Flatten(at, direction, i % 2 == 0 ? 1f : -1f, s.flatten);

                var length = parent.Length * s.length * Mathf.Lerp(1f, s.lengthAtEnd, f)
                             * (1f + rng.Range(-1f, 1f) * s.lengthVariance);
                if (variation > 0f)
                    length *= Mathf.Lerp(1f, crown.Reach(f, azimuth), variation);
                var growRng = rng.Fork(); // drawn every iteration so skipped branches don't reshuffle the rest
                if (length < 0.01f)
                    continue;

                var radius = Mathf.Max(at.radius * s.radius, MinRadius);
                var branch = Grow(level, parentIndex, at.position, direction, length, radius, Mathf.Max(2, s.segments),
                    s.crookedness, s.gravity, u => Mathf.Lerp(radius, radius * BranchTipRadius, u), growRng, s.upsweep);
                branches.Add(branch);
            }
        }

        // Old attachments survive below the live crown. Generate them after
        // the living tree so changing their count never reshuffles its leaves.
        void AddStubs(TrunkSettings trunk, float crown, int seed)
        {
            if (trunk.stubStart >= crown) return;
            var rng = new Rng(Rng.Combine(seed, StubStream));
            float offset = rng.Range(0f, 360f);
            for (int i = 0; i < trunk.stubs; i++)
            {
                float t = (i + rng.Range(0.1f, 0.9f)) / trunk.stubs;
                var at = branches[0].Sample(Mathf.Lerp(trunk.stubStart, crown, t));
                float angle = offset + i * GoldenAngle + rng.Range(-28f, 28f);
                var outward = AwayFrom(at, angle, 90f);
                var dir = AwayFrom(at, angle, rng.Range(58f, 107f));
                float roll = rng.Value();
                float reach = trunk.radius * trunk.stubLength * Mathf.Lerp(0.14f, 1f, roll * roll);
                float radius = Mathf.Max(at.radius * rng.Range(0.09f, 0.21f), MinRadius);
                // Start inside the flutes, swell at the collar, then narrow to a blunt break.
                var start = at.position + outward * (at.radius * 0.63f);
                float length = at.radius * 0.46f + reach;
                float bend = rng.Range(0.14f, 0.44f);
                float gravity = rng.Range(-0.14f, 0.32f);
                var growth = rng.Fork();
                if (trunk.deadwood > 0f)
                {
                    // Make a separate decision at each attachment. Adding a fork
                    // must not change the lengths or bearings of later stubs.
                    var dead = new Rng(Rng.Combine(Rng.Combine(seed, DeadwoodStream), i));
                    if (start.y > at.radius * 2.5f && dead.Value() < trunk.deadwood * Mathf.SmoothStep(0f, 1f, 1.8f * t))
                    {
                        AddDeadwood(start, dir, Mathf.Max(at.radius, trunk.radius * trunk.stubLength), radius, dead);
                        continue;
                    }
                }
                branches.Add(Grow(Branch.StubLevel, 0, start, dir, length, radius, 5, bend, gravity,
                    u => radius * (0.62f + 0.55f * (1f - u) + 0.74f * Mathf.Exp(-14f * u * u)), growth));
            }
        }

        // The older part remains as a heavy collar. A few splintered side
        // branches survive farther out, clear of the trunk and below the foliage.
        void AddDeadwood(Vector3 start, Vector3 direction, float reach, float radius, Rng rng)
        {
            float length = Mathf.Min(start.y * 0.68f, reach * rng.Range(1.7f, 3.6f));
            int id = branches.Count;
            var branch = Grow(Branch.StubLevel, 0, start, direction, length, radius, 8,
                rng.Range(0.37f, 0.62f), rng.Range(-0.07f, 0.38f),
                u => radius * (1.16f - u + 0.71f * Mathf.Exp(-44f * u * u)), rng.Fork());
            branches.Add(branch);

            int count = 3 + (int)(rng.Value() * 4f);
            float offset = rng.Range(0f, 360f);
            for (int j = 0; j < count; j++)
            {
                float t = Mathf.Lerp(0.37f, 0.94f, (j + rng.Range(0.08f, 0.92f)) / count);
                var at = branch.Sample(t);
                float azimuth = offset + j * GoldenAngle + rng.Range(-23f, 23f);
                var dir = AwayFrom(at, azimuth, rng.Range(28f, 72f));
                float r = Mathf.Max(MinRadius, at.radius * rng.Range(0.26f, 0.51f));
                float span = length * rng.Range(0.055f, 0.36f) * (1f - 0.5f * t);
                branches.Add(Grow(Branch.StubLevel, id, at.position, dir, span, r, 3,
                    0.55f, rng.Range(-0.28f, 0.18f), u => r * Mathf.Lerp(1.24f, 0.22f, u), rng.Fork()));
            }
        }

        /// <summary>
        /// Roots fanning out around the base. Each starts inside the trunk sitting on the ground, runs outward
        /// snaking from side to side, and sinks: half buried part way along, fully buried at the tip, so no end shows.
        /// </summary>
        void AddRoots(TrunkSettings trunk, RootSettings s, int seed)
        {
            var rng = new Rng(Rng.Combine(seed, RootStream));
            var forks = new Rng(Rng.Combine(seed, ForkStream));
            var azimuthOffset = rng.Range(0f, 360f);
            var baseRadius = Mathf.Max(trunk.radius * s.radius, MinRadius);
            var segments = Mathf.Max(2, s.segments);
            var turnPerStep = s.crookedness * MaxRootTurn / Mathf.Sqrt(segments);

            for (var i = 0; i < s.count; i++)
            {
                var heading = azimuthOffset + i * 360f / s.count + rng.Range(-0.4f, 0.4f) * 360f / s.count;
                var scale = 1f + rng.Range(-1f, 1f) * s.lengthVariance;
                if (s.buttress > 0f) scale = Mathf.Max(scale, 0.1f);
                var length = trunk.radius * s.length * scale;
                var thickness = baseRadius * Mathf.Sqrt(Mathf.Max(scale, 0.1f)); // long roots are thick ones
                var root = new Branch { level = Branch.RootLevel, parent = 0, radius = thickness };
                var flat = Quaternion.Euler(0f, heading, 0f) * Vector3.forward * (trunk.radius * 0.5f);
                var step = length / segments;
                for (var n = 0; n <= segments; n++)
                {
                    var u = (float)n / segments;
                    var radius = thickness * Mathf.Lerp(1f, Mathf.Lerp(RootTipRadius, 0.095f, s.buttress), u);
                    // Centre height in (squashed) root heights: +1 sits on the ground, 0 is half buried, -1 just under.
                    // Starts a little higher, so the root climbs onto the trunk's flare, and dives towards the end
                    // so the thin tip never shows.
                    var lift = (1.3f - 1.6f * u - (0.8f + 2f * s.depth) * u * u) * TreeMeshBuilder.RootSquash;
                    // A tall rib at the collar, with a short buried tail. The mesh
                    // flares the lower edge so this spine can stay above the soil.
                    lift += s.buttress * (1.2f * Mathf.Exp(-4f * u) - 0.95f * u * u * u);
                    root.nodes.Add(new BranchNode
                    {
                        position = new Vector3(flat.x, radius * lift, flat.z),
                        radius = radius,
                    });
                    heading += rng.Range(-1f, 1f) * turnPerStep;
                    flat += Quaternion.Euler(0f, heading, 0f) * Vector3.forward * step;
                }
                FinishRoot(root);
                if (forks.Value() < s.forkChance)
                    Fork(root, branches.Count - 1, s, forks.Fork());
            }
        }

        void Fork(Branch main, int parent, RootSettings settings, Rng rng)
        {
            float along = rng.Range(0.34f, 0.53f);
            var start = main.Sample(along);
            var side = rng.Value() < 0.5f ? -1f : 1f;
            var dir = Vector3.ProjectOnPlane(start.tangent, Vector3.up).normalized;
            dir = Quaternion.AngleAxis(side * rng.Range(28f, 55f), Vector3.up) * dir;
            int steps = Mathf.Max(3, settings.segments / 2);
            var length = main.Length * rng.Range(0.28f, 0.52f);
            var root = new Branch { level = Branch.RootLevel, parent = parent, radius = start.radius * rng.Range(0.38f, 0.61f) };
            var p = start.position;
            for (int i = 0; i <= steps; i++)
            {
                float u = (float)i / steps;
                float radius = root.radius * Mathf.Lerp(1f, 0.12f, u);
                p.y = Mathf.Lerp(start.position.y, -root.radius * 0.38f, u * (1.6f - 0.6f * u));
                root.nodes.Add(new BranchNode { position = p, radius = radius });
                dir = Quaternion.AngleAxis(rng.Range(-23f, 23f) * settings.crookedness, Vector3.up) * dir;
                p += dir * (length / steps);
            }
            FinishRoot(root);
        }

        void FinishRoot(Branch root)
        {
            for (var n = 1; n < root.nodes.Count; n++)
            {
                var node = root.nodes[n];
                node.distance = root.nodes[n - 1].distance + Vector3.Distance(root.nodes[n - 1].position, node.position);
                root.nodes[n] = node;
            }
            ComputeFrames(root.nodes);
            branches.Add(root);
        }

        void AddLeaves(int branchIndex, LeafSettings s, int seed, CellPicker picker, float longestBranch)
        {
            var branch = branches[branchIndex];
            var rng = new Rng(Rng.Combine(Rng.Combine(seed, LeafStream), branchIndex));
            var azimuthOffset = rng.Range(0f, 360f);

            // Follow Length: shorter branches get proportionally fewer leaves (the fraction left over decides one
            // more leaf by chance) and smaller ones. Off, nothing extra is drawn, so existing trees are unchanged.
            var count = s.count;
            var sizeScale = 1f;
            if (s.followLength > 0f && longestBranch > 0f)
            {
                var share = Mathf.Lerp(1f, Mathf.Clamp01(branch.Length / longestBranch), s.followLength);
                var exact = s.count * share;
                count = Mathf.FloorToInt(exact);
                if (new Rng(Rng.Combine(Rng.Combine(seed, LeafCountStream), branchIndex)).Value() < exact - count)
                    count++;
                count = Mathf.Max(count, Mathf.Min(s.minimumCount, s.count));
                sizeScale = Mathf.Sqrt(share);
            }

            for (var i = 0; i < count; i++)
            {
                var f = Mathf.Clamp01((i + 0.5f + rng.Range(-0.4f, 0.4f)) / count);
                var at = branch.Sample(Mathf.Lerp(s.start, 1f, f));

                var azimuth = azimuthOffset + i * GoldenAngle + rng.Range(-15f, 15f);
                var up = AwayFrom(at, azimuth, s.angle + rng.Range(-15f, 15f));
                if (s.flatten > 0f)
                    up = Flatten(at, up, i % 2 == 0 ? 1f : -1f, s.flatten);

                // Turn the card to face somewhere between the sky and away from the trunk, then roll it a little.
                var away = new Vector3(at.position.x, 0f, at.position.z);
                var facing = Vector3.Lerp(Vector3.up, away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.up, s.outward);
                var width = Vector3.Cross(facing, up); // makes the card normal, cross(up, width), point along facing
                if (width.sqrMagnitude < 1e-4f)
                    width = Vector3.Cross(Vector3.right, up);
                width = Quaternion.AngleAxis(rng.Range(-30f, 30f) * (1f - s.flatten), up) * width.normalized;

                leaves.Add(new Leaf
                {
                    position = at.position,
                    up = up,
                    width = width,
                    normal = Vector3.Cross(up, width).normalized,
                    size = s.size * sizeScale * (1f + rng.Range(-1f, 1f) * s.sizeVariance),
                    cell = picker.Pick(rng.Value() < s.autumn, rng.Value()),
                });
            }
        }

        /// <summary>Weighted choice of leaf cell, from the autumn or summer pool.</summary>
        class CellPicker
        {
            readonly float[] _weights;
            readonly List<int> _summer = new List<int>();
            readonly List<int> _autumn = new List<int>();
            readonly List<int> _all = new List<int>();

            /// <param name="mix">The tree's own weight per cell (<see cref="LeafSettings.cellWeights"/>), times the atlas's.</param>
            public CellPicker(IReadOnlyList<LeafCell> cells, float[] mix)
            {
                if (cells == null)
                    return;
                _weights = new float[cells.Count];
                for (var i = 0; i < cells.Count; i++)
                {
                    _weights[i] = cells[i].weight * (mix != null && i < mix.Length ? mix[i] : 1f);
                    if (_weights[i] <= 0f)
                        continue;
                    _all.Add(i);
                    (cells[i].autumn ? _autumn : _summer).Add(i);
                }
            }

            /// <param name="roll">Uniform in [0, 1).</param>
            public int Pick(bool autumn, float roll)
            {
                var pool = autumn ? _autumn : _summer;
                if (pool.Count == 0)
                    pool = _all;
                if (pool.Count == 0)
                    return -1;

                var total = 0f;
                foreach (var i in pool)
                    total += _weights[i];
                var target = roll * total;
                foreach (var i in pool)
                {
                    target -= _weights[i];
                    if (target < 0f)
                        return i;
                }
                return pool[pool.Count - 1];
            }
        }

        /// <summary>Direction tilted <paramref name="angle"/> degrees off the node's tangent, on the side picked by <paramref name="azimuth"/>.</summary>
        static Vector3 AwayFrom(in BranchNode at, float azimuth, float angle)
        {
            var az = azimuth * Mathf.Deg2Rad;
            var side = Mathf.Cos(az) * at.normal + Mathf.Sin(az) * Vector3.Cross(at.tangent, at.normal);
            var a = angle * Mathf.Deg2Rad;
            return (Mathf.Cos(a) * at.tangent + Mathf.Sin(a) * side).normalized;
        }

        /// <summary>
        /// Swings a leaf or child branch direction toward the branch's horizontal plane on the given side, keeping its
        /// angle from the branch, so alternate ones spread flat to either side.
        /// </summary>
        static Vector3 Flatten(in BranchNode at, Vector3 direction, float sideSign, float amount)
        {
            var side = Vector3.Cross(Vector3.up, at.tangent);
            if (side.sqrMagnitude < 1e-6f)
                return direction; // a vertical branch has no horizontal plane
            var flat = Vector3.SlerpUnclamped(at.tangent, side.normalized * sideSign, Vector3.Angle(at.tangent, direction) / 90f);
            return Vector3.Slerp(direction, flat, amount).normalized;
        }

        static Branch Grow(int level, int parent, Vector3 origin, Vector3 direction, float length, float radius,
            int segments, float crookedness, float gravity, Func<float, float> radiusAt, Rng rng, float upsweep = 0f)
        {
            var branch = new Branch { level = level, parent = parent, radius = radius };
            var position = origin;
            var dir = direction.normalized;
            var step = length / segments;
            var pull = gravity >= 0f ? Vector3.down : Vector3.up;
            var bendPerStep = Mathf.Abs(gravity) * (Mathf.PI * 0.5f) / segments;
            var wobblePerStep = crookedness * MaxWobble / Mathf.Sqrt(segments);

            for (var i = 0; i <= segments; i++)
            {
                branch.nodes.Add(new BranchNode
                {
                    position = position,
                    radius = radiusAt((float)i / segments),
                    distance = i * step,
                });
                dir = Vector3.RotateTowards(dir, rng.OnUnitSphere(), wobblePerStep, 0f);
                dir = Vector3.RotateTowards(dir, pull, bendPerStep, 0f);
                if (upsweep > 0f)
                {
                    // Bend incrementally so the arc length and attachment distances stay fixed.
                    float f = (i + 0.5f) / segments;
                    float lift = Mathf.Clamp01((f - 0.5f) * 2f);
                    dir = Vector3.RotateTowards(dir, Vector3.up, upsweep * 2f * Mathf.PI * lift / segments, 0f);
                }
                position += dir * step;
            }

            ComputeFrames(branch.nodes);
            return branch;
        }

        static void ComputeFrames(List<BranchNode> nodes)
        {
            var n = nodes.Count;
            var normal = Vector3.zero;
            var previousTangent = Vector3.zero;
            for (var i = 0; i < n; i++)
            {
                var node = nodes[i];
                node.tangent = (nodes[Mathf.Min(i + 1, n - 1)].position - nodes[Mathf.Max(i - 1, 0)].position).normalized;
                normal = i == 0
                    ? AnyPerpendicular(node.tangent)
                    : Vector3.ProjectOnPlane(Quaternion.FromToRotation(previousTangent, node.tangent) * normal, node.tangent).normalized;
                node.normal = normal;
                previousTangent = node.tangent;
                nodes[i] = node;
            }
        }

        static Vector3 AnyPerpendicular(Vector3 v)
        {
            var other = Mathf.Abs(v.y) < 0.99f ? Vector3.up : Vector3.right;
            return Vector3.Cross(v, other).normalized;
        }
    }
}
