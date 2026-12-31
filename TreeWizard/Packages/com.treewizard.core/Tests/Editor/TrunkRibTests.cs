using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TreeWizard.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TreeWizard.Editor.Tests
{
    public class TrunkRibTests
    {
        static TreeDefinition Giant() => new TreeDefinition
        {
            trunk = { height = 55f, radius = 1.7f, flare = 0.9f, flareHeight = 0.078f, segments = 47, crookedness = 0f },
            roots = { count = 7, buttress = 0.9f, ribs = 1f, forkChance = 0.65f, radius = 0.46f, segments = 12 },
            mesh = { radialSegments = 28, fluting = 0.82f, trunkTiles = 3 }
        };

        [Test]
        public void Redwood_ExposesRibsInDesignerAndOldFilesDefaultToZero()
        {
            var preset = AssetDatabase.LoadAssetAtPath<TreePreset>(
                "Packages/com.treewizard.core/Presets/Redwood/Redwood.asset");
            Assert.Greater(preset.definition.roots.buttress, 0f);
            var shape = preset.definition.Clone();
            Assert.Greater(shape.roots.ribs, 0f);
            var panel = new TreeSettingsPanel { Definition = shape };
            var control = panel.Query<Slider>().ToList().Single(s => s.label == "Ribs");
            Assert.AreEqual(shape.roots.ribs, control.value);
            shape.roots.ribs = 0.25f;
            panel.Refresh();
            Assert.AreEqual(0.25f, control.value);
            var previous = JsonUtility.FromJson<RootSettings>("{\"count\":6,\"buttress\":1}");
            Assert.AreEqual(0f, previous.ribs);
        }

        [Test]
        public void Ribs_FollowPrimaryRootAndLeaveCrownAlone()
        {
            var def = Giant();
            def.roots.count = 1;
            def.roots.forkChance = 0f;
            def.roots.crookedness = 0f;
            def.roots.lengthVariance = 0f;
            def.mesh.fluting = 0f;
            var skeleton = TreeSkeleton.Generate(def);
            var shaped = TreeMeshBuilder.Build(skeleton, def);
            var flat = def.Clone();
            flat.roots.ribs = 0f;
            var old = TreeGenerator.Generate(flat);
            var root = skeleton.branches.Single(b => b.level == Branch.RootLevel);
            var direction = Vector3.ProjectOnPlane(root.nodes[0].position, Vector3.up).normalized;
            var foot = shaped.vertices.Take(shaped.ground.Count)
                .Where(v => Mathf.Abs(v.y) < 1e-5f)
                .OrderByDescending(v => v.sqrMagnitude).First();
            Assert.Greater(foot.magnitude, def.trunk.radius * (1f + def.trunk.flare));
            Assert.Less(Vector3.Angle(foot, direction), 5f);
            CollectionAssert.AreEqual(old.vertices.Skip(old.ground.Count), shaped.vertices.Skip(shaped.ground.Count));
            CollectionAssert.AreEqual(old.vertices.Where(v => v.y > 12f), shaped.vertices.Where(v => v.y > 12f));
            CollectionAssert.AreEqual(shaped.vertices, TreeGenerator.Generate(def.Clone()).vertices);
            def.roots.buttress = flat.roots.buttress = 0f;
            CollectionAssert.AreEqual(TreeGenerator.Generate(flat).vertices, TreeGenerator.Generate(def).vertices);
        }

        [TestCase(3, 2)]
        [TestCase(8, 10)]
        [TestCase(29, 47)]
        [TestCase(32, 64)]
        public void Ribs_HaveAClosedJoinAndContinuousSeam(int sides, int segments)
        {
            var def = Giant();
            def.branchLevels = null;
            def.leaves.enabled = false;
            def.trunk.segments = segments;
            def.mesh.radialSegments = sides;
            var skeleton = TreeSkeleton.Generate(def);
            var data = TreeMeshBuilder.Build(skeleton, def);
            Assert.AreEqual(data.vertices.Count, data.ground.Count);
            Assert.IsTrue(data.normals.All(n => Mathf.Abs(n.sqrMagnitude - 1f) < 1e-4f));
            Assert.IsTrue(data.uvs.All(p => float.IsFinite(p.x) && float.IsFinite(p.y)));
            int count = data.vertices.Count;
            foreach (var root in skeleton.branches.Where(b => b.level == Branch.RootLevel))
                count -= root.nodes.Count * (Mathf.Clamp(sides / 2, 8, root.parent == 0 ? 18 : 10) + 1);

            // Weld the two UV edges for the purpose of the topology check. The
            // lower rim at ground level is the trunk's only open boundary.
            var weld = new int[count];
            int start = 0;
            for (int i = 0; i < count; i++)
            {
                if (data.uvs[i].x == 0f) start = i;
                weld[i] = data.uvs[i].x == def.mesh.trunkTiles ? start : i;
                if (i == weld[i]) continue;
                Assert.Less(Vector3.Distance(data.vertices[i], data.vertices[start]), 1e-5f);
                Assert.Less(Vector3.Distance(data.normals[i], data.normals[start]), 1e-5f);
            }
            var edges = new Dictionary<(int, int), int>();
            void Add(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                edges.TryGetValue(key, out int uses);
                edges[key] = uses + 1;
            }
            var tris = data.Triangles(MeshData.BarkSubmesh);
            for (int i = 0; i < tris.Count && tris[i] < count; i += 3)
            {
                int a = weld[tris[i]], b = weld[tris[i + 1]], c = weld[tris[i + 2]];
                Add(a, b); Add(b, c); Add(c, a);
            }
            int boundary = 0;
            foreach (var edge in edges)
            {
                if (edge.Value == 2) continue;
                Assert.AreEqual(1, edge.Value);
                Assert.AreEqual(0f, data.vertices[edge.Key.Item1].y, 1e-6f);
                Assert.AreEqual(0f, data.vertices[edge.Key.Item2].y, 1e-6f);
                boundary++;
            }
            Assert.AreEqual(2 * sides, boundary);
        }
    }
}
