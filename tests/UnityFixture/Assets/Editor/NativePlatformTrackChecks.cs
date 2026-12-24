using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Uses the installed DV_People.dll: its own markers, track search, track cache
// and loading step, against the game's RailTrack, registry and point sets. The
// rails and saved names are generated here. DV People's group files are neither
// read nor written.
public static class NativePlatformTrackChecks
{
    const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    const string Owner = "jimtaplin.derailvalley.toolbox.platformtracks";
    static readonly List<Object> Objects = new List<Object>();
    static readonly StringBuilder Report = new StringBuilder();
    static int checks, failures, searches;
    static Assembly toolbox, umm, people, harmony;
    static Type main, markerType, registryType, trackType, kindType;
    static object parent, dependency;
    static Component registry;
    static FieldInfo singleton, shiftField;
    static MethodInfo bind, resolve;
    static IList entries;
    static string output, game;

    static void Check(bool ok, string label)
    { checks++; Report.AppendLine((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; }
    static object Get(object obj, string name) { return obj.GetType().GetField(name, BF).GetValue(obj); }
    static void Set(object obj, string name, object value) { obj.GetType().GetField(name, BF).SetValue(obj, value); }
    static T Keep<T>(T obj) where T : Object { Objects.Add(obj); return obj; }
    static Type T(string name) { return AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).First(t => t != null); }
    static void ParentCallback(string name, params object[] args) { ((Delegate)Get(parent, name)).DynamicInvoke(args); }

    // Tolerates a Toolbox DLL without this fix, so the same checks can show the
    // fault on an older build.
    static object Module { get { var f = main.GetField("platformTracks", BF); return f == null ? null : f.GetValue(null); } }
    static bool Active { get { var m = Module; return m != null && (bool)m.GetType().GetProperty("Active").GetValue(m, null); } }
    static string Status { get { var f = main.GetField("platformStatus", BF); return f == null ? "" : (string)f.GetValue(null) ?? (string)Module.GetType().GetProperty("Status").GetValue(Module, null); } }
    static void Option(string name, bool value)
    {
        var settings = main.GetField("settings", BF).GetValue(null);
        var field = settings.GetType().GetField(name, BF);
        if (field != null) field.SetValue(settings, value);
        ParentCallback("OnToggle", parent, true);
    }

    static object Entry(string id, Version version, Assembly assembly, bool active)
    {
        var type = umm.GetType("UnityModManagerNet.UnityModManager+ModEntry", true);
        var obj = FormatterServices.GetUninitializedObject(type);
        var info = Activator.CreateInstance(umm.GetType("UnityModManagerNet.UnityModManager+ModInfo", true));
        Set(info, "Id", id); Set(info, "Version", version.ToString()); Set(info, "AssemblyName", id + ".dll");
        Set(obj, "Info", info); Set(obj, "Version", version);
        string path = Path.Combine(output, "settings", id); Directory.CreateDirectory(path);
        Set(obj, "Path", path); Set(obj, "mAssembly", assembly); Set(obj, "mStarted", true); Set(obj, "mActive", active);
        Set(obj, "Logger", Activator.CreateInstance(type.GetNestedType("ModLogger", BF), new object[] { "toolbox-platform-" + id }));
        return obj;
    }

    static void DependencyEvent(bool value)
    {
        Set(dependency, "mActive", value);
        var handler = (Delegate)umm.GetType("UnityModManagerNet.UnityModManager", true).GetField("toggleModsListen", BF).GetValue(null);
        if (handler != null) handler.DynamicInvoke(dependency, value);
    }

    // A straight track along z at x, with a point every metre as in the game.
    static Component Track(string name, float x, float from = -50, float to = 50)
    {
        var root = Keep(new GameObject(name)); root.SetActive(false);
        var track = root.AddComponent(trackType);
        var setType = T("DV.PointSet.EquiPointSet"); var pointType = setType.GetNestedType("Point", BF);
        var vectorType = pointType.GetField("position").FieldType;
        int count = (int)(to - from) + 1;
        var points = Array.CreateInstance(pointType, count);
        for (int i = 0; i < count; i++)
        {
            var p = Activator.CreateInstance(pointType);
            Set(p, "position", Activator.CreateInstance(vectorType, new object[] { new Vector3(x, 0, from + i) }));
            Set(p, "forward", Vector3.forward); Set(p, "up", Vector3.up); Set(p, "index", i);
            points.SetValue(p, i);
        }
        var set = Activator.CreateInstance(setType); Set(set, "points", points); Set(track, "pointSet", set);
        return track;
    }

    static void Tracks(params Component[] tracks)
    {
        var array = Array.CreateInstance(trackType, tracks.Length);
        for (int i = 0; i < tracks.Length; i++) array.SetValue(tracks[i], i);
        registryType.GetField("_orderedRailtracks", BF).SetValue(registry, array); // the search beside a point
        registryType.GetField("_allTracks", BF).SetValue(registry, array);         // the search by name
        ((IList)markerType.GetField("_passengerTrackCache", BF).GetValue(null)).Clear();
    }

    // Real DV People marker, placed and turned (facing +x) as when a group loads.
    static object Marker(string kind, float x, float z, string saved)
    {
        var shift = (Vector3)shiftField.GetValue(null);
        var marker = Activator.CreateInstance(markerType, new object[] { new Vector3(x, 0, z) + shift, false });
        Keep((GameObject)markerType.GetProperty("Root", BF).GetValue(marker, null));
        markerType.GetMethod("SetCanonicalRotation", BF).Invoke(marker, new object[] { Quaternion.Euler(0, 90, 0) });
        Set(marker, "MarkerType", Enum.Parse(kindType, kind));
        Set(marker, "PassengerBoardingTrackName", saved);
        return marker;
    }

    static Component Bind(object marker)
    { searches = 0; bind.Invoke(marker, null); return Bound(marker); }
    static Component Bound(object marker) { return (Component)Get(marker, "_passengerBoardingTrack"); }
    static string Saved(object marker) { return (string)Get(marker, "PassengerBoardingTrackName"); }
    static void CountSearch() { searches++; }

    static void Expect(Component want, string kind, float x, float z, string saved, string label)
    {
        var marker = Marker(kind, x, z, saved); var got = Bind(marker);
        Check(got == want && Saved(marker) == saved, label + " [" + (got ? got.name : "none") + "]");
    }

    static bool Owned(MethodInfo method)
    {
        var info = harmony.GetType("HarmonyLib.Harmony", true).GetMethod("GetPatchInfo", BF).Invoke(null, new object[] { method });
        return info != null && ((IEnumerable<string>)info.GetType().GetProperty("Owners").GetValue(info, null)).Contains(Owner);
    }
    static List<string> Log()
    { return ((IEnumerable<string>)umm.GetType("UnityModManagerNet.UnityModManager+Logger", true).GetField("history", BF).GetValue(null)).Where(l => l.Contains("DV People platform points")).ToList(); }
    static void Session(bool ready)
    { people.GetType("DV_People.Main", true).GetField("_sessionInitialized", BF).SetValue(null, ready); ParentCallback("OnUpdate", parent, 0f); }

    public static void Run() { EditorApplication.update += Start; }
    static void Start()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update -= Start;
        output = Environment.GetEnvironmentVariable("TOOLBOX_FIXTURE_OUT"); Directory.CreateDirectory(output);
        game = Environment.GetEnvironmentVariable("TOOLBOX_GAME_PATH");
        string managed = Path.Combine(game, "DerailValley_Data/Managed");
        ResolveEventHandler resolver = (sender, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string folder in new[] { managed, Path.Combine(managed, "UnityModManager"), Path.Combine(game, "Mods/DV_People") })
            { string file = Path.Combine(folder, name); if (File.Exists(file)) return Assembly.LoadFrom(file); }
            return null;
        };
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try
        {
            Report.AppendLine("Unity " + Application.unityVersion + "; " + Application.platform);
            var native = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
            foreach (string name in new[] { "DV.RailTrack.dll", "DV.PointSet.dll", "DV.OriginShiftInfo.dll", "DV.Utils.dll", "net.smkd.vector3d.dll" })
                Assembly.LoadFrom(Path.Combine(managed, name));
            umm = Assembly.LoadFrom(Path.Combine(managed, "UnityModManager/UnityModManager.dll"));
            harmony = Assembly.LoadFrom(Path.Combine(managed, "UnityModManager/0Harmony.dll"));
            people = Assembly.LoadFrom(Path.Combine(game, "Mods/DV_People/DV_People.dll"));
            toolbox = Assembly.LoadFrom(Environment.GetEnvironmentVariable("TOOLBOX_FIXTURE_DLL"));
            main = toolbox.GetType("DadsToolbox.Main", true);
            markerType = people.GetType("DV_People.PeopleMarker", true);
            kindType = markerType.GetField("MarkerType", BF).FieldType;
            bind = markerType.GetMethod("BindSavedPassengerBoardingTrack", BF);
            resolve = markerType.GetMethod("ResolvePassengerBoardingTrack", BF);
            entries = (IList)umm.GetType("UnityModManagerNet.UnityModManager", true).GetField("modEntries", BF).GetValue(null); entries.Clear();
            shiftField = T("DV.OriginShift.OriginShift").GetField("_currentMove", BF); shiftField.SetValue(null, Vector3.zero);
            registryType = T("RailTrackRegistryBase"); trackType = T("RailTrack");
            var registryObject = Keep(new GameObject("Inactive railway registry fixture")); registryObject.SetActive(false);
            registry = registryObject.AddComponent(native.GetType("RailTrackRegistry", true));
            singleton = registryType.BaseType.GetField("_instance", BF); singleton.SetValue(null, registry);

            // Count DV People's whole-map searches from an unrelated Harmony owner.
            var harmonyType = harmony.GetType("HarmonyLib.Harmony", true); var methodType = harmony.GetType("HarmonyLib.HarmonyMethod", true);
            var counter = Activator.CreateInstance(harmonyType, "fixture.platformtracks.counter");
            harmonyType.GetMethod("Patch", BF).Invoke(counter, new[] { resolve, Activator.CreateInstance(methodType, typeof(NativePlatformTrackChecks).GetMethod("CountSearch", BF)), null, null, null });

            // "Road 5 M" split in two, "Road 22" split while the name lives on far away,
            // a saved track that is still in place, and a new siding closer than it.
            var fiveA = Track("Road 5 MA", 4, -150, 0); var fiveB = Track("Road 5 MB", 4, 1, 150);
            var farName = Track("Road 22", 5000); var near22 = Track("Road 22A", 204);
            var yard = Track("Yard 1", 306); var siding = Track("New siding", 302);
            var world = new[] { fiveA, fiveB, farName, near22, yard, siding };
            Tracks(world);

            parent = Entry("DadsToolbox", new Version(1, 0, 0), toolbox, false);
            dependency = Entry("DV_People", new Version(3, 1, 1), people, true); entries.Add(dependency);
            File.WriteAllText(Path.Combine((string)Get(parent, "Path"), "Settings.xml"),
                "<ToolboxSettings>" + string.Concat(new[] { "HudGuard", "CclControlFix", "LocoSoundPitch", "SmokeFix", "SkinDamageFix", "SkinRegistrationFix", "LoadedPartRepaintFix",
                    "PreventAutomaticPrimer", "DoubleTrackSignClearance", "BogieVisualSmoothing", "ChuffFix", "PlatformTrackFix" }.Select(f => "<" + f + ">false</" + f + ">").ToArray()) + "</ToolboxSettings>");
            Check((bool)main.GetMethod("Load").Invoke(null, new[] { parent }), "actual Toolbox parent loads beside the installed DV People");

            Expect(null, "SpawnPassenger", 0, -40, "Road 5 M", "switch off: DV People alone finds no track for a renamed platform");
            Expect(farName, "SpawnPassenger", 200, 0, "Road 22", "switch off: DV People alone takes a same-named track far away");
            Check(!Owned(bind) && !Owned(resolve), "switch off leaves DV People unpatched");

            Tracks(world); Option("PlatformTrackFix", true);
            Check(Active && Owned(bind) && Status.StartsWith("Active:"), "switch on patches DV People 3.1.1 under its own owner");
            Expect(fiveA, "SpawnPassenger", 0, -40, "Road 5 M", "waiting point uses the renamed track beside it");
            Check(searches == 1, "the search DV People just made is reused");
            Expect(fiveA, "DeboardTarget", 0, -45, "Road 5 M", "getting-off point uses the renamed track beside it");
            Expect(fiveB, "SpawnPassenger", 0, 40, "Road 5 M", "points past the split use the other half");
            Expect(near22, "SpawnPassenger", 200, 0, "Road 22", "a same-named track far away gives way to the track beside the point");
            Expect(near22, "SpawnPassenger", 200, 10, "Road 22", "DV People's cached wrong track is corrected for the next point");
            Check(searches == 1, "a cached wrong track costs one search");
            Expect(near22, "DeboardTarget", 200, 20, "Road 22", "DV People's cached wrong track is corrected for a getting-off point");

            Expect(yard, "SpawnPassenger", 300, 0, "Yard 1", "a saved track close to the point stays, although a siding is closer");
            Expect(yard, "SpawnPassenger", 300, 5, "Yard 1", "the same track from DV People's cache stays");
            Check(searches == 0, "a good cached track costs no search");
            Expect(siding, "SpawnPassenger", 300, 0, "New siding", "an ordinary match is unchanged");
            Expect(null, "SpawnPassenger", 0, -40, "", "a waiting point without a saved name stays without a track");
            Expect(null, "DeboardTarget", 0, -40, "", "a getting-off point without a saved name stays without a track");
            Expect(null, "SpawnPassenger", 1000, 0, "Road 5 M", "a waiting point with no track nearby stays without one");
            Expect(null, "DeboardTarget", 1000, 0, "Road 5 M", "a getting-off point does not take the nearest track when that is far away");
            Expect(farName, "DeboardTarget", 1000, 0, "Road 22", "with no track nearby, DV People's own result stays");
            foreach (string kind in Enum.GetNames(kindType).Where(k => k != "SpawnPassenger" && k != "DeboardTarget"))
                Expect(null, kind, 0, -40, "Road 5 M", kind + " markers are left alone");

            var inside = Track("Edge", 14.9f); var other = Track("Other", 4); Tracks(inside, other);
            Expect(inside, "SpawnPassenger", 0, 0, "Edge", "a saved track just inside 15 m is kept");
            var outside = Track("Edge", 15.1f); Tracks(outside, other);
            Expect(other, "SpawnPassenger", 0, 0, "Edge", "a saved track just outside 15 m is replaced");

            var move = new Vector3(4000, 0, -9000); shiftField.SetValue(null, move);
            var peopleShift = people.GetType("DV_People.WorldShiftManager", true).GetProperty("CurrentMove", BF);
            peopleShift.SetValue(null, move, null); Tracks(world);
            Expect(near22, "SpawnPassenger", 200, 0, "Road 22", "correct after the game has shifted its origin");
            Expect(yard, "SpawnPassenger", 300, 0, "Yard 1", "a good track stays after the game has shifted its origin");
            shiftField.SetValue(null, Vector3.zero); peopleShift.SetValue(null, Vector3.zero, null); Tracks(world);

            // DV People's editor looks up and stores the track itself.
            var edited = Marker("SpawnPassenger", 0, -40, "Road 5 M");
            markerType.GetMethod("ResolveAndStorePassengerBoardingTrack", BF).Invoke(edited, null);
            Check(Bound(edited) == fiveA && Saved(edited) == "Road 5 MA", "DV People's own editing is unchanged");

            if (Module != null)
            {
                Session(true); Session(false); int before = Log().Count; // a finished world, then a new one
                Bind(Marker("SpawnPassenger", 0, -40, "Road 5 M")); Bind(Marker("SpawnPassenger", 0, 40, "Road 5 M")); Bind(Marker("SpawnPassenger", 300, 0, "Yard 1"));
                ParentCallback("OnUpdate", parent, 0f);
                Check(Log().Count == before, "nothing is logged while groups are still loading");
                Session(true); ParentCallback("OnUpdate", parent, 0f);
                var lines = Log().Skip(before).ToList();
                Check(lines.Count == 1 && lines[0].Contains("Matched 2 platform points"), "one line gives the number corrected once DV People has loaded");
                Session(false); before = Log().Count; Session(true);
                Check(Log().Skip(before).Count(l => l.Contains("No platform points needed")) == 1, "the next world starts a new count");
                Session(false); Tracks(world); Option("LogPlatformTracks", true); before = Log().Count;
                Bind(Marker("SpawnPassenger", 200, 0, "Road 22"));
                Check(Log().Skip(before).Count(l => l.Contains("Road 22A")) == 1, "detail for each point is logged when chosen");
                Option("LogPlatformTracks", false);
            }

            Option("PlatformTrackFix", false); Tracks(world);
            Check(!Active && !Owned(bind) && !Owned(resolve) && Status == "Off", "switching off removes both patches");
            Expect(null, "SpawnPassenger", 0, -40, "Road 5 M", "switching off restores DV People's own result");
            Option("PlatformTrackFix", true);
            Set(dependency, "Version", new Version(3, 1, 2)); Option("PlatformTrackFix", true);
            Check(!Active && !Owned(bind) && Status.Contains("found 3.1.2"), "another DV People version stays inactive with a reason");
            Set(dependency, "Version", new Version(3, 1, 1)); Set(dependency, "mAssembly", toolbox); Option("PlatformTrackFix", true);
            Check(!Active && !Owned(bind) && Status.StartsWith("Inactive: "), "an unrecognised DV People stays inactive with a reason");
            Set(dependency, "mAssembly", people); Option("PlatformTrackFix", true);
            Check(Active && Owned(bind), "the supported DV People recovers");
            DependencyEvent(false);
            Check(!Active && !Owned(bind) && Status.Contains("absent or disabled"), "disabling DV People removes the patches");
            DependencyEvent(true); Tracks(world);
            Check(Active, "DV People starting after Toolbox activates the fix");
            Expect(fiveA, "SpawnPassenger", 0, -40, "Road 5 M", "the fix works after DV People starts late");
            ParentCallback("OnUnload", parent);
            Check(!Active && !Owned(bind) && !Owned(resolve), "unloading Toolbox removes both patches");
        }
        catch (Exception ex) { failures++; Report.AppendLine("EXCEPTION " + ex); }
        finally
        {
            if (parent != null) try { ParentCallback("OnUnload", parent); } catch (Exception ex) { failures++; Report.AppendLine(ex.ToString()); }
            if (shiftField != null) shiftField.SetValue(null, Vector3.zero);
            if (singleton != null) singleton.SetValue(null, null);
            if (entries != null) entries.Clear();
            foreach (var obj in Objects.AsEnumerable().Reverse()) if (obj) Object.DestroyImmediate(obj);
            AppDomain.CurrentDomain.AssemblyResolve -= resolver;
            Report.AppendLine("Checks: " + checks + "; failures: " + failures);
            Report.AppendLine("Scope: compiled Toolbox parent, installed DV People markers and loading step, native track registry and point sets in an isolated Unity Editor. Generated rails and saved names. No game launch, real stations, trains, conductor panel or boarding.");
            File.WriteAllText(Path.Combine(output, "native-fixture-checks.txt"), Report.ToString());
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
