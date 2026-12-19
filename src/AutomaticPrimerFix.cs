using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using DV.ThingTypes;
using HarmonyLib;
using UnityEngine;

namespace DadsToolbox
{
    // Only the automatic chooser boundaries are patched. Paint application and
    // save restoration continue through the existing game/mod paths.
    public sealed class AutomaticPrimerFix
    {
        public const string HarmonyId = "jimtaplin.derailvalley.toolbox.autoprimer";
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance;
        private static AutomaticPrimerFix owner;
        private Harmony harmony;
        private FieldInfo themes, builtInThemes, passengerChoice;
        private MethodInfo supports;
        private bool passengerPatched;
        private Action<string> log;
        private readonly HashSet<string> reported = new HashSet<string>();
        private sealed class Consist
        {
            public object Chooser;
            public TrainCarLivery[] Liveries;
            public string Paint;
        }
        [ThreadStatic] private static Consist current;

        public bool Active => harmony != null;
        public string Status { get; private set; } = "Inactive";

        public void Configure(Assembly skinManager, Assembly passengerSkins, string inactiveReason, Action<string> logger)
        {
            if (inactiveReason != null)
            {
                Uninstall(inactiveReason);
                return;
            }
            log = logger;
            if (!Active) Install(skinManager);
            if (Active && !passengerPatched && passengerSkins != null) PatchPassenger(passengerSkins);
        }

        private void Install(Assembly assembly)
        {
            var provider = assembly.GetType("SkinManagerMod.SkinProvider", true);
            var theme = assembly.GetType("SkinManagerMod.CustomPaintTheme", true);
            var target = provider.GetMethod("GetNewSkin", Members, null, new[] { typeof(TrainCar) }, null);
            themes = provider.GetField("_themeDict", Members);
            builtInThemes = provider.GetField("_builtInThemeDict", Members);
            supports = theme.GetMethod("SupportsVehicle", Members, null, new[] { typeof(TrainCarLivery) }, null);
            if (target == null || !target.IsStatic || target.ReturnType != typeof(string) || themes == null ||
                builtInThemes == null || supports?.ReturnType != typeof(bool))
                throw new NotSupportedException("Skin Manager automatic paint API changed.");
            if (owner != null) throw new InvalidOperationException("Another automatic paint guard already owns the hook.");

            var patch = new Harmony(HarmonyId);
            try
            {
                patch.Patch(target, transpiler: Hook(nameof(GuardBeforeCache)));
                harmony = patch;
                owner = this;
                Status = "Active for automatic paint choices.";
            }
            catch
            {
                patch.UnpatchAll(HarmonyId);
                throw;
            }
        }

        private void PatchPassenger(Assembly assembly)
        {
            var chooser = assembly.GetType("PassengerJobs.Skins.PassengerSkinChooser", true);
            var begin = chooser.GetMethod("OnBeginSpawnConsist", Members, null,
                new[] { typeof(IEnumerable<TrainCarLivery>) }, null);
            var end = chooser.GetMethod("OnAfterSpawnConsist", Members, null,
                new[] { typeof(IEnumerable<TrainCar>) }, null);
            passengerChoice = chooser.GetField("_chosenConsistSkin", Members);
            if (begin?.ReturnType != typeof(void) || end?.ReturnType != typeof(void) || passengerChoice?.FieldType != typeof(string))
                throw new NotSupportedException("Passenger Jobs consist paint API changed.");
            var generator = AppDomain.CurrentDomain.GetAssemblies().Select(a =>
                a.GetType("PassengerJobs.Generation.PassengerJobGenerator")).FirstOrDefault(t => t != null);
            var spawn = generator?.GetMethod("PopulateExpressJobAndSpawn", Members);
            if (spawn == null) throw new NotSupportedException("Passenger Jobs spawn scope changed.");
            // If SpawnCars throws, the native end event is skipped.
            harmony.Patch(spawn, finalizer: Hook(nameof(FinishSpawn)));
            harmony.Patch(begin, postfix: Hook(nameof(RepairConsistChoice)));
            harmony.Patch(end, postfix: Hook(nameof(ClearConsistChoice)));
            passengerPatched = true;
            Status = "Active for automatic paint and Passenger Jobs consists.";
        }

        public void Uninstall(string reason = "Inactive")
        {
            if (owner == this) owner = null;
            if (harmony != null) harmony.UnpatchAll(HarmonyId);
            harmony = null;
            passengerPatched = false;
            current = null;
            reported.Clear();
            Status = reason;
        }

        private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(AutomaticPrimerFix).GetMethod(name, Members));

        private static IEnumerable<CodeInstruction> GuardBeforeCache(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            int chooser = code.FindIndex(i => i.opcode == OpCodes.Callvirt && i.operand is MethodInfo method &&
                method.DeclaringType?.FullName == "SkinManagerMod.SkinChooser" && method.Name == "TryChooseSkin");
            var defaults = code.Where(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, "DVRT")).ToArray();
            if (chooser < 3 || code[chooser - 1].opcode != OpCodes.Ldloca_S ||
                code[chooser - 3].opcode != OpCodes.Ldloc_1 || defaults.Length != 2)
                throw new NotSupportedException("Skin Manager chooser or cache layout changed.");

            // Wrap the existing call's result. False still takes the original
            // branch to the next chooser. True uses the corrected out value for
            // both LastChosenSkin and the return value.
            var accepted = typeof(AutomaticPrimerFix).GetMethod(nameof(ValidateChoice), Members);
            code.InsertRange(chooser + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldloca_S, code[chooser - 1].operand), new CodeInstruction(OpCodes.Call, accepted)
            });

            // All choosers declined. Resolve the native default once, then use
            // that same value for both the cache and the return.
            var resolved = generator.DeclareLocal(typeof(string));
            int fallback = code.IndexOf(defaults[0]);
            code.InsertRange(fallback, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, typeof(AutomaticPrimerFix).GetMethod(nameof(ResolveDefault), Members)),
                new CodeInstruction(OpCodes.Stloc, resolved) });
            foreach (var literal in defaults) { literal.opcode = OpCodes.Ldloc; literal.operand = resolved; }
            return code;
        }

        private static bool ValidateChoice(bool chosen, TrainCar car, ref string name)
        {
            var guard = owner;
            if (guard == null) return chosen;
            if (!chosen) return false;
            if (current != null && car && current.Liveries.Contains(car.carLivery))
            {
                name = current.Paint;
                if (name == null) guard.Report(car, "no shared painted theme for the passenger consist");
                return true;
            }
            if (!guard.Usable(name, car ? car.carLivery : null)) name = ResolveDefault(car);
            return chosen;
        }

        private static string ResolveDefault(TrainCar car)
        {
            var guard = owner;
            if (guard == null) return "DVRT";
            var livery = car ? car.carLivery : null;
            if (current != null && current.Liveries.Contains(livery))
            {
                if (current.Paint == null) guard.Report(car, "no shared painted theme for the passenger consist");
                return current.Paint;
            }
            var theme = guard.FactoryTheme(new[] { livery });
            if (theme == null) guard.Report(car, "no supported factory paint");
            return theme;
        }

        private bool Usable(string name, TrainCarLivery livery)
        {
            if (!livery || string.IsNullOrWhiteSpace(name) || IsPrimer(name)) return false;
            var theme = ((IDictionary)themes.GetValue(null))[name] as UnityEngine.Object;
            var primer = ((IDictionary)builtInThemes.GetValue(null))["Null"] as UnityEngine.Object;
            return theme && theme != primer && !IsPrimer(theme.name) && (bool)supports.Invoke(theme, new object[] { livery });
        }

        private static bool IsPrimer(string name) => string.Equals(name?.Trim(), "Null", StringComparison.OrdinalIgnoreCase);

        private string FactoryTheme(TrainCarLivery[] liveries)
        {
            if (liveries.Length == 0) return null;
            foreach (string name in new[] { "DVRT", "DVRT_New", "Relic", "Relic_Rusty" })
                if (liveries.All(livery => Usable(name, livery))) return name;
            return null;
        }

        private static void RepairConsistChoice(object __instance, IEnumerable<TrainCarLivery> __0)
        {
            var guard = owner;
            if (guard == null) return;
            current = null;
            var liveries = __0.Distinct().ToArray();
            if (liveries.Length == 0) return;

            var chosen = (string)guard.passengerChoice.GetValue(__instance);
            if (chosen == null) return; // Native chooser declined.
            if (liveries.All(livery => guard.Usable(chosen, livery)))
            {
                current = new Consist { Chooser = __instance, Liveries = liveries, Paint = chosen };
                return;
            }
            var corrected = guard.FactoryTheme(liveries);
            // A consist may have a common custom paint but no factory paint.
            // Choose deterministically once, using the registered supported set.
            if (corrected == null)
                corrected = ((IDictionary)guard.themes.GetValue(null)).Keys.Cast<string>()
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault(name => liveries.All(livery => guard.Usable(name, livery)));
            guard.passengerChoice.SetValue(__instance, corrected);
            current = new Consist { Chooser = __instance, Liveries = liveries, Paint = corrected };
        }

        private static void ClearConsistChoice(object __instance)
        {
            if (ReferenceEquals(current?.Chooser, __instance)) current = null;
        }

        private static void FinishSpawn()
        {
            if (current != null) owner?.passengerChoice.SetValue(current.Chooser, null);
            current = null;
        }

        private void Report(TrainCar car, string reason)
        {
            string livery = car && car.carLivery ? car.carLivery.id : "unknown livery";
            if (reported.Add(livery + ": " + reason)) log?.Invoke(livery + " — " + reason + ". Retaining authored appearance.");
        }
    }
}
