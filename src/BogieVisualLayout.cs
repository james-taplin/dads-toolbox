using System.Collections.Generic;
using System.Reflection;
using DV.Util;
using UnityEngine;
using UnityEngine.Animations;

namespace DadsToolbox.BogieVisuals
{
    // A native pose and the smoothed pose drawn in its place.
    internal sealed class PosePair
    {
        public Vector3 from, to;
        public Quaternion fromRotation = Quaternion.identity, toRotation = Quaternion.identity;
        public bool changed;
        public void Reset(Transform source)
        { from = to = source.position; fromRotation = toRotation = source.rotation; changed = false; }
        public Vector3 Move(Vector3 point) { return changed ? to + Turn() * (point - from) : point; }
        public Quaternion Turn() { return toRotation * Quaternion.Inverse(fromRotation); }
    }

    internal sealed class VisualPart
    {
        public Transform transform, parent;
        public PosePair owner;
        public int depth;
        Vector3 localPosition; Quaternion localRotation; bool applied;

        public void Apply(Vector3 position, Quaternion rotation)
        {
            localPosition = transform.localPosition; localRotation = transform.localRotation; applied = true;
            transform.SetPositionAndRotation(position, rotation);
        }
        public void Restore()
        {
            if (!applied) return;
            applied = false;
            if (!transform) return;
            transform.localPosition = localPosition; transform.localRotation = localRotation;
        }
    }

    internal sealed class BogieRig
    {
        public Bogie bogie;
        public int children;
        public readonly PosePair pose = new PosePair();
    }

    // A visual outside the bogie that a constraint or position sync ties to it,
    // such as an articulated front engine or side rods.
    internal sealed class Follower
    {
        public Transform transform;
        public int depth;
        public readonly PosePair pose = new PosePair();
        public readonly List<Tie> ties = new List<Tie>();
    }
    internal sealed class Tie
    {
        public IConstraint constraint;          // null for a PositionSyncConsumer
        public Transform[] sources;
        public PosePair[] owners;               // null where the source isn't a smoothed part
    }

    // Everything on one vehicle that may be turned while a frame is drawn. Built
    // once from the native hierarchy. Physics objects are never included.
    internal sealed class VisualLayout
    {
        static readonly FieldInfo Provider = typeof(PositionSyncConsumer).GetField("providerTransform", BindingFlags.NonPublic | BindingFlags.Instance);
        public readonly TrainCar car;
        public float mappedAt;
        public readonly List<BogieRig> bogies = new List<BogieRig>();
        public readonly List<Follower> followers = new List<Follower>();
        public readonly List<VisualPart> parts = new List<VisualPart>();
        readonly HashSet<Transform> nativeOnly = new HashSet<Transform>();
        readonly List<Component> scratch = new List<Component>();

        public VisualLayout(TrainCar car)
        {
            this.car = car;
            foreach (var coupling in car.GetComponentsInChildren<VisualCouplerInit>(true))
            {
                // Native chain and hoses can be reparented away from their coupler.
                if (coupling.chain) nativeOnly.Add(coupling.chain);
                if (coupling.hoses) nativeOnly.Add(coupling.hoses);
            }
            foreach (var bogie in car.Bogies)
            {
                if (!bogie || bogie.GetComponentInParent<TrainCar>() != car) continue;
                var rig = new BogieRig { bogie = bogie, children = bogie.transform.childCount };
                bogies.Add(rig);
                foreach (Transform child in bogie.transform) AddParts(child, rig.pose);
            }
            FindFollowers();
            parts.Sort((a, b) => a.depth.CompareTo(b.depth));
        }

        // False once the game or another mod has rearranged what was mapped.
        public bool Valid()
        {
            foreach (var rig in bogies)
                if (!rig.bogie || rig.bogie.transform.childCount != rig.children) return false;
            foreach (var part in parts)
                if (!part.transform || part.transform.parent != part.parent) return false;
            foreach (var follower in followers) if (!follower.transform) return false;
            return true;
        }

        void AddParts(Transform root, PosePair owner)
        {
            var found = new List<Transform>();
            if (Scan(root, found)) found.Add(root);
            foreach (var item in found)
                if (item.GetComponentInChildren<Renderer>(true))
                    parts.Add(new VisualPart { transform = item, parent = item.parent, owner = owner, depth = Depth(item) });
        }

        // True when the whole branch is visual only. Otherwise 'found' receives the
        // visual-only branches inside it, and the rest stays exactly as it is.
        bool Scan(Transform node, List<Transform> found)
        {
            int mark = found.Count;
            bool free = !Blocks(node);
            for (int i = 0; i < node.childCount; i++)
            {
                var child = node.GetChild(i);
                if (Scan(child, found)) found.Add(child); else free = false;
            }
            if (free) found.RemoveRange(mark, found.Count - mark);
            return free;
        }
        bool Blocks(Transform node)
        {
            if (nativeOnly.Contains(node)) return true;
            scratch.Clear(); node.GetComponents(scratch);
            foreach (var component in scratch)
                if (component is Rigidbody || component is Collider || component is Joint || component is TrainCar ||
                    component is Bogie || component is Coupler || component is VisualCouplerInit ||
                    component is ChainCouplerInteraction || component is CouplingHoseRig || component is BufferControllerBase) return true;
            return false;
        }

        void FindFollowers()
        {
            var byNode = new Dictionary<Transform, Follower>();
            var candidates = new List<Component>();
            foreach (var consumer in car.GetComponentsInChildren<PositionSyncConsumer>(true)) candidates.Add(consumer);
            foreach (var constraint in car.GetComponentsInChildren<IConstraint>(true)) candidates.Add((Component)constraint);
            foreach (var component in candidates)
            {
                var node = component.transform;
                // Anything inside a bogie already moves with it.
                if (component.GetComponentInParent<Bogie>() || component.GetComponentInParent<TrainCar>() != car || node == car.transform) continue;
                Follower follower;
                if (!byNode.TryGetValue(node, out follower))
                { follower = new Follower { transform = node, depth = Depth(node) }; byNode.Add(node, follower); }
                follower.ties.Add(new Tie { constraint = component as IConstraint, sources = SourcesOf(component) });
            }
            // Keep only what leads back to a bogie, directly or through another follower.
            foreach (var follower in byNode.Values)
                foreach (var tie in follower.ties)
                {
                    tie.owners = new PosePair[tie.sources.Length];
                    for (int i = 0; i < tie.sources.Length; i++) tie.owners[i] = OwnerOf(tie.sources[i], byNode, follower);
                }
            var reached = new HashSet<PosePair>();
            foreach (var rig in bogies) reached.Add(rig.pose);
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var follower in byNode.Values)
                {
                    if (reached.Contains(follower.pose)) continue;
                    foreach (var tie in follower.ties)
                        foreach (var owner in tie.owners)
                            if (owner != null && reached.Contains(owner) && reached.Add(follower.pose))
                            { followers.Add(follower); AddParts(follower.transform, follower.pose); grew = true; }
                }
            }
        }
        static Transform[] SourcesOf(Component component)
        {
            var constraint = component as IConstraint;
            if (constraint == null) return new[] { Provider == null ? null : Provider.GetValue(component) as Transform };
            var sources = new Transform[constraint.sourceCount];
            for (int i = 0; i < sources.Length; i++) sources[i] = constraint.GetSource(i).sourceTransform;
            return sources;
        }
        PosePair OwnerOf(Transform node, Dictionary<Transform, Follower> byNode, Follower self)
        {
            for (; node && node != car.transform; node = node.parent)
            {
                Follower follower;
                if (byNode.TryGetValue(node, out follower)) return follower == self ? null : follower.pose;
                foreach (var rig in bogies) if (rig.bogie.transform == node) return rig.pose;
            }
            return null;
        }
        static int Depth(Transform node) { int depth = 0; while (node.parent) { depth++; node = node.parent; } return depth; }
    }
}
