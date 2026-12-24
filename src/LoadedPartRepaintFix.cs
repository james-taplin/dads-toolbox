using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DV.Customization.Paint;
using HarmonyLib;
using UnityEngine;

namespace DadsToolbox
{
    // Skin Manager destroys the TrainCarPaint parts of a cab, door or outside
    // control set once it has loaded. Those hold the only list of which surface
    // takes which material, so a later repaint swaps materials on the body only.
    // This keeps a copy of each list and repaints the loaded parts with the body.
    public sealed class LoadedPartRepaintFix
    {
        public const string HarmonyId = "jimtaplin.derailvalley.toolbox.loadedpartrepaint";
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        private static readonly FieldInfo Sets = typeof(TrainCarPaint).GetField("sets", Any);
        private static readonly Dictionary<GameObject, List<KeptPaint>> Kept = new Dictionary<GameObject, List<KeptPaint>>();
        private static Func<TrainCarPaint, TrainCar, PaintTheme> themeFor;
        private static FieldInfo substitutions;
        private static Action<string> report;
        private static bool reported;

        private Harmony harmony;
        public bool Active { get; private set; }
        public string Status { get; private set; } = "Inactive";

        private struct KeptPaint
        {
            public TrainCarPaint.Target Area;
            public TrainCarPaint.MaterialSet[] Sets;
        }

        public bool Install(Assembly skinManager, Action<string> log)
        {
            if (Active) return true;
            if (skinManager == null)
            {
                Status = "Inactive: Skin Manager is unavailable.";
                return false;
            }

            var patches = skinManager.GetType("SkinManagerMod.Patches.TrainCarPaintPatches", false);
            var custom = skinManager.GetType("SkinManagerMod.CustomPaintTheme", false);
            var repaint = patches == null ? null : patches.GetMethod("ReapplyThemes", Any, null, new[] { typeof(TrainCar) }, null);
            var resolve = patches == null ? null : patches.GetMethod("GetCustomTheme", Any, null, new[] { typeof(TrainCarPaint), typeof(TrainCar) }, null);
            var swaps = custom == null ? null : custom.GetField("CCLSubstitutions", Any);
            var load = typeof(TrainCar).GetMethod("InitializeObjectPaint", Any);
            if (skinManager.GetName().Name != "SkinManagerMod" || load == null || Sets == null ||
                repaint == null || !repaint.IsStatic || repaint.ReturnType != typeof(void) ||
                resolve == null || !resolve.IsStatic || !typeof(PaintTheme).IsAssignableFrom(resolve.ReturnType) ||
                swaps == null || swaps.FieldType != typeof(List<PaintTheme.Substitution>))
            {
                Status = "Inactive: incompatible Skin Manager paint API.";
                return false;
            }

            if (Owned(repaint) || Owned(load))
            {
                Status = "Inactive: this fix already has a patch owner (duplicate copy).";
                return false;
            }

            try
            {
                themeFor = (Func<TrainCarPaint, TrainCar, PaintTheme>)Delegate.CreateDelegate(
                    typeof(Func<TrainCarPaint, TrainCar, PaintTheme>), resolve);
                substitutions = swaps;
                report = log;
                reported = false;
                harmony = new Harmony(HarmonyId);
                harmony.Patch(load, prefix: new HarmonyMethod(typeof(LoadedPartRepaintFix).GetMethod("BeforePartPaint", Any)));
                harmony.Patch(repaint, prefix: new HarmonyMethod(typeof(LoadedPartRepaintFix).GetMethod("BeforeRepaint", Any)));
                Active = true;
                Status = "Active: loaded cabs, doors and outside controls are repainted with the body.";
                if (log != null) log(Status);
                return true;
            }
            catch (Exception ex)
            {
                Release();
                Status = "Inactive: loaded-part repaint failed: " + ex.GetType().Name + ": " + ex.Message;
                if (log != null) log(Status);
                return false;
            }
        }

        public void Uninstall()
        {
            if (harmony != null) Release();
            Active = false;
            Status = "Inactive";
        }

        private void Release()
        {
            if (harmony != null) harmony.UnpatchAll(HarmonyId);
            harmony = null;
            Kept.Clear();
            themeFor = null;
            substitutions = null;
            report = null;
        }

        private static bool Owned(MethodBase method)
        {
            var info = Harmony.GetPatchInfo(method);
            return info != null && info.Owners.Contains(HarmonyId);
        }

        // Skin Manager's own prefix may run first. Its Destroy only takes effect
        // at the end of the frame, so the lists are still readable either way.
        private static void BeforePartPaint(TrainCar __instance, GameObject __0)
        {
            try
            {
                if (!__0 || !__instance || __0 == __instance.gameObject) return;
                foreach (var gone in Kept.Keys.Where(part => !part).ToArray()) Kept.Remove(gone);
                var paints = new List<KeptPaint>();
                foreach (var paint in __0.GetComponents<TrainCarPaint>())
                {
                    var sets = (TrainCarPaint.MaterialSet[])Sets.GetValue(paint);
                    if (sets != null) paints.Add(new KeptPaint { Area = paint.TargetArea, Sets = sets });
                }
                if (paints.Count > 0) Kept[__0] = paints;
            }
            catch (Exception ex) { Report("reading a loaded part's paint list", ex); }
        }

        // Runs before Skin Manager lays its textures, which it matches by
        // material name and so needs the right material already in place.
        private static void BeforeRepaint(TrainCar __0)
        {
            try
            {
                // Other prefixes cannot be relied on to protect scorched parts:
                // Harmony still runs this one when another skips the original.
                if (!__0 || __0.isExploded || Kept.Count == 0) return;
                var exterior = themeFor(__0.PaintExterior, __0);
                if (!exterior) return; // Skin Manager leaves the vehicle alone too.
                var interior = themeFor(__0.PaintInterior, __0);
                Repaint(__0.loadedInterior, exterior, interior);
                Repaint(__0.loadedExternalInteractables, exterior, interior);
                Repaint(__0.loadedDummyExternalInteractables, exterior, interior);
            }
            catch (Exception ex) { Report("repainting loaded parts", ex); }
        }

        private static void Repaint(GameObject part, PaintTheme exterior, PaintTheme interior)
        {
            List<KeptPaint> paints;
            if (!part || !Kept.TryGetValue(part, out paints)) return;
            foreach (var paint in paints)
            {
                var theme = paint.Area == TrainCarPaint.Target.Interior ? interior : exterior;
                if (!theme) continue;
                var swaps = (List<PaintTheme.Substitution>)substitutions.GetValue(theme);
                foreach (var set in paint.Sets)
                {
                    if (set == null || set.renderers == null) continue;
                    var material = set.OriginalMaterial;
                    foreach (var swap in swaps)
                        if (swap.original == set.OriginalMaterial)
                        {
                            if (swap.substitute) material = swap.substitute;
                            break;
                        }
                    if (!material) continue;
                    foreach (var surface in set.renderers)
                    {
                        // Parts can lose renderers after loading, for example
                        // when the game strips a distant copy of the controls.
                        if (!surface.renderer) continue;
                        var materials = surface.renderer.sharedMaterials;
                        if (surface.materialIndex < 0 || surface.materialIndex >= materials.Length) continue;
                        materials[surface.materialIndex] = material;
                        surface.renderer.sharedMaterials = materials;
                    }
                }
            }
        }

        private static void Report(string what, Exception ex)
        {
            if (reported || report == null) return;
            reported = true;
            report("Problem " + what + "; further reports suppressed: " + ex);
        }
    }
}
