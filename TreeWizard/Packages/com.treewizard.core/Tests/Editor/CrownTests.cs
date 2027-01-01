using System.Linq;
using NUnit.Framework;
using TreeWizard.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TreeWizard.Editor.Tests
{
    public class CrownTests
    {
        static TreePreset Preset(string name) => AssetDatabase.LoadAssetAtPath<TreePreset>(
            $"Packages/com.treewizard.core/Presets/{name}/{name}.asset");

        [Test]
        public void OldRedwood_HasItsOwnAtlasAndKeepsTheOriginalPreset()
        {
            var old = Preset("Old Redwood");
            var standard = Preset("Redwood");
            Assert.IsFalse(standard.definition.roots.fuseRoots);
            Assert.IsTrue(old.definition.roots.fuseRoots);
            Assert.AreNotSame(standard.barkMaterial, old.barkMaterial);
            var bark = old.barkMaterial.GetTexture("_BaseMap");
            var normal = old.barkMaterial.GetTexture("_BumpMap");
            Assert.NotNull(bark);
            Assert.NotNull(normal);
            Assert.AreEqual(TextureWrapMode.Repeat, bark.wrapMode);
            Assert.AreEqual(bark.width, normal.width);
            Assert.AreNotSame(standard.leafAtlas, old.leafAtlas);
            Assert.AreEqual(8, old.leafAtlas.cells.Count);
            Assert.IsTrue(old.leafAtlas.cells.All(c => c.weight > 0f && !c.autumn && c.pivot.y < 0.1f));
            Assert.AreSame(old.leafAtlas.texture, old.leafMaterial.GetTexture("_BaseMap"));
            Assert.AreEqual(0f, standard.definition.trunk.crownVariation);
            Assert.AreEqual(0f, standard.definition.trunk.deadwood);
            Assert.AreEqual(0f, standard.definition.branchLevels[0].upsweep);
        }

        [Test]
        public void Controls_DefaultToZeroOnOlderDesignsAndRoundTripInTheDesigner()
        {
            var trunk = JsonUtility.FromJson<TrunkSettings>("{\"stubs\":10}");
            var level = JsonUtility.FromJson<BranchLevelSettings>("{\"gravity\":0.2}");
            Assert.AreEqual(0f, trunk.crownVariation);
            Assert.AreEqual(0f, trunk.deadwood);
            Assert.AreEqual(0f, level.upsweep);
            var d = Preset("Old Redwood").definition.Clone();
            var panel = new TreeSettingsPanel { Definition = d };
            var fuse = panel.Query<Toggle>().ToList().Single(t => t.label == "Fuse Roots");
            Assert.IsTrue(fuse.value);
            d.roots.fuseRoots = false;
            panel.Refresh();
            Assert.IsFalse(fuse.value);
            Assert.IsFalse(JsonUtility.FromJson<RootSettings>("{\"count\":6}").fuseRoots);
            var controls = panel.Query<Slider>().ToList();
            void Verify(string label, float value)
            {
                Assert.Greater(value, 0f);
                var control = controls.Single(s => s.label == label);
                Assert.AreEqual(value, control.value, 0.0001f);
            }
            Verify("Deadwood", d.trunk.deadwood);
            Verify("Crown Variation", d.trunk.crownVariation);
            Verify("Upsweep", d.branchLevels[0].upsweep);
        }

        [Test]
        public void CrownVariation_PreservesAttachmentSitesAndRoots()
        {
            var d = Preset("Old Redwood").definition.Clone();
            var grown = TreeSkeleton.Generate(d);
            d.trunk.crownVariation = 0f;
            var plain = TreeSkeleton.Generate(d);
            CollectionAssert.AreEqual(plain.branches.Where(b => b.level <= 0).SelectMany(b => b.nodes),
                grown.branches.Where(b => b.level <= 0).SelectMany(b => b.nodes));
            var first = plain.branches.Where(b => b.level == 1).ToList();
            var second = grown.branches.Where(b => b.level == 1).ToList();
            CollectionAssert.AreEqual(first.Select(b => b.nodes[0].position), second.Select(b => b.nodes[0].position));
            Assert.IsTrue(first.Where((b, i) => b.Length > second[i].Length * 1.2f).Any());
            Assert.IsTrue(first.Where((b, i) => b.Length < second[i].Length * 0.95f).Any());
        }

        [Test]
        public void Upsweep_LiftsTipsWithoutStretchingBranches()
        {
            var d = Preset("Old Redwood").definition.Clone();
            var level = d.branchLevels[0];
            level.angle = 90f;
            level.angleVariance = level.tipLift = level.crookedness = level.upsweep = 0f;
            level.gravity = 0.4f;
            var drooping = TreeSkeleton.Generate(d).branches[1];
            level.upsweep = 0.7f;
            var swept = TreeSkeleton.Generate(d).branches[1];
            Assert.AreEqual(drooping.Length, swept.Length);
            CollectionAssert.AreEqual(drooping.nodes.Take(4).Select(n => n.position), swept.nodes.Take(4).Select(n => n.position));
            Assert.Greater(swept.nodes.Last().position.y, drooping.nodes.Last().position.y);
            Assert.Greater(swept.nodes.Last().tangent.y, 0f);
        }

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(13)]
        public void Deadwood_StaysAttachedAndLeavesTheLiveTreeAlone(int seed)
        {
            var preset = Preset("Old Redwood");
            var d = preset.definition.Clone();
            d.seed = seed;
            d.trunk.deadwood = 0f;
            var plain = TreeSkeleton.Generate(d, preset.leafAtlas.cells);
            d.trunk.deadwood = 1f;
            var grown = TreeSkeleton.Generate(d, preset.leafAtlas.cells);
            CollectionAssert.AreEqual(plain.leaves, grown.leaves);
            CollectionAssert.AreEqual(plain.branches.Where(b => b.level != Branch.StubLevel).SelectMany(b => b.nodes),
                grown.branches.Where(b => b.level != Branch.StubLevel).SelectMany(b => b.nodes));
            var stubs = grown.branches.Where(b => b.level == Branch.StubLevel).ToList();
            Assert.AreEqual(d.trunk.stubs, stubs.Count(b => b.parent == 0));
            Assert.Greater(stubs.Count, d.trunk.stubs);
            foreach (var fork in stubs.Where(b => b.parent > 0))
            {
                var parent = grown.branches[fork.parent];
                Assert.AreEqual(Branch.StubLevel, parent.level);
                var origin = fork.nodes[0].position;
                float error = Enumerable.Range(0, 101).Min(i => Vector3.Distance(parent.Sample(i / 100f).position, origin));
                Assert.Less(error, parent.Length / 100f);
                Assert.Less(fork.radius, parent.radius);
            }
            var mesh = TreeMeshBuilder.Build(grown, d, preset.leafAtlas.cells);
            Assert.AreEqual(mesh.ground.Count, mesh.Triangles(MeshData.BarkSubmesh).Max() + 1);
            Assert.IsTrue(mesh.normals.All(v => Mathf.Abs(v.sqrMagnitude - 1f) < 0.001f));
            Assert.IsTrue(mesh.vertices.All(v => v.sqrMagnitude < 10000f));
            d.trunk.stubs = 0;
            Assert.IsFalse(TreeSkeleton.Generate(d).branches.Any(b => b.level == Branch.StubLevel));
        }
    }
}
