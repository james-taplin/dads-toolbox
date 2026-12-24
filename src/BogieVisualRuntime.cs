using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Animations;
using UnityModManagerNet;

namespace DadsToolbox.BogieVisuals
{
    // While the player's camera draws, the visible parts of nearby moving bogies
    // are turned to the smoothed rail heading, then put straight back. Nothing is
    // copied or hidden, and no Rigidbody, Collider or Joint is ever written.
    public sealed class VisualRuntime : MonoBehaviour
    {
        const float NearDistance = 50f, KeepDistance = 60f;
        const float RecheckSeconds = 10f, FailureSeconds = 30f;
        const int CarsPerFrame = 16;
        readonly List<VisualLayout> active = new List<VisualLayout>();
        readonly Dictionary<TrainCar, float> failedUntil = new Dictionary<TrainCar, float>();
        readonly List<VisualPart> applied = new List<VisualPart>();
        Camera drawing;
        int registryIndex;
        long ticks; int frames; float statusAt; double milliseconds;

        public UnityModManager.ModEntry.ModLogger Logger;
        public string ReportPath;
        public string Status
        { get { return "Smoothing " + active.Count + " nearby moving vehicles; whole feature costs " + milliseconds.ToString("F2") + " ms per frame."; } }

        void OnEnable() { Camera.onPreCull += BeforeCamera; Camera.onPostRender += AfterCamera; }
        void OnDisable()
        {
            Camera.onPreCull -= BeforeCamera; Camera.onPostRender -= AfterCamera;
            Restore(); active.Clear(); failedUntil.Clear();
        }
        // Also restores in hosts where setting enabled does not dispatch OnDisable.
        public void Shutdown() { enabled = false; OnDisable(); }
        public void RefreshMapped() { Restore(); active.Clear(); failedUntil.Clear(); }

        // An interrupted render must not leave a smoothed pose for game code.
        void FixedUpdate() { Restore(); }

        void Update()
        {
            Restore();
            if (Time.unscaledTime >= statusAt)
            {
                milliseconds = frames == 0 ? 0 : ticks * 1000.0 / Stopwatch.Frequency / frames;
                ticks = 0; frames = 0; statusAt = Time.unscaledTime + 1f;
            }
            long start = Stopwatch.GetTimestamp();
            FindNearbyCars();
            ticks += Stopwatch.GetTimestamp() - start; frames++;
        }

        static bool Smoothable(TrainCar car, Vector3 view, float distance)
        {
            return car && car.rb && !car.rb.isKinematic && car.gameObject.activeInHierarchy &&
                (car.transform.position - view).sqrMagnitude <= distance * distance &&
                car.rb.velocity.sqrMagnitude > 0.0001f;
        }

        void FindNearbyCars()
        {
            var camera = PlayerManager.ActiveCamera;
            if (!WorldStreamingInit.IsLoaded || !camera) { if (active.Count > 0) RefreshMapped(); return; }
            var spawner = CarSpawner.Instance;
            if (!spawner || spawner.AllCars == null) return;
            var view = camera.transform.position;
            for (int i = active.Count - 1; i >= 0; i--)
                if (!Smoothable(active[i].car, view, KeepDistance)) active.RemoveAt(i);

            var cars = spawner.AllCars;
            for (int i = 0; i < CarsPerFrame && i < cars.Count; i++)
            {
                if (registryIndex >= cars.Count) registryIndex = 0;
                var car = cars[registryIndex++];
                if (!Smoothable(car, view, NearDistance)) continue;
                int mapped = 0;
                while (mapped < active.Count && active[mapped].car != car) mapped++;
                float until;
                if (mapped < active.Count)
                {
                    // Parts can be swapped without changing what Valid() watches.
                    if (Time.unscaledTime - active[mapped].mappedAt < RecheckSeconds) continue;
                    active.RemoveAt(mapped);
                }
                else if (failedUntil.TryGetValue(car, out until))
                {
                    if (Time.unscaledTime < until) continue;
                    failedUntil.Remove(car);
                }
                try { active.Add(new VisualLayout(car) { mappedAt = Time.unscaledTime }); }
                catch (Exception exception) { Fail(car, exception); }
                break; // At most one vehicle is mapped in a frame.
            }
        }

        void Fail(TrainCar car, Exception exception)
        {
            if (failedUntil.Count > 256) failedUntil.Clear();
            if (car) failedUntil[car] = Time.unscaledTime + FailureSeconds;
            if (Logger != null) Logger.Error("Bogie smoothing left " + (car ? car.name : "a removed vehicle") + " native for now: " + exception);
        }

        void BeforeCamera(Camera camera)
        {
            // A camera rendering inside the player's own render sees the same poses.
            if (drawing || !camera || (camera != PlayerManager.ActiveCamera && !camera.stereoEnabled)) return;
            long start = Stopwatch.GetTimestamp();
            drawing = camera;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var layout = active[i];
                int mark = applied.Count;
                try
                {
                    if (!layout.car || !layout.car.rb || !layout.Valid()) { active.RemoveAt(i); continue; }
                    Apply(layout);
                }
                catch (Exception exception)
                {
                    RestoreFrom(mark); active.RemoveAt(i); Fail(layout.car, exception);
                }
            }
            ticks += Stopwatch.GetTimestamp() - start;
        }
        void AfterCamera(Camera camera)
        {
            if (camera != drawing) return;
            long start = Stopwatch.GetTimestamp();
            Restore();
            ticks += Stopwatch.GetTimestamp() - start;
        }

        void Apply(VisualLayout layout)
        {
            bool any = false;
            foreach (var rig in layout.bogies)
            {
                rig.pose.Reset(rig.bogie.transform);
                Quaternion smooth;
                var body = rig.bogie.rb;
                if (rig.bogie.HasDerailed || !body || body.isKinematic || !rig.bogie.gameObject.activeInHierarchy ||
                    !BogieRailHeading.TryGet(rig.bogie, rig.pose.from, out smooth)) continue;
                // Ease in from rest, and fade out if the bogie isn't following its rail.
                float weight = Mathf.Clamp01(body.velocity.magnitude / 0.3f) *
                    (1f - Mathf.SmoothStep(0f, 1f, (Quaternion.Angle(rig.pose.fromRotation, smooth) - 3f) / 2f));
                if (weight <= 0f) continue;
                rig.pose.toRotation = Quaternion.Slerp(rig.pose.fromRotation, smooth, weight);
                rig.pose.changed = true; any = true;
            }
            if (!any) return;
            foreach (var follower in layout.followers) follower.pose.Reset(follower.transform);
            // A follower may hang from another follower; two passes settle that.
            if (layout.followers.Count > 0)
                for (int pass = 0; pass < 2; pass++) foreach (var follower in layout.followers) Follow(follower);
            foreach (var part in layout.parts)
            {
                if (!part.owner.changed) continue;
                targets.Add(new Target { part = part, position = part.owner.Move(part.transform.position), rotation = part.owner.Turn() * part.transform.rotation });
            }
            // Every target is worked out from native poses before any part moves.
            foreach (var target in targets) { applied.Add(target.part); target.part.Apply(target.position, target.rotation); }
            targets.Clear();
        }
        struct Target { public VisualPart part; public Vector3 position; public Quaternion rotation; }
        readonly List<Target> targets = new List<Target>();

        // Gives a constrained visual the pose its constraint would have produced
        // from the smoothed bogie.
        static void Follow(Follower follower)
        {
            var pose = follower.pose;
            pose.to = pose.from; pose.toRotation = pose.fromRotation;
            foreach (var tie in follower.ties)
            {
                Vector3 before = Vector3.zero, after = Vector3.zero; float total = 0; PosePair turning = null;
                var constraint = tie.constraint;
                if (constraint != null && (!constraint.constraintActive || constraint.weight <= 0 || !((Behaviour)constraint).isActiveAndEnabled ||
                    constraint.sourceCount != tie.sources.Length)) continue;
                for (int i = 0; i < tie.sources.Length; i++)
                {
                    if (!tie.sources[i]) continue;
                    float weight = constraint == null ? 1f : constraint.GetSource(i).weight;
                    if (weight <= 0) continue;
                    var point = tie.sources[i].position;
                    before += point * weight; after += (tie.owners[i] == null ? point : tie.owners[i].Move(point)) * weight; total += weight;
                    if (turning == null && tie.owners[i] != null && tie.owners[i].changed) turning = tie.owners[i];
                }
                if (turning == null || total <= 0) continue;
                before /= total; after /= total;
                float strength = constraint == null ? 1f : constraint.weight;
                if (constraint == null || constraint is PositionConstraint) pose.to += (after - before) * strength;
                else if (constraint is ParentConstraint)
                {
                    pose.to += (turning.Move(pose.from) - pose.from) * strength;
                    pose.toRotation = Quaternion.Slerp(Quaternion.identity, turning.Turn(), strength) * pose.toRotation;
                }
                else if (constraint is RotationConstraint)
                    pose.toRotation = Quaternion.Slerp(Quaternion.identity, turning.Turn(), strength) * pose.toRotation;
                else if (constraint is AimConstraint || constraint is LookAtConstraint)
                    pose.toRotation = Quaternion.Slerp(Quaternion.identity,
                        Quaternion.FromToRotation(before - pose.from, after - pose.to), strength) * pose.toRotation;
            }
            pose.changed = pose.to != pose.from || Quaternion.Angle(pose.toRotation, pose.fromRotation) > 0.0001f;
        }

        void Restore() { drawing = null; RestoreFrom(0); }
        void RestoreFrom(int first)
        {
            for (int i = applied.Count - 1; i >= first; i--) applied[i].Restore();
            applied.RemoveRange(first, applied.Count - first);
        }

        public void WriteCoverage()
        {
            if (string.IsNullOrEmpty(ReportPath)) return;
            try
            {
                var report = new StringBuilder("Bogie Visual Smoothing: " + DateTime.UtcNow.ToString("O") + "\n");
                report.AppendLine(Status);
                foreach (var layout in active)
                {
                    if (!layout.car) continue;
                    report.AppendLine("\nCAR " + layout.car.name);
                    foreach (var rig in layout.bogies)
                        if (rig.bogie) report.AppendLine("BOGIE " + rig.bogie.name + " last correction " + Quaternion.Angle(rig.pose.fromRotation, rig.pose.toRotation).ToString("F3") + " degrees");
                    foreach (var follower in layout.followers) if (follower.transform) report.AppendLine("FOLLOWS " + follower.transform.name);
                    foreach (var part in layout.parts) if (part.transform) report.AppendLine("PART " + part.transform.name);
                }
                File.WriteAllText(ReportPath, report.ToString());
                if (Logger != null) Logger.Log("Bogie report saved: " + ReportPath);
            }
            catch (Exception exception) { if (Logger != null) Logger.Error("Bogie report: " + exception.Message); }
        }
    }
}
