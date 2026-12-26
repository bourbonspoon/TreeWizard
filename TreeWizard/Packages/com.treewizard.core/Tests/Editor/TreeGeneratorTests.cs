using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace TreeWizard.Editor.Tests
{
    public class TreeGeneratorTests
    {
        [Test]
        public void CrownSettings_LiftShortLimbsAndKeepFoliageWithinBudget()
        {
            var def = new TreeDefinition
            {
                branchLevels = new[] { new BranchLevelSettings { count = 12, lengthAtEnd = 0.02f,
                    angle = 90f, angleVariance = 0f, gravity = 0f, crookedness = 0f } },
                leaves = { count = 6, followLength = 1f },
            };
            var flat = TreeSkeleton.Generate(def);
            def.branchLevels[0].tipLift = 0.9f;
            def.leaves.minimumCount = 4;
            var lifted = TreeSkeleton.Generate(def);
            var top = lifted.branches.Last().nodes[0];
            var trunk = lifted.branches[0];
            var tangent = trunk.Sample(def.branchLevels[0].end).tangent;
            Assert.Greater(Vector3.Dot(top.tangent, tangent), 0.85f);
            Assert.AreEqual(flat.branches.Last().nodes[0].position, top.position);
            Assert.GreaterOrEqual(lifted.leaves.Count, 12 * 4);
            def.leaves.minimumCount = 50;
            Assert.AreEqual(12 * 6, TreeSkeleton.Generate(def).leaves.Count);
            def.leaves.count = 0;
            Assert.IsEmpty(TreeSkeleton.Generate(def).leaves);
        }

        [Test]
        public void Spray_PreservesAtlasStemAndWindsBothSides()
        {
            var def = new TreeDefinition { leaves = { shape = LeafShape.Spray, canopyNormals = 0f } };
            var cell = new LeafCell { aspect = 1.3f, weight = 1f, uvRect = new Rect(0.1f, 0.2f, 0.35f, 0.6f),
                pivot = new Vector2(0.8f, 0.12f) };
            var cells = new[] { cell };
            var tree = TreeSkeleton.Generate(def, cells);
            var mesh = TreeMeshBuilder.Build(tree, def, cells);
            var tris = mesh.Triangles(MeshData.LeafSubmesh);
            Assert.AreEqual(tree.leaves.Count * 16 * 3, tris.Count);
            var first = tris[0];
            var stem = Vector3.Lerp(Vector3.Lerp(mesh.vertices[first+1], mesh.vertices[first+2], 0.6f),
                                    Vector3.Lerp(mesh.vertices[first+4], mesh.vertices[first+5], 0.6f), 0.24f);
            Assert.Less(Vector3.Distance(tree.leaves[0].position, stem), 1e-5f);
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i+1], c = tris[i+2];
                var face = Vector3.Cross(mesh.vertices[b] - mesh.vertices[a], mesh.vertices[c] - mesh.vertices[a]);
                Assert.Greater(Vector3.Dot(face, mesh.normals[a]), 0f);
            }
        }

        [Test]
        public void FlutedTrunk_ClosesAcrossWholeBarkRepeats()
        {
            var def = new TreeDefinition { mesh = { radialSegments = 24, fluting = 0.8f, trunkTiles = 3 } };
            var mesh = TreeGenerator.Generate(def);
            Assert.Less(Vector3.Distance(mesh.vertices[0], mesh.vertices[24]), 1e-5f);
            Assert.Less(Vector3.Distance(mesh.normals[0], mesh.normals[24]), 1e-5f);
            Assert.AreEqual(3f, mesh.uvs[24].x);
            Assert.AreEqual(1, new TreeDefinition().mesh.trunkTiles);
        }

        [Test]
        public void SameSeed_GivesIdenticalMesh()
        {
            var a = TreeGenerator.Generate(new TreeDefinition { seed = 42 });
            var b = TreeGenerator.Generate(new TreeDefinition { seed = 42 });

            CollectionAssert.AreEqual(a.vertices, b.vertices);
            CollectionAssert.AreEqual(a.Triangles(MeshData.BarkSubmesh), b.Triangles(MeshData.BarkSubmesh));
            CollectionAssert.AreEqual(a.Triangles(MeshData.LeafSubmesh), b.Triangles(MeshData.LeafSubmesh));
        }

        [Test]
        public void DifferentSeed_GivesDifferentMesh()
        {
            var a = TreeGenerator.Generate(new TreeDefinition { seed = 1 });
            var b = TreeGenerator.Generate(new TreeDefinition { seed = 2 });

            CollectionAssert.AreNotEqual(a.vertices, b.vertices);
        }

        [Test]
        public void BranchAndLeafCounts_FollowSettings()
        {
            var def = new TreeDefinition();
            var skeleton = TreeSkeleton.Generate(def);

            var level1 = def.branchLevels[0].count;
            var level2 = level1 * def.branchLevels[1].count;
            Assert.AreEqual(1, skeleton.branches.Count(b => b.level == 0));
            Assert.AreEqual(level1, skeleton.branches.Count(b => b.level == 1));
            Assert.AreEqual(level2, skeleton.branches.Count(b => b.level == 2));
            Assert.AreEqual(level2 * def.leaves.count, skeleton.leaves.Count);
        }

        [Test]
        public void ChildBranches_GrowFromTheirParent()
        {
            var skeleton = TreeSkeleton.Generate(new TreeDefinition());

            foreach (var branch in skeleton.branches.Where(b => b.parent >= 0))
            {
                var parent = skeleton.branches[branch.parent];
                Assert.AreEqual(branch.level - 1, parent.level);
                var origin = branch.nodes[0].position;
                var closest = Enumerable.Range(0, 101).Min(i => Vector3.Distance(parent.Sample(i / 100f).position, origin));
                Assert.Less(closest, parent.Length / 50f, "branch should start on its parent's center line");
            }
        }

        [Test]
        public void ZeroCountLevel_StopsBranching_AndLeavesMoveToLastLevel()
        {
            var def = new TreeDefinition();
            def.branchLevels[1].count = 0;
            var skeleton = TreeSkeleton.Generate(def);

            Assert.IsFalse(skeleton.branches.Any(b => b.level == 2));
            Assert.AreEqual(def.branchLevels[0].count * def.leaves.count, skeleton.leaves.Count);
        }

        [Test]
        public void DisabledLeaves_LeaveLeafSubmeshEmpty()
        {
            var def = new TreeDefinition();
            def.leaves.enabled = false;

            Assert.IsEmpty(TreeGenerator.Generate(def).Triangles(MeshData.LeafSubmesh));
        }

        [Test]
        public void CrossLeaves_DoubleTheLeafTriangles()
        {
            var quad = new TreeDefinition();
            var cross = new TreeDefinition();
            cross.leaves.shape = LeafShape.Cross;

            Assert.AreEqual(
                TreeGenerator.Generate(quad).Triangles(MeshData.LeafSubmesh).Count * 2,
                TreeGenerator.Generate(cross).Triangles(MeshData.LeafSubmesh).Count);
        }

        [Test]
        public void Mesh_IsWellFormed()
        {
            var data = TreeGenerator.Generate(new TreeDefinition());

            Assert.AreEqual(data.vertices.Count, data.normals.Count);
            Assert.AreEqual(data.vertices.Count, data.uvs.Count);
            Assert.IsTrue(data.vertices.All(IsFinite), "no NaN or infinite positions");
            Assert.IsTrue(data.normals.All(n => Mathf.Abs(n.magnitude - 1f) < 1e-3f), "normals are unit length");
            for (var s = 0; s < MeshData.SubmeshCount; s++)
            {
                var tris = data.Triangles(s);
                Assert.AreEqual(0, tris.Count % 3);
                Assert.IsTrue(tris.All(i => i >= 0 && i < data.vertices.Count), "indices in range");
            }
        }

        [Test]
        public void Triangles_FaceTheirVertexNormals()
        {
            var def = new TreeDefinition();
            def.leaves.canopyNormals = 0f; // canopy normals deliberately lean away from the card faces
            var data = TreeGenerator.Generate(def);

            for (var s = 0; s < MeshData.SubmeshCount; s++)
            {
                var tris = data.Triangles(s);
                for (var i = 0; i < tris.Count; i += 3)
                {
                    var v0 = data.vertices[tris[i]];
                    var face = Vector3.Cross(data.vertices[tris[i + 1]] - v0, data.vertices[tris[i + 2]] - v0);
                    if (face.sqrMagnitude < 1e-12f)
                        continue; // sliver at a sharp tip
                    var normal = data.normals[tris[i]] + data.normals[tris[i + 1]] + data.normals[tris[i + 2]];
                    Assert.Greater(Vector3.Dot(face, normal), 0f, $"submesh {s} triangle {i / 3} is wound inside out");
                }
            }
        }

        [Test]
        public void CanopyNormals_PointOutOfTheCrown()
        {
            var def = new TreeDefinition();
            def.leaves.canopyNormals = 1f;
            var data = TreeGenerator.Generate(def);

            var leafVertices = data.Triangles(MeshData.LeafSubmesh).Distinct().ToList();
            var center = leafVertices.Aggregate(Vector3.zero, (sum, i) => sum + data.vertices[i]) / leafVertices.Count;
            var outward = leafVertices.Count(i => Vector3.Dot(data.normals[i], data.vertices[i] - center) > 0f);
            Assert.Greater(outward, leafVertices.Count * 0.95f, "nearly every leaf normal faces out of the crown");
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void Outward_TurnsCardsFromTheSkyToTheSide(float outward)
        {
            var def = new TreeDefinition();
            def.leaves.outward = outward;
            var leaves = TreeSkeleton.Generate(def).leaves;

            var upness = leaves.Average(l => Mathf.Abs(Vector3.Dot(l.normal, Vector3.up)));
            if (outward == 0f)
                Assert.Greater(upness, 0.6f, "cards mostly face the sky");
            else
                Assert.Less(upness, 0.5f, "cards mostly face sideways");
        }

        // Straight horizontal limbs off a straight trunk, so "flat" means horizontal.
        static TreeDefinition HorizontalLimbs(float flatten)
        {
            var def = new TreeDefinition();
            def.trunk.crookedness = 0f;
            var limbs = new BranchLevelSettings { angle = 90f, angleVariance = 0f, gravity = 0f, crookedness = 0f };
            var twigs = new BranchLevelSettings { angle = 60f, gravity = 0f, crookedness = 0f, flatten = flatten };
            def.branchLevels = new[] { limbs, twigs };
            def.leaves.flatten = flatten;
            return def;
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void Flatten_SpreadsTwigsAndLeavesFlatAlongTheBranch(float flatten)
        {
            var skeleton = TreeSkeleton.Generate(HorizontalLimbs(flatten));
            var twigRise = skeleton.branches.Where(b => b.level == 2).Average(b => Mathf.Abs(b.nodes[0].tangent.y));
            var leafRise = skeleton.leaves.Average(l => Mathf.Abs(l.up.y));

            if (flatten == 0f)
            {
                Assert.Greater(twigRise, 0.3f, "twigs spiral up and down around the limb");
                Assert.Greater(leafRise, 0.3f, "leaves spiral up and down around the twig");
            }
            else
            {
                Assert.Less(twigRise, 0.01f, "twigs lie in the limb's horizontal plane");
                Assert.Less(leafRise, 0.01f, "leaves lie in the twig's horizontal plane");
            }
        }

        [Test]
        public void Flatten_KeepsTheAngleFromTheBranch()
        {
            var flat = TreeSkeleton.Generate(HorizontalLimbs(1f));
            foreach (var twig in flat.branches.Where(b => b.level == 2))
            {
                var limb = flat.branches[twig.parent];
                var angle = Vector3.Angle(limb.nodes[0].tangent, twig.nodes[0].tangent);
                Assert.That(angle, Is.InRange(60f - 10f - 0.5f, 60f + 10f + 0.5f)); // angle ± angleVariance
            }
        }

        [Test]
        public void Roots_AreOffByDefault_AndFollowTheirCount()
        {
            Assert.IsFalse(TreeSkeleton.Generate(new TreeDefinition()).branches.Any(b => b.level == Branch.RootLevel));

            var def = new TreeDefinition { roots = { count = 5 } };
            Assert.AreEqual(5, TreeSkeleton.Generate(def).branches.Count(b => b.level == Branch.RootLevel));
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void Roots_StayShallow_AndEndUnderground(float depth)
        {
            var def = new TreeDefinition { roots = { count = 6, depth = depth, crookedness = 1f } };
            var roots = TreeSkeleton.Generate(def).branches.Where(b => b.level == Branch.RootLevel).ToList();
            var baseRadius = def.trunk.radius * def.roots.radius;

            foreach (var root in roots)
            {
                Assert.That(root.nodes.Max(n => n.position.y + n.radius), Is.LessThanOrEqualTo(2f * baseRadius + 1e-4f), "never higher than its own thickness");
                var tip = root.nodes[root.nodes.Count - 1];
                Assert.That(tip.position.y + tip.radius * TreeMeshBuilder.RootSquash, Is.LessThan(0f), "the tip is buried");
                var reach = new Vector2(tip.position.x, tip.position.z).magnitude;
                Assert.That(reach, Is.GreaterThan(def.trunk.radius * 2f), "spreads well beyond the trunk");
            }
        }

        [Test]
        public void BrokenLimbs_KeepLivingBranchesLeavesAndRootsStable()
        {
            var def = new TreeDefinition { trunk = { height = 55f, radius = 1.1f }, roots = { count = 4 } };
            def.branchLevels[0].start = 0.5f;
            var live = TreeSkeleton.Generate(def);
            def.trunk.stubs = 13;
            var old = TreeSkeleton.Generate(def);
            var stubs = old.branches.Where(b => b.level == Branch.StubLevel).ToArray();
            Assert.AreEqual(def.trunk.stubs, stubs.Length);
            Assert.IsTrue(stubs.All(b => b.parent == 0 && b.nodes.Last().radius < b.radius));
            CollectionAssert.AreEqual(live.leaves, old.leaves);
            CollectionAssert.AreEqual(live.branches.SelectMany(b => b.nodes),
                old.branches.Where(b => b.level != Branch.StubLevel).SelectMany(b => b.nodes));
            var data = TreeMeshBuilder.Build(old, def);
            Assert.IsTrue(data.Triangles(0).All(i => i >= 0 && i < data.vertices.Count));
            Assert.IsTrue(data.normals.All(n => Mathf.Abs(n.sqrMagnitude - 1f) < 0.001f));
            def.trunk.stubStart = 0.6f;
            Assert.IsFalse(TreeSkeleton.Generate(def).branches.Any(b => b.level == Branch.StubLevel));
        }

        [Test]
        public void Forks_LeaveCrownAndPrimaryRootsAlone()
        {
            var def = new TreeDefinition { roots = { count = 7, buttress = 0.9f, segments = 12 } };
            var plain = TreeSkeleton.Generate(def);
            def.roots.forkChance = 1f;
            var forked = TreeSkeleton.Generate(def);
            CollectionAssert.AreEqual(plain.leaves.Select(l => l.position), forked.leaves.Select(l => l.position));
            var roots = forked.branches.Where(b => b.level == Branch.RootLevel).ToArray();
            Assert.AreEqual(14, roots.Length);
            CollectionAssert.AreEqual(plain.branches.Where(b => b.level == Branch.RootLevel).SelectMany(b => b.nodes),
                roots.Where(b => b.parent == 0).SelectMany(b => b.nodes));
            foreach (var fork in roots.Where(b => b.parent != 0))
            {
                var main = forked.branches[fork.parent];
                Assert.AreEqual(Branch.RootLevel, main.level);
                Assert.Less(fork.radius, main.radius);
                Assert.Less(fork.nodes.Last().position.y + fork.nodes.Last().radius, 0f);
            }
        }

        [TestCase(8)]
        [TestCase(30)]
        [TestCase(32)]
        public void Buttresses_CloseTheirSeamsAndBuryTheirEnds(int sides)
        {
            var def = new TreeDefinition { roots = { count = 8, buttress = 1f, segments = 12, forkChance = 1f } };
            def.mesh.radialSegments = sides;
            var skeleton = TreeSkeleton.Generate(def);
            var data = TreeMeshBuilder.Build(skeleton, def);
            int end = data.ground.Count;
            foreach (var root in skeleton.branches.AsEnumerable().Reverse().TakeWhile(b => b.level == Branch.RootLevel))
            {
                int stride = Mathf.Clamp(sides / 2, 8, root.parent == 0 ? 18 : 10) + 1;
                int first = end - root.nodes.Count * stride;
                for (int i = first; i < end; i += stride)
                {
                    Assert.AreEqual(data.vertices[i], data.vertices[i + stride - 1]);
                    Assert.AreEqual(data.normals[i], data.normals[i + stride - 1]);
                    Assert.AreEqual(1f, data.ground[i].x);
                }
                for (int i = end - stride; i < end; i++) Assert.Less(data.vertices[i].y, 0f);
                end = first;
            }
            Assert.IsTrue(data.normals.All(n => Mathf.Abs(n.sqrMagnitude - 1f) < 0.001f));
        }

        [Test]
        public void SaplingForks_KeepValidNormalsAtSmallScale()
        {
            var def = new TreeDefinition
            {
                trunk = { radius = 0.01f, height = 0.4f },
                roots = { count = 8, segments = 16, buttress = 1f, forkChance = 1f, radius = 0.05f },
                mesh = { radialSegments = 36 },
            };
            var mesh = TreeGenerator.Generate(def);
            for (int i = 0; i < mesh.ground.Count; i++)
                if (mesh.ground[i].x == 1f)
                    Assert.AreEqual(1f, mesh.normals[i].sqrMagnitude, 1e-4f);
        }

        [Test]
        public void Buttresses_LightTheTrunkShoulderAndFadeBeforeTheCrown()
        {
            var def = new TreeDefinition
            {
                trunk = { flare = 0.9f, crookedness = 0f, segments = 48 },
                mesh = { fluting = 0.8f },
                roots = { count = 6, buttress = 1f },
            };
            var data = TreeMeshBuilder.Build(TreeSkeleton.Generate(def), def);
            int stride = def.mesh.radialSegments + 1;
            for (int j = 0; j < stride; j++)
            {
                Vector3 grain = data.vertices[j + stride] - data.vertices[j];
                Assert.AreEqual(0f, Vector3.Dot(grain, data.normals[j]), 1e-5f);
                Assert.Greater(data.normals[j].y, 0f);
                Assert.AreEqual(1f, data.ground[j].x);
                Assert.AreEqual(def.trunk.radius, data.ground[j].y);
                for (int i = 1; i <= def.trunk.segments; i++)
                    Assert.LessOrEqual(data.ground[i * stride + j].x, data.ground[(i - 1) * stride + j].x);
                Assert.AreEqual(0f, data.ground[def.trunk.segments * stride + j].x);
            }
            def.roots.count = 0;
            Assert.IsEmpty(TreeMeshBuilder.Build(TreeSkeleton.Generate(def), def).ground);
        }

        [Test]
        public void Roots_DontChangeTheRestOfTheTree()
        {
            var plain = TreeSkeleton.Generate(new TreeDefinition());
            var rooted = TreeSkeleton.Generate(new TreeDefinition { roots = { count = 4 } });

            CollectionAssert.AreEqual(plain.leaves.Select(l => l.position), rooted.leaves.Select(l => l.position));
        }

        [Test]
        public void FollowLength_GivesShortBranchesFewerSmallerLeaves()
        {
            // One level of limbs that shorten a lot towards the top, carrying the leaves directly.
            TreeDefinition Conical(float followLength) => new TreeDefinition
            {
                branchLevels = new[] { new BranchLevelSettings { count = 20, lengthAtEnd = 0.1f, lengthVariance = 0f } },
                leaves = { count = 8, sizeVariance = 0f, followLength = followLength },
            };
            var even = TreeSkeleton.Generate(Conical(0f));
            var follow = TreeSkeleton.Generate(Conical(1f));

            Assert.AreEqual(20 * 8, even.leaves.Count);
            Assert.Less(follow.leaves.Count, even.leaves.Count * 0.8f, "short limbs carry fewer leaves");
            Assert.Greater(follow.leaves.Count, 0);
            Assert.LessOrEqual(follow.leaves.Max(l => l.size), even.leaves[0].size + 1e-4f, "the longest limb keeps full-size leaves");
            var middle = (follow.leaves.Min(l => l.position.y) + follow.leaves.Max(l => l.position.y)) * 0.5f;
            var low = follow.leaves.Where(l => l.position.y < middle).ToList();
            var high = follow.leaves.Where(l => l.position.y >= middle).ToList();
            Assert.Greater(low.Count, high.Count, "more leaves on the long lower limbs");
            Assert.Greater(low.Average(l => l.size), high.Average(l => l.size), "and bigger ones");
        }

        [Test]
        public void FollowLength_Off_LeavesTheTreeAsItWas()
        {
            var def = new TreeDefinition();
            Assert.AreEqual(0f, def.leaves.followLength, "off by default, so saved designs keep their look");
            var a = TreeSkeleton.Generate(def);
            var b = TreeSkeleton.Generate(def.Clone());
            CollectionAssert.AreEqual(a.leaves.Select(l => l.size), b.leaves.Select(l => l.size));
        }

        [Test]
        public void DefaultTree_StaysLightweight()
        {
            Assert.Less(TreeGenerator.Generate(new TreeDefinition()).TriangleCount, 10000);
        }

        [Test]
        public void MaxLevels_IsEnforced()
        {
            var def = new TreeDefinition
            {
                branchLevels = Enumerable.Range(0, 5).Select(_ => new BranchLevelSettings { count = 2 }).ToArray(),
            };
            var skeleton = TreeSkeleton.Generate(def);

            Assert.AreEqual(TreeDefinition.MaxBranchLevels, skeleton.branches.Max(b => b.level));
        }

        static readonly LeafCell[] TwoSeasons =
        {
            new LeafCell { uvRect = new Rect(0f, 0f, 0.5f, 1f), pivot = new Vector2(0.5f, 0f), aspect = 0.5f, weight = 1f },
            new LeafCell { uvRect = new Rect(0.5f, 0f, 0.5f, 1f), pivot = new Vector2(0.5f, 0f), aspect = 0.5f, weight = 1f, autumn = true },
        };

        [TestCase(0f, 0)]
        [TestCase(1f, 1)]
        public void Autumn_PicksMatchingCells(float autumn, int expectedCell)
        {
            var def = new TreeDefinition();
            def.leaves.autumn = autumn;

            CollectionAssert.AreEquivalent(new[] { expectedCell }, TreeSkeleton.Generate(def, TwoSeasons).leaves.Select(l => l.cell).Distinct());
        }

        [Test]
        public void Autumn_HalfwayMixesCells()
        {
            var def = new TreeDefinition();
            def.leaves.autumn = 0.5f;
            var leaves = TreeSkeleton.Generate(def, TwoSeasons).leaves;

            var share = leaves.Count(l => l.cell == 1) / (float)leaves.Count;
            Assert.AreEqual(0.5f, share, 0.1f);
        }

        [Test]
        public void ZeroWeightCells_AreNeverPicked()
        {
            var cells = TwoSeasons.ToArray();
            cells[0].weight = 0f;

            Assert.IsTrue(TreeSkeleton.Generate(new TreeDefinition(), cells).leaves.All(l => l.cell == 1),
                "with the only summer cell disabled, summer leaves fall back to any enabled cell");
        }

        [Test]
        public void CellWeights_SetTheMix_AndZeroLeavesACellOut()
        {
            var cells = new[] { LeafCell.FullTexture, LeafCell.FullTexture, LeafCell.FullTexture };
            var def = new TreeDefinition { leaves = { cellWeights = new[] { 0f, 3f } } }; // the third counts as 1

            var leaves = TreeSkeleton.Generate(def, cells).leaves;

            Assert.IsFalse(leaves.Any(l => l.cell == 0));
            var second = leaves.Count(l => l.cell == 1);
            var third = leaves.Count(l => l.cell == 2);
            Assert.AreEqual(3f, (float)second / third, 0.6f);
        }

        [Test]
        public void LeafCards_UseTheirCellsUvsAndProportions()
        {
            var def = new TreeDefinition();
            def.leaves.autumn = 1f;
            var data = TreeGenerator.Generate(def, TwoSeasons);

            var leafVerts = data.Triangles(MeshData.LeafSubmesh).Distinct().ToList();
            Assert.IsTrue(leafVerts.All(i => data.uvs[i].x >= 0.5f && data.uvs[i].x <= 1f), "UVs stay in the autumn cell");

            // First card: v0..v3 are bottom-left, top-left, top-right, bottom-right.
            var first = leafVerts.Min();
            var height = Vector3.Distance(data.vertices[first], data.vertices[first + 1]);
            var width = Vector3.Distance(data.vertices[first], data.vertices[first + 3]);
            Assert.AreEqual(0.5f, width / height, 1e-3f);
        }

        static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    }
}
