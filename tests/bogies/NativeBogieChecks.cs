using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using Object = UnityEngine.Object;

// Exact compiled Toolbox + native Unity/UMM/game components in an isolated
// Editor Play Mode. Only fixture-owned game behaviour callbacks are suppressed; no game
// boot, asset packs, actual player camera, GPU draw or smoothness claim follows.
public static class NativeBogieChecks
{
    const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Assembly toolbox, harmony;
    static string output, game, dll;
    static int passed, failed;
    static readonly StringBuilder report = new StringBuilder();
    static readonly List<Object> objects = new List<Object>();
    static readonly List<object> modules = new List<object>();
    static readonly HashSet<GameObject> nativeRoots = new HashSet<GameObject>();
    static readonly List<string> messages = new List<string>();
    static readonly List<object> patches = new List<object>();
    static readonly List<Component> testRuntimes = new List<Component>();
    static Component shutdownFailureTarget;
    static int shutdownFailuresRemaining;
    const string PendingRun = "DadsToolbox.NativeBogieChecks.Pending";
    static Type Module => toolbox.GetType("DadsToolbox.BogieVisualModule", true);
    static Type Runtime => toolbox.GetType("DadsToolbox.BogieVisuals.VisualRuntime", true);
    static Type Core(string name) => toolbox.GetType("DadsToolbox.BogieVisuals." + name, true);
    static Type T(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
    static FieldInfo Field(Type type, string name)
    { for (; type != null; type = type.BaseType) { var f = type.GetField(name, BF); if (f != null) return f; } throw new MissingFieldException(name); }
    static object Get(object target, string name) => Field(target is Type ? (Type)target : target.GetType(), name).GetValue(target is Type ? null : target);
    static void Set(object target, string name, object value) => Field(target is Type ? (Type)target : target.GetType(), name).SetValue(target is Type ? null : target, value);
    static object Property(object target, string name) => target.GetType().GetProperty(name, BF).GetValue(target, null);
    static object Call(object target, string name, params object[] args)
    {
        var type = target is Type ? (Type)target : target.GetType();
        var method = type.GetMethods(BF).Single(m => m.Name == name && m.GetParameters().Length == args.Length);
        try { return method.Invoke(target is Type ? null : target, args); }
        catch (TargetInvocationException ex) { throw ex.InnerException; }
    }
    static object New(Type type, params object[] args) => Activator.CreateInstance(type, BF, null, args, null);
    static TObj Keep<TObj>(TObj item) where TObj : Object { objects.Add(item); return item; }
    static void Check(bool value, string name) { report.AppendLine((value ? "PASS " : "FAIL ") + name); if (value) passed++; else failed++; }
    static void RunCase(string name, Action action)
    {
        try { action(); } catch (Exception ex) { Check(false, name + ": " + ex); }
        finally
        {
            // A failing scenario must not leave an active orphan that obscures
            // independent later checks. Assertions precede this safety cleanup.
            foreach (var runtime in testRuntimes) if (runtime) Call(runtime, "Shutdown");
            testRuntimes.Clear();
            foreach (var module in modules) Call(module, "Unload");
        }
    }
    static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .0001f;
    static void Drain(IEnumerator steps) { int cap = 20000; while (steps.MoveNext() && --cap > 0) { } if (cap == 0) throw new Exception("iterator did not finish"); (steps as IDisposable)?.Dispose(); }
    static string Hash(string path) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }

    public static void Run()
    {
        SessionState.SetBool(PendingRun, true);
        InstallPlayContinuation();
        if (EditorApplication.isPlaying) RunPending();
        else EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod]
    static void InstallPlayContinuation()
    {
        EditorApplication.playModeStateChanged -= OnPlayState;
        EditorApplication.playModeStateChanged += OnPlayState;
        if (EditorApplication.isPlaying && SessionState.GetBool(PendingRun, false))
            EditorApplication.delayCall += RunPending;
    }
    static void OnPlayState(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += RunPending;
    }
    static void RunPending()
    {
        if (!EditorApplication.isPlaying || !SessionState.GetBool(PendingRun, false)) return;
        SessionState.SetBool(PendingRun, false);
        ExecuteChecks();
    }
    static void ExecuteChecks()
    {
        output = Environment.GetEnvironmentVariable("TOOLBOX_BOGIE_OUT");
        game = Environment.GetEnvironmentVariable("TOOLBOX_GAME_PATH");
        dll = Environment.GetEnvironmentVariable("TOOLBOX_FIXTURE_DLL");
        Directory.CreateDirectory(output);
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        try
        {
            toolbox = Assembly.LoadFrom(dll);
            harmony = Assembly.LoadFrom(Path.Combine(game, "DerailValley_Data/Managed/UnityModManager/0Harmony.dll"));
            Assembly.LoadFrom(Path.Combine(game, "DerailValley_Data/Managed/UnityModManager/UnityModManager.dll"));
            Assembly.LoadFrom(Path.Combine(game, "DerailValley_Data/Managed/Assembly-CSharp.dll"));
            report.AppendLine("Toolbox SHA256: " + Hash(dll));
            report.AppendLine("Host: isolated Unity Editor Play Mode, empty scene; Application.isPlaying=" + Application.isPlaying);
            SuppressFixtureCallbacks();
            ((IList)Get(T("UnityModManagerNet.UnityModManager"), "modEntries")).Clear();
            RunCase("module lifetime", ModuleChecks);
            RunCase("cleanup failure ownership and retry", CleanupFailureChecks);
            RunCase("smoothed rail heading", HeadingChecks);
            RunCase("drawing and restoration", PresentationChecks);
            RunCase("native fallbacks", SafetyChecks);
            RunCase("constrained visuals and couplers", FollowerChecks);
            RunCase("vehicle selection", SelectionChecks);
            RunCase("camera callbacks", CallbackChecks);
            RunCase("parent integration", ParentChecks);
        }
        catch (Exception ex) { Check(false, "harness setup: " + ex); }
        finally
        {
            foreach (var module in modules) try { Call(module, "Unload"); } catch (Exception ex) { Check(false, "module cleanup: " + ex.Message); }
            foreach (var obj in objects.AsEnumerable().Reverse()) if (obj) Object.DestroyImmediate(obj);
            foreach (var patch in patches) try { Call(patch, "UnpatchAll", "dads-toolbox-fixture.bogies"); } catch { }
            report.AppendLine("Scope: exact DLL, real camera renders and real Bogie, TrainCar, RailTrack and rail guide types in isolated Unity Play Mode, on generated rail and vehicles with game startup callbacks suppressed. No game boot, vehicle packs, moving physics, VR or in-game appearance or performance acceptance.");
            report.AppendLine("Checks: " + passed + "; failures: " + failed);
            report.AppendLine("RESULT: " + passed + " passed, " + failed + " failed.");
            File.WriteAllText(Path.Combine(output, "native-fixture-checks.txt"), report.ToString());
            File.WriteAllText(Path.Combine(output, "result.json"), "{\"passed\":" + passed + ",\"failed\":" + failed + "}");
            EditorApplication.Exit(failed == 0 ? 0 : 1);
        }
    }
    static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name;
        if (name == "DadsToolbox") return Assembly.LoadFrom(dll);
        foreach (string root in new[] { Path.Combine(game, "DerailValley_Data/Managed"), Path.Combine(game, "DerailValley_Data/Managed/UnityModManager") })
        { string path = Path.Combine(root, name + ".dll"); if (File.Exists(path)) return Assembly.LoadFrom(path); }
        return null;
    }
    static void SuppressFixtureCallbacks()
    {
        var patch = New(harmony.GetType("HarmonyLib.Harmony", true), "dads-toolbox-fixture.bogies"); patches.Add(patch);
        var hm = New(harmony.GetType("HarmonyLib.HarmonyMethod", true), typeof(NativeBogieChecks).GetMethod("FixtureBehaviour", BF));
        var method = patch.GetType().GetMethod("Patch");
        foreach (string name in new[] { "TrainCar", "Bogie", "CarSpawner", "RailTrack", "Coupler", "ChainCouplerInteraction", "VisualCouplerInit", "CouplingHoseRig" })
            foreach (string callback in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy" })
            {
                var target = T(name).GetMethod(callback, BF);
                if (target == null || target.IsAbstract || target.GetParameters().Length != 0) continue;
                var args = new object[method.GetParameters().Length]; args[0] = target; args[1] = hm; method.Invoke(patch, args);
            }
        var cameraGetter = T("PlayerManager").GetProperty("ActiveCamera", BF).GetGetMethod(true);
        var cameraPrefix = New(harmony.GetType("HarmonyLib.HarmonyMethod", true), typeof(NativeBogieChecks).GetMethod("SelectFixtureCamera", BF));
        var cameraPatch = new object[method.GetParameters().Length]; cameraPatch[0] = cameraGetter; cameraPatch[1] = cameraPrefix; method.Invoke(patch, cameraPatch);
        var world = new object[method.GetParameters().Length]; world[0] = T("WorldStreamingInit").GetProperty("IsLoaded", BF).GetGetMethod(true);
        world[1] = New(harmony.GetType("HarmonyLib.HarmonyMethod", true), typeof(NativeBogieChecks).GetMethod("FixtureWorldLoaded", BF)); method.Invoke(patch, world);
        var failure = New(harmony.GetType("HarmonyLib.HarmonyMethod", true), typeof(NativeBogieChecks).GetMethod("MaybeThrowShutdown", BF));
        var shutdown = new object[method.GetParameters().Length]; shutdown[0] = Runtime.GetMethod("Shutdown", BF); shutdown[1] = failure; method.Invoke(patch, shutdown);
    }
    static void MaybeThrowShutdown(Component __instance)
    {
        if (ReferenceEquals(__instance, shutdownFailureTarget) && shutdownFailuresRemaining-- > 0)
            throw new InvalidOperationException("controlled one-time fixture shutdown failure");
    }
    static bool FixtureBehaviour(Component __instance)
    { for (var t = __instance.transform; t; t = t.parent) if (nativeRoots.Contains(t.gameObject)) return false; return true; }
    static object Entry(string id, bool loaded, bool active)
    {
        var entry = FormatterServices.GetUninitializedObject(T("UnityModManagerNet.UnityModManager+ModEntry"));
        var info = New(T("UnityModManagerNet.UnityModManager+ModInfo")); Set(info, "Id", id); Set(info, "Version", "0.4.2"); Set(info, "AssemblyName", id + ".dll");
        Set(entry, "Info", info); Set(entry, "Version", new Version(0, 4, 2));
        Set(entry, "Logger", New(T("UnityModManagerNet.UnityModManager+ModEntry+ModLogger"), "bogies-fixture"));
        Set(entry, "mAssembly", loaded ? toolbox : null); Set(entry, "mStarted", loaded); Set(entry, "mActive", active);
        return entry;
    }
    static object MakeModule()
    { var module = New(Module, New(T("UnityModManagerNet.UnityModManager+ModEntry+ModLogger"), "bogies-fixture"), output); modules.Add(module); return module; }
    static bool Active(object module) => (bool)Property(module, "Active");
    static Component RuntimeOf(object module) => Get(module, "runtime") as Component;
    static int CameraCallbacks() => Camera.onPreCull == null ? 0 : Camera.onPreCull.GetInvocationList().Count(d => d.Method.DeclaringType == Runtime);
    static int PostCameraCallbacks() => Camera.onPostRender == null ? 0 : Camera.onPostRender.GetInvocationList().Count(d => d.Method.DeclaringType == Runtime);
    static Camera fixtureActiveCamera;
    static bool SelectFixtureCamera(ref Camera __result)
    { if (!fixtureActiveCamera) return true; __result = fixtureActiveCamera; return false; }

    static void ModuleChecks()
    {
        var module = MakeModule(); Call(module, "Configure", false, true);
        Check(!Active(module) && !(bool)Property(module, "DesiredEnabled"), "feature preference off creates no runtime");
        Call(module, "Configure", true, false); Check(!Active(module) && (bool)Property(module, "DesiredEnabled"), "parent disabled retains desired choice without runtime");
        Call(module, "Configure", true, true); var first = RuntimeOf(module);
        Check(Active(module) && first && !((IList)Get(T("UnityModManagerNet.UnityModManager"), "modEntries")).Cast<object>().Any(), "native bogie runtime activates with no CCL or other optional mods");
        Call(module, "Configure", true, true);
        Check(RuntimeOf(module) == first, "repeat configuration/tick does not duplicate runtime");
        var duplicate = MakeModule(); Call(duplicate, "Configure", true, true);
        Check(!Active(duplicate) && Active(module), "duplicate wrapper lifetime cannot acquire or disrupt runtime ownership");
        Check((bool)Call(duplicate, "Unload") && Active(module), "rejected duplicate cleanup leaves valid runtime active");
        Check((bool)Call(module, "Stop") && !Active(module) && (!first || !((Behaviour)first).enabled), "stop synchronously disables old runtime before deferred root destruction");
        Call(module, "Configure", true, true); var second = RuntimeOf(module);
        Check(Active(module) && second != first, "reactivation creates a fresh runtime before deferred old-object destruction");
        Check((bool)Call(module, "Unload") && (bool)Call(module, "Unload"), "final unload is idempotent");
        Call(module, "Configure", true, true); Check(!Active(module), "unloaded wrapper cannot reactivate");
        var fresh = MakeModule(); Call(fresh, "Configure", true, true); Check(Active(fresh), "fresh wrapper recovers after old final unload"); Call(fresh, "Unload");
    }
    static void CleanupFailureChecks()
    {
        var module = MakeModule(); Call(module, "Configure", true, true); var runtime = RuntimeOf(module);
        shutdownFailureTarget = runtime; shutdownFailuresRemaining = 1;
        try
        {
            Check(!(bool)Call(module, "Stop") && ReferenceEquals(RuntimeOf(module), runtime) && ReferenceEquals(Get(Module, "owner"), module), "failed synchronous shutdown retains runtime and ownership for cleanup retry");
            var duplicate = MakeModule(); Call(duplicate, "Configure", true, true);
            Check(!Active(duplicate) && ReferenceEquals(Get(Module, "owner"), module), "cleanup failure cannot be bypassed by another module lifetime");
            shutdownFailureTarget = null;
            Check((bool)Call(module, "Stop") && RuntimeOf(module) == null && Get(Module, "owner") == null, "retry after one-time shutdown failure releases runtime and ownership");
            var fresh = MakeModule(); Call(fresh, "Configure", true, true); Check(Active(fresh), "successful cleanup retry permits a fresh module activation"); Call(fresh, "Unload");
        }
        finally { shutdownFailureTarget = null; shutdownFailuresRemaining = 0; }
    }
    // Real game types on generated rail ------------------------------------------
    const float Radius = 80f;
    static Type PointType => T("DV.PointSet.EquiPointSet").GetNestedType("Point", BF);
    static float Bend(double s) => (float)(s / Radius) * Mathf.Rad2Deg;
    static Vector3 Place(double s) => new Vector3(Radius * (1 - Mathf.Cos((float)s / Radius)), 0, Radius * Mathf.Sin((float)s / Radius));

    // An 80 m curve built the way the game does it: guide points half a metre
    // apart, resampled from source points 2 m apart.
    static Component Rail(double from, double to, bool reversed)
    {
        var setType = T("DV.PointSet.EquiPointSet"); var vector = PointType.GetField("position").FieldType;
        int n = (int)Math.Round((to - from) / 2);
        var points = Array.CreateInstance(PointType, n + 1);
        for (int i = 0; i <= n; i++)
        {
            double s = from + (to - from) * (reversed ? n - i : i) / n; var p = Place(s);
            points.SetValue(Activator.CreateInstance(PointType, Activator.CreateInstance(vector, (double)p.x, (double)p.y, (double)p.z),
                Quaternion.Euler(0, Bend(s) + (reversed ? 180 : 0), 0) * Vector3.forward, Vector3.up, i), i);
        }
        var source = New(setType); Set(source, "points", points); Call(source, "RecalculateSpans");
        var guide = Call(setType, "ResampleEquidistant", source, .5f, 0f, false, true);
        var root = Keep(new GameObject("Generated rail")); root.SetActive(false); nativeRoots.Add(root);
        var track = root.AddComponent(T("RailTrack")); Set(track, "pointSet", guide);
        root.SetActive(true); return track;
    }
    static double Length(Component track) => (double)Get(Get(track, "pointSet"), "span");
    static void Join(Component a, string endOfA, Component b, bool startOfB)
    {
        var branch = FormatterServices.GetUninitializedObject(Field(a.GetType(), endOfA).FieldType);
        Set(branch, "track", b); Set(branch, "first", startOfB); Set(a, endOfA, branch);
    }

    sealed class Car
    {
        internal GameObject root; internal Component car; internal Rigidbody body;
        internal readonly List<Component> bogies = new List<Component>();
        internal readonly List<Transform> visuals = new List<Transform>(), wheels = new List<Transform>(), solids = new List<Transform>();
    }
    static Mesh cube; static Material paint;
    static GameObject Box(string name, Transform parent, Vector3 at)
    {
        if (!cube) { var t = GameObject.CreatePrimitive(PrimitiveType.Cube); cube = t.GetComponent<MeshFilter>().sharedMesh; Object.DestroyImmediate(t); paint = Keep(new Material(Shader.Find("Unlit/Color")) { color = Color.red }); }
        var node = new GameObject(name); node.transform.SetParent(parent, false); node.transform.localPosition = at;
        node.AddComponent<MeshFilter>().sharedMesh = cube; node.AddComponent<MeshRenderer>().sharedMaterial = paint; return node;
    }
    static Car MakeCar(string name, Component track, double span, int direction = 1, int count = 2, float speed = 10)
    {
        var c = new Car { root = Keep(new GameObject(name)) }; c.root.SetActive(false); nativeRoots.Add(c.root);
        c.root.transform.position = Place(span - 4); c.root.transform.rotation = Quaternion.Euler(0, Bend(span - 4), 0);
        c.car = c.root.AddComponent(T("TrainCar")); ((Behaviour)c.car).enabled = false;
        c.body = c.root.GetComponent<Rigidbody>(); if (!c.body) c.body = c.root.AddComponent<Rigidbody>(); c.body.useGravity = false; Set(c.car, "rb", c.body);
        for (int i = 0; i < count; i++)
        {
            var owner = new GameObject("Bogie " + i); owner.transform.SetParent(c.root.transform, false);
            var bogie = owner.AddComponent(T("Bogie")); ((Behaviour)bogie).enabled = false;
            var body = owner.GetComponent<Rigidbody>(); if (!body) body = owner.AddComponent<Rigidbody>(); body.useGravity = false; Set(bogie, "rb", body);
            var visual = Box("bogie_car", owner.transform, new Vector3(0, .5f, 0)); c.visuals.Add(visual.transform);
            var axle = new GameObject("[axle]"); axle.transform.SetParent(visual.transform, false); c.wheels.Add(Box("Wheel", axle.transform, new Vector3(0, 0, .9f)).transform);
            var solid = Box("Collider and its mesh", owner.transform, Vector3.zero); solid.AddComponent<BoxCollider>(); c.solids.Add(solid.transform);
            c.bogies.Add(bogie); Set(bogie, "trackDirection", direction); Put(bogie, track, span - i * 8);
        }
        c.root.SetActive(true); c.body.velocity = c.root.transform.forward * speed;
        foreach (var b in c.bogies) ((Rigidbody)Get(b, "rb")).velocity = b.transform.forward * speed;
        return c;
    }
    // Where Bogie.FixedUpdate would put it: exactly on its rail guide.
    static void Put(Component bogie, Component track, double span)
    {
        var guide = Get(track, "pointSet"); var traveller = Activator.CreateInstance(T("DV.PointSet.PointSetTraveller"), guide, false);
        Call(traveller, "MoveToSpan", span); Set(bogie, "track", track); Set(bogie, "traveller", traveller);
        var p = Get(traveller, "worldPosition"); float direction = (int)Get(bogie, "trackDirection");
        bogie.transform.position = new Vector3((float)(double)Get(p, "x"), (float)(double)Get(p, "y"), (float)(double)Get(p, "z"));
        bogie.transform.rotation = Quaternion.LookRotation((Vector3)Get(traveller, "worldForward") * direction, (Vector3)Get(traveller, "worldUp"));
    }
    static bool Heading(Component bogie, out Quaternion rotation)
    { object[] args = { bogie, bogie.transform.position, Quaternion.identity }; bool ok = (bool)Core("BogieRailHeading").GetMethod("TryGet", BF).Invoke(null, args); rotation = (Quaternion)args[2]; return ok; }
    static object Layout(Component runtime, Car c) { var layout = New(Core("VisualLayout"), c.car); ((IList)Get(runtime, "active")).Add(layout); return layout; }
    static List<Transform> Parts(object layout) => ((IEnumerable)Get(layout, "parts")).Cast<object>().Select(p => (Transform)Get(p, "transform")).ToList();
    static int ActiveCount(Component runtime) => ((IList)Get(runtime, "active")).Count;

    static void HeadingChecks()
    {
        // Rails met forwards, backwards, and forwards again.
        var a = Rail(0, 60, false); var b = Rail(60, 90, true); var c = Rail(90, 150, false);
        Join(a, "outBranch", b, false); Join(b, "outBranch", a, false); Join(b, "inBranch", c, true); Join(c, "inBranch", b, true);
        var car = MakeCar("Heading car", a, 20, 1, 1); var bogie = car.bogies[0];
        var native = new List<float>(); var smooth = new List<float>(); bool all = true;
        const double step = .05;
        for (double s = 5; s < 140; s += step)
        {
            var track = s < 60 ? a : s < 90 ? b : c; int direction = track == b ? -1 : 1;
            Set(bogie, "trackDirection", direction); Put(bogie, track, s < 60 ? s : s < 90 ? Length(b) - (s - 60) : s - 90);
            Quaternion q; all &= Heading(bogie, out q);
            native.Add(Mathf.DeltaAngle(Bend(s), bogie.transform.eulerAngles.y)); smooth.Add(Mathf.DeltaAngle(Bend(s), q.eulerAngles.y));
        }
        Check(all, "every position along three joined rails has a smoothed heading");
        double before = Unevenness(native, step), after = Unevenness(smooth, step);
        report.AppendLine("MEASURE heading unevenness on an 80 m curve: native " + before.ToString("F3") + ", smoothed " + after.ToString("F3") + " degrees per metre; worst smoothed error " + smooth.Max(x => Mathf.Abs(x)).ToString("F3") + " degrees");
        Check(before > .1 && after < before * .15, "smoothing removes at least 85% of the rail guide's stepped turning");
        Check(smooth.Max(x => Mathf.Abs(x)) < native.Max(x => Mathf.Abs(x)) && Mathf.Abs(smooth.Average()) < .1f, "smoothed heading follows the true curve without lag, including across rail joints");

        Set(bogie, "trackDirection", 1); Put(bogie, a, 30); Quaternion forward, back; Heading(bogie, out forward);
        Set(bogie, "trackDirection", -1); Put(bogie, a, 30); Heading(bogie, out back);
        Check(Mathf.Abs(Quaternion.Angle(forward, back) - 180) < .01f, "a bogie facing the other way along the rail keeps its own facing");
        Set(bogie, "trackDirection", 1); Put(bogie, a, .3); Quaternion end;
        Check(Heading(bogie, out end) && Quaternion.Angle(end, bogie.transform.rotation) < 1f, "the end of the line narrows the average instead of bending it");
        Put(bogie, a, 30); double span = (double)Get(Get(bogie, "traveller"), "pointRelativeSpan"); Heading(bogie, out forward);
        Check((double)Get(Get(bogie, "traveller"), "pointRelativeSpan") == span, "reading the heading never moves the game's own rail traveller");
        Set(bogie, "traveller", null); Check(!Heading(bogie, out forward), "a bogie without a rail traveller is left native");
    }
    static double Unevenness(List<float> error, double step)
    { int gap = (int)Math.Round(.4 / step); double sum = 0; for (int i = gap; i < error.Count; i++) { double slope = (error[i] - error[i - gap]) / .4; sum += slope * slope; } return Math.Sqrt(sum / (error.Count - gap)); }

    struct Pose { internal Vector3 position, local; internal Quaternion rotation, localRotation; }
    static Pose PoseOf(Transform t) => new Pose { position = t.position, rotation = t.rotation, local = t.localPosition, localRotation = t.localRotation };
    static bool Same(Pose a, Pose b) => a.local.Equals(b.local) && a.localRotation.Equals(b.localRotation) && Near(a.position, b.position) && Quaternion.Angle(a.rotation, b.rotation) < .001f;

    // A guide corner, where the native heading is furthest from the smooth one.
    static double Corner(Component track, Component bogie)
    {
        double best = 0; float most = 0;
        for (double s = 20; s < 30; s += .05) { Put(bogie, track, s); Quaternion q; Heading(bogie, out q); float angle = Quaternion.Angle(q, bogie.transform.rotation); if (angle > most) { most = angle; best = s; } }
        return best;
    }
    static void PresentationChecks()
    {
        var track = Rail(0, 80, false); var car = MakeCar("Presented car", track, 25); var bogie = car.bogies[0];
        Put(bogie, track, Corner(track, bogie)); Quaternion smooth; Heading(bogie, out smooth);
        car.wheels[0].localRotation = Quaternion.Euler(77, 0, 0);
        var runtime = NewRuntime(); var layout = Layout(runtime, car); var parts = Parts(layout);
        Check(car.visuals.All(parts.Contains), "bogie visuals are smoothed");
        Check(!car.solids.Any(parts.Contains) && !parts.Any(p => p.GetComponentInChildren<Collider>(true) || p.GetComponentInChildren<Rigidbody>(true)), "nothing carrying a collider or rigidbody is ever moved");
        Check(!car.wheels.Any(parts.Contains), "animated wheels are carried by their bogie, not repositioned themselves");

        var everything = car.root.GetComponentsInChildren<Transform>(true); var native = everything.Select(PoseOf).ToArray();
        var bodies = car.root.GetComponentsInChildren<Rigidbody>(true); var bodyPoses = bodies.Select(b => b.position).ToArray(); var bodyTurns = bodies.Select(b => b.rotation).ToArray();
        int renderers = Object.FindObjectsOfType<Renderer>().Length;
        var primary = Keep(new GameObject("Fixture player camera")).AddComponent<Camera>(); var nested = Keep(new GameObject("Fixture other camera")).AddComponent<Camera>();
        var target = Keep(new RenderTexture(16, 16, 16)); primary.targetTexture = nested.targetTexture = target; primary.enabled = nested.enabled = false;
        int seen = 0, nestedSeen = 0, after = 0; bool nest = true;
        Camera.CameraCallback before = camera =>
        {
            if (camera == nested) { nestedSeen++; return; }
            if (camera != primary) return; seen++;
            Check(Quaternion.Angle(car.visuals[0].rotation, smooth) < .02f && Quaternion.Angle(smooth, bogie.transform.rotation) > .05f, "the player's camera draws the bogie at the smoothed heading");
            Check(Quaternion.Angle(car.wheels[0].localRotation, Quaternion.Euler(77, 0, 0)) < .001f, "wheel animation is drawn unchanged");
            Check(Near(bogie.transform.position, native[Array.IndexOf(everything, bogie.transform)].position) && Quaternion.Angle(bogie.transform.rotation, native[Array.IndexOf(everything, bogie.transform)].rotation) < .001f && Same(PoseOf(car.solids[0]), native[Array.IndexOf(everything, car.solids[0])]), "the physical bogie and its colliders stay put while drawing");
            if (nest) { nest = false; nested.Render(); Check(Quaternion.Angle(car.visuals[0].rotation, smooth) < .02f, "a camera drawn inside the player's view does not end smoothing early"); }
        };
        Camera.CameraCallback done = camera => { if (camera == primary) { after++; Check(everything.Select(PoseOf).Zip(native, Same).All(x => x), "every transform is exactly native again as soon as the camera finishes"); } };
        fixtureActiveCamera = primary;
        try
        {
            Camera.onPreCull += before; Camera.onPostRender += done;
            primary.Render(); primary.Render();
            Check(seen == 2 && after == 2 && nestedSeen == 1, "real renders ran the camera callbacks in pairs");
            Check(bodies.Select(b => b.position).SequenceEqual(bodyPoses) && bodies.Select(b => b.rotation).SequenceEqual(bodyTurns), "rigidbodies are identical after rendering");
            Check(Object.FindObjectsOfType<Renderer>().Length == renderers && car.root.GetComponentsInChildren<Renderer>(true).All(r => r.enabled && !r.forceRenderingOff), "no mesh is copied or hidden");
            // Hidden and repainted parts need no tracking, as the real renderers are drawn.
            var hidden = car.visuals[0].GetComponent<Renderer>(); hidden.forceRenderingOff = true; nest = false; primary.Render();
            Check(hidden.forceRenderingOff && Object.FindObjectsOfType<Renderer>().Length == renderers, "a part hidden by another mod stays hidden with nothing drawn in its place"); hidden.forceRenderingOff = false;

            Call(runtime, "BeforeCamera", nested); Check(everything.Select(PoseOf).Zip(native, Same).All(x => x), "other cameras see native poses");
            foreach (string recovery in new[] { "Update", "FixedUpdate", "RefreshMapped", "Shutdown" })
            {
                if (ActiveCount(runtime) == 0) Layout(runtime, car);
                Call(runtime, "BeforeCamera", primary); bool moved = Quaternion.Angle(car.visuals[0].rotation, smooth) < .02f;
                Call(runtime, recovery); Check(moved && everything.Select(PoseOf).Zip(native, Same).All(x => x), "a render that never finishes is undone by " + recovery);
            }
        }
        finally { Camera.onPreCull -= before; Camera.onPostRender -= done; fixtureActiveCamera = null; }
    }
    static Quaternion Drawn(Component runtime, Camera camera, Transform part, out Vector3 position)
    {
        fixtureActiveCamera = camera;
        try { Call(runtime, "BeforeCamera", camera); position = part.position; return part.rotation; }
        finally { Call(runtime, "Restore"); fixtureActiveCamera = null; }
    }
    static void SafetyChecks()
    {
        var track = Rail(0, 80, false); var car = MakeCar("Guarded car", track, 25); var bogie = car.bogies[0]; var part = car.visuals[0]; var body = (Rigidbody)Get(bogie, "rb");
        double corner = Corner(track, bogie); Put(bogie, track, corner); Quaternion smooth; Heading(bogie, out smooth);
        var camera = Keep(new GameObject("Guard camera")).AddComponent<Camera>(); camera.enabled = false; var runtime = NewRuntime(); Layout(runtime, car);
        var native = part.rotation; Vector3 at;
        Func<float> change = () => Quaternion.Angle(Drawn(runtime, camera, part, out at), part.rotation);
        Check(change() > .05f, "a moving bogie at a guide corner is corrected");
        body.velocity = Vector3.zero; Check(change() == 0, "a stopped bogie is drawn exactly native");
        body.velocity = bogie.transform.forward * .15f; float half = change(); body.velocity = bogie.transform.forward * 10; Check(half > 0 && half < change(), "correction eases in from rest");
        Set(bogie, "<HasDerailed>k__BackingField", true); Check(change() == 0, "a derailed bogie is drawn exactly native"); Set(bogie, "<HasDerailed>k__BackingField", false);
        body.isKinematic = true; Check(change() == 0, "a kinematic bogie is drawn exactly native"); body.isKinematic = false; body.velocity = bogie.transform.forward * 10;
        bogie.transform.rotation *= Quaternion.Euler(0, 8, 0); Check(change() == 0, "a bogie well off its rail heading is drawn exactly native"); Put(bogie, track, corner);
        Object.DestroyImmediate(car.visuals[1].gameObject); fixtureActiveCamera = camera;
        try { Call(runtime, "BeforeCamera", camera); } finally { fixtureActiveCamera = null; }
        Check(ActiveCount(runtime) == 0 && Quaternion.Angle(part.rotation, native) < .001f && ((IDictionary)Get(runtime, "failedUntil")).Count == 0, "a changed vehicle is dropped for remapping without an error"); Call(runtime, "Restore");
        Layout(runtime, car); Object.DestroyImmediate(car.root); fixtureActiveCamera = camera;
        try { Call(runtime, "BeforeCamera", camera); } finally { fixtureActiveCamera = null; }
        Check(ActiveCount(runtime) == 0, "a deleted vehicle is dropped");
    }
    static void FollowerChecks()
    {
        var track = Rail(0, 80, false); var car = MakeCar("Articulated car", track, 25); var bogie = car.bogies[0]; Put(bogie, track, Corner(track, bogie));
        Quaternion smooth; Heading(bogie, out smooth); var turn = smooth * Quaternion.Inverse(bogie.transform.rotation);
        car.root.SetActive(false);
        Func<string, GameObject> beside = name => { var node = Box(name, car.root.transform, Vector3.zero); node.transform.position = bogie.transform.position + bogie.transform.forward * 2; return node; };
        var source = new ConstraintSource { sourceTransform = bogie.transform, weight = 1 };
        var held = beside("Parent constrained engine"); var parent = held.AddComponent<ParentConstraint>(); parent.AddSource(source); parent.weight = 1; parent.constraintActive = true;
        var turned = beside("Rotation constrained gear"); var rotation = turned.AddComponent<RotationConstraint>(); rotation.AddSource(source); rotation.weight = 1; rotation.constraintActive = true;
        var chained = beside("Second-hand constrained rod"); var chain = chained.AddComponent<RotationConstraint>(); chain.AddSource(new ConstraintSource { sourceTransform = held.transform, weight = 1 }); chain.weight = 1; chain.constraintActive = true;
        var idle = beside("Inactive constraint"); var off = idle.AddComponent<RotationConstraint>(); off.AddSource(source); off.weight = 1; off.constraintActive = false;
        var unrelated = beside("Body mesh");
        // Native coupling gear, including parts moved away from their coupler.
        var coupler = Box("Coupler", bogie.transform, Vector3.zero); coupler.AddComponent(T("Coupler")); var visual = coupler.AddComponent(T("VisualCouplerInit"));
        var chainGear = Box("Moved chain", bogie.transform, Vector3.zero); var hoses = Box("Moved hoses", bogie.transform, Vector3.zero); Set(visual, "chain", chainGear.transform); Set(visual, "hoses", hoses.transform);
        car.root.SetActive(true); ((Rigidbody)Get(bogie, "rb")).velocity = bogie.transform.forward * 10;
        var camera = Keep(new GameObject("Follower camera")).AddComponent<Camera>(); camera.enabled = false; var runtime = NewRuntime(); var layout = Layout(runtime, car); var parts = Parts(layout);
        Vector3 at; var start = held.transform.position; var facing = held.transform.rotation;
        var drawn = Drawn(runtime, camera, held.transform, out at);
        Check(Quaternion.Angle(drawn, turn * facing) < .02f && Vector3.Distance(at, bogie.transform.position + turn * (start - bogie.transform.position)) < .001f, "a visual held by a parent constraint moves as one with its smoothed bogie");
        Check(Quaternion.Angle(Drawn(runtime, camera, turned.transform, out at), turn * facing) < .02f && Near(at, start), "a rotation-only constraint turns without shifting");
        Check(Quaternion.Angle(Drawn(runtime, camera, chained.transform, out at), turn * facing) < .02f, "a constraint on another constrained visual follows too");
        Check(Quaternion.Angle(Drawn(runtime, camera, idle.transform, out at), facing) < .001f && Quaternion.Angle(Drawn(runtime, camera, unrelated.transform, out at), facing) < .001f, "inactive constraints and body meshes stay native");
        Check(!parts.Contains(coupler.transform) && !parts.Contains(chainGear.transform) && !parts.Contains(hoses.transform), "couplers, chains and hoses stay native");
        Check(parent.sourceCount == 1 && parent.weight == 1 && parent.constraintActive && Near(held.transform.position, start), "native constraints are left as they were");
    }
    static void SelectionChecks()
    {
        var track = Rail(0, 80, false); var root = Keep(new GameObject("Native spawner fixture")); root.SetActive(false); nativeRoots.Add(root);
        var spawner = root.AddComponent(T("CarSpawner")); ((Behaviour)spawner).enabled = false;
        var cars = (IList)Activator.CreateInstance(Field(spawner.GetType(), "allCars").FieldType); Set(spawner, "allCars", cars);
        var single = spawner.GetType().BaseType.GetField("_instance", BF); var previous = single.GetValue(null); single.SetValue(null, spawner);
        var view = Keep(new GameObject("Selection camera")).AddComponent<Camera>(); view.enabled = false; view.transform.position = Place(20);
        var runtime = NewRuntime(); fixtureActiveCamera = view;
        try
        {
            var near = new List<Car>(); for (int i = 0; i < 3; i++) near.Add(MakeCar("Near moving " + i, track, 12 + i * 12));
            var far = MakeCar("Far moving", track, 20); far.root.transform.position = view.transform.position + Vector3.right * 80;
            foreach (var c in near) cars.Add(c.car); cars.Add(far.car);
            for (int i = 0; i < 127; i++) { var parked = MakeCar("Parked " + i, track, 20, 1, 2, 0); cars.Add(parked.car); }
            int most = 0, last = 0; for (int i = 0; i < 40; i++) { Call(runtime, "Update"); most = Math.Max(most, ActiveCount(runtime) - last); last = ActiveCount(runtime); }
            var mapped = ((IList)Get(runtime, "active")).Cast<object>().Select(l => (Component)Get(l, "car")).ToList();
            Check(mapped.Count == 3 && near.All(c => mapped.Contains(c.car)), "of 131 vehicles only the three nearby moving ones are smoothed");
            Check(most == 1, "vehicles are mapped one per frame");
            var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 200; i++) { Call(runtime, "Update"); Call(runtime, "BeforeCamera", view); Call(runtime, "AfterCamera", view); }
            report.AppendLine("MEASURE 131 vehicles, 3 moving nearby: " + (watch.Elapsed.TotalMilliseconds / 200).ToString("F3") + " ms per frame through reflection");
            near[0].body.velocity = Vector3.zero; near[1].root.transform.position += Vector3.right * 80; Call(runtime, "Update");
            Check(ActiveCount(runtime) == 1, "stopped and distant vehicles are dropped at once");
            near[1].root.transform.position -= Vector3.right * 80; near[0].body.velocity = Vector3.forward * 10; for (int i = 0; i < 20; i++) Call(runtime, "Update");
            Check(ActiveCount(runtime) == 3, "they are picked up again when they qualify");
            worldLoaded = false; Call(runtime, "Update"); Check(ActiveCount(runtime) == 0, "leaving the world releases every vehicle"); worldLoaded = true;
            Check(((string)Property(runtime, "Status")).Contains("whole feature"), "status reports the cost of the whole feature");
            for (int i = 0; i < 20; i++) Call(runtime, "Update"); string path = Path.Combine(output, "coverage.txt"); Set(runtime, "ReportPath", path); Call(runtime, "WriteCoverage");
            Check(File.Exists(path) && File.ReadAllText(path).Contains("CAR Near moving 0"), "coverage report lists the smoothed vehicles");
        }
        finally { worldLoaded = true; fixtureActiveCamera = null; single.SetValue(null, previous); }
    }
    static void CallbackChecks()
    {
        int pre = CameraCallbacks(), post = PostCameraCallbacks(); var runtime = NewRuntime();
        Check(CameraCallbacks() == pre + 1 && PostCameraCallbacks() == post + 1, "runtime subscribes to both camera callbacks once");
        ((Behaviour)runtime).enabled = false; Check(CameraCallbacks() == pre && PostCameraCallbacks() == post, "disabling removes both camera callbacks");
        ((Behaviour)runtime).enabled = true; Check(CameraCallbacks() == pre + 1 && PostCameraCallbacks() == post + 1, "enabling again subscribes once");
        Object.DestroyImmediate(runtime.gameObject); Check(CameraCallbacks() == pre && PostCameraCallbacks() == post, "destroying the runtime leaves no camera callback");
    }
    static bool worldLoaded = true;
    static bool FixtureWorldLoaded(ref bool __result) { __result = worldLoaded; return false; }
    static Component NewRuntime()
    { var go = Keep(new GameObject("Toolbox bogie runtime fixture")); var runtime = go.AddComponent(Runtime); testRuntimes.Add(runtime); return runtime; }
    static void ParentChecks()
    {
        var path = Path.Combine(output, "parent-entry"); Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "Settings.xml"), "<ToolboxSettings><HudGuard>false</HudGuard><CclControlFix>false</CclControlFix><LocoSoundPitch>false</LocoSoundPitch><SmokeFix>false</SmokeFix><SkinDamageFix>false</SkinDamageFix><SkinRegistrationFix>false</SkinRegistrationFix><DoubleTrackSignClearance>false</DoubleTrackSignClearance><BogieVisualSmoothing>true</BogieVisualSmoothing><ChuffFix>false</ChuffFix><SoundSettingsMigrationComplete>true</SoundSettingsMigrationComplete></ToolboxSettings>");
        var entry = Entry("DadsToolbox", true, true); Set(entry, "Path", path + Path.DirectorySeparatorChar); var main = toolbox.GetType("DadsToolbox.Main", true);
        try
        {
            Check((bool)Call(main, "Load", entry), "native UMM parent loads with bogies as only selected feature"); var module = Get(main, "bogies");
            Check(Active(module), "parent routes selected bogie feature without CCL installed");
            var toggle = (Delegate)Get(entry, "OnToggle"); Check((bool)toggle.DynamicInvoke(entry, false) && !Active(module), "parent toggle off stops bogie runtime");
            Check((bool)toggle.DynamicInvoke(entry, true) && Active(module), "parent toggle on reactivates bogie runtime");
            var settings = Get(main, "settings"); Set(settings, "BogieVisualSmoothing", false); Call(main, "ApplySettings"); Check(!Active(module), "bogie option applies independently inside live parent");
            Set(settings, "BogieVisualSmoothing", true); Call(main, "ApplySettings"); Check(Active(module), "bogie option can be restored without reloading parent");
        }
        finally { ((Delegate)Get(entry, "OnUnload")).DynamicInvoke(entry); }
    }
}
