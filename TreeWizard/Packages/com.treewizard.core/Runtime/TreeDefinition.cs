using System;
using UnityEngine;

namespace TreeWizard
{
    /// <summary>
    /// Everything needed to generate a tree. Plain serializable data, so it works in the
    /// inspector, in ScriptableObjects and as JSON (JsonUtility) in the standalone app.
    /// </summary>
    [Serializable]
    public class TreeDefinition
    {
        public const int MaxBranchLevels = 3;

        [Tooltip("Same seed and settings always give the same tree.")]
        public int seed = 1;

        public TrunkSettings trunk = new TrunkSettings();
        public RootSettings roots = new RootSettings();

        [Tooltip("Up to three levels. Each level grows off every branch of the level before it.")]
        public BranchLevelSettings[] branchLevels =
        {
            new BranchLevelSettings(),
            new BranchLevelSettings
            {
                count = 6,
                start = 0.2f,
                angle = 40f,
                length = 0.4f,
                lengthAtEnd = 0.6f,
                radius = 0.6f,
                gravity = 0.05f,
                segments = 4,
            },
        };

        public LeafSettings leaves = new LeafSettings();
        public MeshSettings mesh = new MeshSettings();

        /// <summary>Deep copy.</summary>
        public TreeDefinition Clone() => JsonUtility.FromJson<TreeDefinition>(JsonUtility.ToJson(this));
    }

    [Serializable]
    public class TrunkSettings
    {
        [Min(0.1f)] public float height = 6f;

        [Tooltip("Radius at the base, above the flare.")]
        [Min(0.01f)] public float radius = 0.25f;

        [Tooltip("Radius at the top, as a fraction of the base radius.")]
        [Range(0f, 1f)] public float tipRadius = 0.1f;

        [Tooltip("Extra radius at ground level, as a fraction of the base radius.")]
        [Range(0f, 2f)] public float flare = 0.6f;

        [Tooltip("How far up the flare reaches, as a fraction of the height.")]
        [Range(0f, 0.5f)] public float flareHeight = 0.1f;

        [Range(0f, 1f)] public float crookedness = 0.15f;

        [Tooltip("Broken, leafless limbs left on the trunk below the live crown.")]
        [Range(0, 32)] public int stubs;

        [Tooltip("Lowest branch remnant, as a fraction of trunk height.")]
        [Range(0f, 1f)] public float stubStart = 0.12f;

        [Tooltip("Maximum reach of a simple stub in trunk radii. Forked deadwood can reach farther.")]
        [Range(0.2f, 5f)] public float stubLength = 1.65f;

        [Tooltip("Chance that upper stubs keep a longer, bare limb with broken forks. Requires Stubs below the live crown.")]
        [Range(0f, 1f)] public float deadwood;

        [Tooltip("Vary the width, exposed side and lower edge of the crown with the seed. Only affects the first branch level.")]
        [Range(0f, 1f)] public float crownVariation;

        [Tooltip("Rings along the trunk.")]
        [Range(2, 64)] public int segments = 10;
    }

    [Serializable]
    public class RootSettings
    {
        [Tooltip("Shallow roots spreading from the base, sinking into the ground along their length so they blend with terrain. 0 for none.")]
        [Range(0, 16)] public int count;

        [Tooltip("How far roots reach, as a multiple of the trunk's base radius.")]
        [Range(0.5f, 20f)] public float length = 4f;

        [Range(0f, 1f)] public float lengthVariance = 0.3f;

        [Tooltip("Thickness where a root leaves the trunk, as a fraction of the trunk's base radius.")]
        [Range(0.05f, 1f)] public float radius = 0.5f;

        [Tooltip("How soon roots sink into the ground. 0: half buried about halfway along. 1: under the surface by halfway. Tips are always buried.")]
        [Range(0f, 1f)] public float depth = 0.75f;

        [Tooltip("Snaking from side to side.")]
        [Range(0f, 1f)] public float crookedness = 0.5f;

        [Tooltip("Raised, fluted ridges merging into the trunk and spreading at the soil. Zero keeps the original round roots.")]
        [Range(0f, 1f)] public float buttress;

        [Tooltip("Carry each primary root up the lower trunk as a tall rib. Needs Buttress above zero. Try 20 or more trunk sides on a large tree.")]
        [Range(0f, 1f)] public float ribs;

        [Tooltip("Join the trunk, buttresses and forks into one surface. Requires Buttress and Ribs above zero. Best with at least 24 trunk sides.")]
        public bool fuseRoots;

        [Tooltip("Chance of a finer, sideways fork on each surface root. Independent of the crown seed.")]
        [Range(0f, 1f)] public float forkChance;

        [Tooltip("Rings along each root.")]
        [Range(2, 16)] public int segments = 6;
    }

    [Serializable]
    public class BranchLevelSettings
    {
        [Tooltip("Branches per parent branch.")]
        [Min(0)] public int count = 14;

        [Tooltip("Where branches start along the parent (0 = base, 1 = tip).")]
        [Range(0f, 1f)] public float start = 0.3f;

        [Tooltip("Where branches stop along the parent (0 = base, 1 = tip).")]
        [Range(0f, 1f)] public float end = 0.95f;

        [Tooltip("Angle away from the parent, in degrees.")]
        [Range(0f, 180f)] public float angle = 55f;

        [Range(0f, 90f)] public float angleVariance = 10f;

        [Tooltip("How much the upper branches turn towards the parent's direction. Use on the trunk to form an upright crown.")]
        [Range(0f, 1f)] public float tipLift;

        [Tooltip("0: branches spiral all around the parent. 1: they spread flat to either side, giving layered sprays like a spruce. Has no effect on a vertical parent.")]
        [Range(0f, 1f)] public float flatten;

        [Tooltip("Length as a fraction of the parent's length.")]
        [Range(0f, 2f)] public float length = 0.45f;

        [Tooltip("Length multiplier for branches at the end of the range. Below 1 gives a conical shape.")]
        [Range(0f, 2f)] public float lengthAtEnd = 0.4f;

        [Range(0f, 1f)] public float lengthVariance = 0.2f;

        [Tooltip("Base radius as a fraction of the parent's radius where it attaches.")]
        [Range(0.05f, 1f)] public float radius = 0.55f;

        [Tooltip("Positive droops towards the ground, negative reaches up.")]
        [Range(-1f, 1f)] public float gravity = 0.15f;

        [Tooltip("Turn the outer part of the branch back toward the sky. Combine with positive gravity for a hanging bough with a lifted tip.")]
        [Range(0f, 1f)] public float upsweep;

        [Range(0f, 1f)] public float crookedness = 0.2f;

        [Tooltip("Rings along each branch.")]
        [Range(2, 32)] public int segments = 6;

        /// <summary>Sensible starting values for a newly added outer level: fewer, shorter, simpler twigs.</summary>
        public static BranchLevelSettings OuterLevel() => new BranchLevelSettings { count = 4, length = 0.35f, segments = 3 };
    }

    public enum LeafShape
    {
        /// <summary>One double-sided card.</summary>
        Quad,
        /// <summary>Two crossed double-sided cards, fuller from every angle.</summary>
        Cross,
        /// <summary>A gently arched spray folded either side of its stem.</summary>
        Spray,
    }

    [Serializable]
    public class LeafSettings
    {
        public bool enabled = true;

        [Tooltip("Leaves per outermost branch.")]
        [Min(0)] public int count = 8;

        [Tooltip("Where leaves start along the branch (0 = base, 1 = tip).")]
        [Range(0f, 1f)] public float start = 0.3f;

        [Tooltip("Card height. Width follows the leaf texture's proportions.")]
        [Min(0.01f)] public float size = 0.4f;

        [Range(0f, 1f)] public float sizeVariance = 0.3f;

        [Tooltip("Gives short branches fewer, smaller leaves: each branch's leaf count scales with its length relative to the " +
                 "longest branch, and leaf size with the square root of that. For crowns that are widest at the foot, like " +
                 "conifers and giant redwoods. 0: every branch gets the same.")]
        [Range(0f, 1f)] public float followLength;

        [Tooltip("Minimum leaves kept on short branches when following length. Never exceeds Count.")]
        [Min(0)] public int minimumCount;

        [Tooltip("Angle away from the branch, in degrees.")]
        [Range(0f, 90f)] public float angle = 45f;

        [Tooltip("0: leaves spiral all around the branch. 1: they spread flat to either side, like the shoots on a fir branch or a fern frond.")]
        [Range(0f, 1f)] public float flatten;

        public LeafShape shape = LeafShape.Quad;

        [Tooltip("0: cards face the sky. 1: cards face away from the trunk, which looks fuller from the side.")]
        [Range(0f, 1f)] public float outward = 0.5f;

        [Tooltip("Bends leaf lighting outward from the crown's centre, so the canopy shades as one rounded mass instead of flat cards.")]
        [Range(0f, 1f)] public float canopyNormals = 0.6f;

        [Tooltip("Share of leaves using the leaf atlas's autumn cells.")]
        [Range(0f, 1f)] public float autumn;

        [Tooltip("How often each leaf atlas cell is used, by cell index, on top of the atlas's own weights. 0 leaves a cell out; " +
                 "missing entries count as 1. Edited in the Leaf Mix section.")]
        [HideInInspector] public float[] cellWeights = Array.Empty<float>();
    }

    [Serializable]
    public class MeshSettings
    {
        [Tooltip("Sides around the trunk. Branches use fewer, scaled by their radius.")]
        [Range(3, 32)] public int radialSegments = 8;

        [Range(3, 16)] public int minRadialSegments = 4;

        [Tooltip("Whole repeats of bark around the trunk. Also scales vertically to preserve the grain.")]
        [Range(1, 8)] public int trunkTiles = 1;

        [Tooltip("Ridges around the lower trunk, fading out above the flare. Use at least 16 sides for broad trunks.")]
        [Range(0f, 1f)] public float fluting;
    }
}
