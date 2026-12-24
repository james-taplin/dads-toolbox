using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// This isolated Editor fixture loads installed managed assemblies read-only.
// It never boots Derail Valley or auditions sound. Catalogue/discovery are
// deliberately seeded, so these checks prove audio hook/lifecycle ownership.
public static class NativeSoundChecks
{
    const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    const string Owner = "jimtaplin.derailvalley.toolbox.locosoundpitch";
    const string Other = "dads-toolbox-fixture.sound-foreign";
    static Assembly toolbox, harmony;
    static Type moduleType, engineType;
    static object module, options;
    static string conflict;
    static readonly List<Object> objects = new List<Object>();
    static readonly StringBuilder report = new StringBuilder();
    static int checks, failures;
    static int ticks, pending;
    static bool countMetadata;
    static int patchSnapshots, patchReads;
    static int signatures;
    static bool countSignatures;
    static void CountSignature() { if (countSignatures) signatures++; }
    static void CountPatchSnapshot() { if(countMetadata)patchSnapshots++; }
    static void CountPatchRead() { if(countMetadata)patchReads++; }
    static void MetadataStart() { patchSnapshots=patchReads=0;countMetadata=true; }
    static int MetadataStop() { countMetadata=false;return patchSnapshots+patchReads; }
    static string output;
    static readonly List<object> foreign = new List<object>();

    static Type T(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
    static object Get(object obj, string name) => (obj is Type ? (Type)obj : obj.GetType()).GetField(name, BF).GetValue(obj is Type ? null : obj);
    static void Set(object obj, string name, object value) => (obj is Type ? (Type)obj : obj.GetType()).GetField(name, BF).SetValue(obj is Type ? null : obj, value);
    static object Call(object obj, string method, params object[] args) => (obj is Type ? (Type)obj : obj.GetType()).GetMethod(method, BF).Invoke(obj is Type ? null : obj, args);
    static void Check(bool condition, string label) { checks++; report.AppendLine((condition ? "PASS " : "FAIL ") + label); if (!condition) failures++; }
    static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.0001f;
    static object New(Type type) => Activator.CreateInstance(type, true);
    static TObj Keep<TObj>(TObj obj) where TObj : Object { objects.Add(obj); return obj; }
    static bool Active(object obj) => (bool)obj.GetType().GetProperty("Active").GetValue(obj, null);
    static string Status(object obj) => (string)obj.GetType().GetProperty("Status").GetValue(obj, null);
    static object Module(Action<string> log = null, Func<string> probe = null) => Activator.CreateInstance(moduleType,
        options, log ?? (Action<string>)(s => report.AppendLine("INFO " + s)), output, probe ?? (Func<string>)(() => conflict));

    static MethodBase[] OwnedMethods(string id)
    {
        var ht = harmony.GetType("HarmonyLib.Harmony", true);
        return ((IEnumerable)ht.GetMethod("GetAllPatchedMethods").Invoke(null, null)).Cast<MethodBase>()
            .Where(m => { var info = ht.GetMethod("GetPatchInfo").Invoke(null, new object[] { m });
                return ((IEnumerable)info.GetType().GetProperty("Owners").GetValue(info, null)).Cast<string>().Contains(id); }).ToArray();
    }
    static object ForeignPatch(string id, MethodBase target)
    {
        var ht = harmony.GetType("HarmonyLib.Harmony", true);
        var instance = Activator.CreateInstance(ht, id);
        foreign.Add(instance);
        var hm = Activator.CreateInstance(harmony.GetType("HarmonyLib.HarmonyMethod", true), typeof(NativeSoundChecks).GetMethod("Observe", BF));
        var patch = ht.GetMethod("Patch");
        var args = new object[patch.GetParameters().Length]; args[0] = target; args[2] = hm; patch.Invoke(instance, args);
        return instance;
    }
    static void Observe() { }
    static bool ClockTick() { ticks++; return false; }
    static bool ClockPending() { pending++; return false; }
    static void ThrowDuringPitch() { throw new InvalidOperationException("controlled later-prefix failure"); }
    static object Prefix(string id, MethodBase target, string method, int priority = 400)
    {
        var ht = harmony.GetType("HarmonyLib.Harmony", true);
        var instance = Activator.CreateInstance(ht, id); foreign.Add(instance);
        var hm = Activator.CreateInstance(harmony.GetType("HarmonyLib.HarmonyMethod", true), typeof(NativeSoundChecks).GetMethod(method, BF));
        Set(hm, "priority", priority);
        var patch = ht.GetMethod("Patch"); var args = new object[patch.GetParameters().Length];
        args[0] = target; args[1] = hm; patch.Invoke(instance, args); return instance;
    }
    static void Unpatch(object instance, string id)
    {
        // The same synthetic observer method is intentionally reused by two
        // owners. Harmony.UnpatchAll can remove that method under both IDs;
        // match production's owner-filtered per-target overload instead.
        var ht = instance.GetType();
        var kind = harmony.GetType("HarmonyLib.HarmonyPatchType", true);
        var method = ht.GetMethod("Unpatch", new[] { typeof(MethodBase), kind, typeof(string) });
        foreach (var target in OwnedMethods(id)) method.Invoke(instance, new[] { (object)target, Enum.Parse(kind, "All"), id });
    }

    sealed class AudioFixture
    {
        internal Component car, layered;
        internal AudioSource source, direct;
        internal AudioClip clip, custom;
        internal object engine, layer, binding, catalogue;
        internal MethodInfo setPitch;
        internal float baseline;
    }

    static AudioFixture CreateAudio()
    {
        var f = new AudioFixture();
        var root = Keep(new GameObject("Controlled CCL audio ownership")); root.SetActive(false);
        f.car = root.AddComponent(T("TrainCar"));
        var livery = Keep(ScriptableObject.CreateInstance(T("DV.ThingTypes.TrainCarLivery")));
        Set(livery, "id", "ToolboxSoundFixture"); Set(f.car, "carLivery", livery);
        f.engine = New(engineType.GetNestedType("Engine", BF));
        Set(f.engine, "Car", f.car); Set(f.engine, "Stock", false); Set(f.engine, "Steam", false); Set(f.engine, "Mass", 200d);
        ((IList)Get(engineType, "Engines")).Add(f.engine);
        f.catalogue = Get(engineType, "Catalogue");
        var donor = New(T("DadsToolbox.LocoSound.StockAudio+Donor"));
        Set(donor, "Id", "ControlledNativeDonor"); Set(donor, "Mask", 1); Set(donor, "Mass", 100d);
        ((IList)Get(f.catalogue, "Donors")).Add(donor);
        f.clip = Keep(AudioClip.Create("Exact native reference fixture", 4096, 1, 22050, false));
        f.custom = Keep(AudioClip.Create("Same-name replacement fixture", 4096, 1, 22050, false));
        var info = New(T("DadsToolbox.LocoSound.StockAudio+ClipInfo"));
        Set(info, "Donors", 1); Set(info, "Kind", Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"), "Unknown"));
        ((IDictionary)Get(f.catalogue, "Clips")).Add(f.clip, info);

        var audioRoot = new GameObject("Exterior controlled layer"); audioRoot.transform.SetParent(root.transform, false);
        f.layered = audioRoot.AddComponent(T("LayeredAudio"));
        Set(f.layered, "type", Enum.Parse(T("LayeredAudio+Type"), "Continuous"));
        f.source = audioRoot.AddComponent<AudioSource>(); f.source.playOnAwake = false; f.source.clip = f.clip;
        f.layer = New(T("LayeredAudio+Layer")); Set(f.layer, "source", f.source); Set(f.layer, "startPitch", 1.2f);
        var layers = Array.CreateInstance(f.layer.GetType(), 1); layers.SetValue(f.layer, 0); Set(f.layered, "layers", layers);
        f.setPitch = f.layer.GetType().GetMethod("SetPitch", BF);
        f.setPitch.Invoke(f.layer, new object[] { .5f, true, .5f, 1.5f }); f.baseline = f.source.pitch;
        f.binding = New(engineType.GetNestedType("Binding", BF));
        Set(f.binding, "Engine", f.engine); Set(f.binding, "Audio", f.layered); Set(f.binding, "Source", f.source); Set(f.binding, "Clip", f.clip);
        Set(f.binding, "Donors", 1); Set(f.binding, "Kind", Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"), "Unknown"));
        Call(Get(f.binding, "AllowedClips"), "Add", f.clip);
        ((IDictionary)Get(engineType, "Layers")).Add(f.layer, f.binding);
        Call(Get(engineType, "Layered"), "Add", f.layered);
        ((IList)Get(f.engine, "Nodes")).Add(f.layered);
        var directRoot = new GameObject("Exterior native failure fixture"); directRoot.transform.SetParent(root.transform, false);
        f.direct = directRoot.AddComponent<AudioSource>(); f.direct.playOnAwake = true; f.direct.clip = f.clip; f.direct.pitch = 1.1f;
        return f;
    }

    static void Pitch(AudioFixture f) => f.setPitch.Invoke(f.layer, new object[] { .5f, true, .5f, 1.5f });
    static void Refresh() => Call(engineType, "Refresh", new object[] { null });
    static void Discover(AudioFixture f) => Call(T("DadsToolbox.LocoSound.DirectAudio"), "Discover", f.engine, f.catalogue, new[] { f.car.gameObject });

    static void DiscoveryCostChecks(AudioFixture f)
    {
        var roots = (IDictionary)Get(engineType, "Roots");
        var bindings = (IDictionary)Get(engineType, "Layers");
        var node = new GameObject("Many-layer discovery fixture"); node.transform.SetParent(f.car.transform, false);
        var audio = node.AddComponent(T("LayeredAudio"));
        var layerType = T("LayeredAudio+Layer");
        var layers = Array.CreateInstance(layerType, 64);
        for (int i = 0; i < layers.Length; i++)
        {
            var source = node.AddComponent<AudioSource>(); source.playOnAwake = false; source.clip = f.clip;
            var layer = New(layerType); Set(layer, "source", source); Set(layer, "startPitch", 1f);
            Set(layer, "clips", new[] { f.clip }); layers.SetValue(layer, i);
        }
        Set(audio, "layers", layers);
        // GetComponentInParent on Unity 2019 does not discover an inactive
        // hierarchy here. Only the isolated audio node becomes active; the
        // TrainCar stays inactive and no clips are played.
        node.transform.SetParent(null, false);
        var counter = Prefix("dads-toolbox-fixture.sound-signatures", T("DadsToolbox.LocoSound.StockAudio").GetMethod("Signature", BF), "CountSignature");
        roots[node.transform] = f.engine;
        try
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            signatures = 0; countSignatures = true;
            int discovered = 0;
            foreach (var layer in layers)
            {
                var args = new object[] { layer, null };
                if ((bool)Call(engineType, "TryBinding", args) && args[1] != null && bindings.Contains(layer)) discovered++;
            }
            countSignatures = false; timer.Stop();
            report.AppendLine("MEASURE lazy discovery of 64 layers: bindings=" + discovered + "; signatures=" + signatures + "; ms=" + timer.Elapsed.TotalMilliseconds.ToString("F2"));
            Check(discovered == 64, "all 64 native layers actually enter discovery and receive ownership bindings");
            Check(signatures == 1, "64 layers of one audio module generate its full authored signature once rather than once per layer");

            // A replacement engine/discovery lifetime must inspect changed authored metadata.
            foreach (var layer in layers) bindings.Remove(layer);
            Set(layers.GetValue(0), "clips", new[] { f.custom });
            audio.name = "CabFan";
            var replacement = New(engineType.GetNestedType("Engine", BF)); Set(replacement, "Car", f.car);
            roots[node.transform] = replacement;
            signatures = 0; countSignatures = true;
            foreach (var layer in layers) { var args = new object[] { layer, null }; Call(engineType, "TryBinding", args); }
            countSignatures = false;
            Check(signatures == 1 && layers.Cast<object>().All(layer => Get(bindings[layer], "Kind").ToString() == "CabEquipment"),
                "new discovery after clip and cab-metadata changes rebuilds signatures and reclassifies bindings");

            var hierarchyType = T("DadsToolbox.LocoSound.StockAudio").GetNestedType("Hierarchy", BF);
            if (hierarchyType == null) Check(false, "shared discovery hierarchy avoids overlapping root traversals");
            else
            {
                var child = new GameObject("Overlapping inventory root"); child.transform.SetParent(node.transform, false);
                var hierarchy = Activator.CreateInstance(hierarchyType, BF, null, new object[] { new[] { node, child, child } }, null);
                var readRoots = (Array)Get(hierarchy, "Roots");
                var sources = ((IEnumerable)Get(hierarchy, "Sources")).Cast<AudioSource>().ToArray();
                Check(readRoots.Length == 1 && sources.Length == sources.Distinct().Count() && sources.Length >= 64,
                    "shared discovery inventory visits overlapping roots once and retains each real AudioSource once");
            }
        }
        finally
        {
            countSignatures = false; Unpatch(counter, "dads-toolbox-fixture.sound-signatures");
            foreach (var layer in layers) { bindings.Remove(layer); ((IList)Get(f.engine, "LayerKeys")).Remove(layer); }
            ((IList)Get(f.engine, "Nodes")).Remove(audio); Call(Get(engineType, "Layered"), "Remove", audio);
            var modules = f.engine.GetType().GetField("Modules", BF); if (modules != null) ((IDictionary)modules.GetValue(f.engine)).Remove(audio);
            roots.Remove(node.transform); Object.DestroyImmediate(node);
        }

        var logOnce = engineType.GetMethod("LogOnce", BF);
        if (logOnce == null) Check(false, "unique discovery errors keep a bounded diagnostic deduplication history");
        else
        {
            for (int i = 0; i < 512; i++) logOnce.Invoke(null, new object[] { "controlled unique discovery error " + i });
            var history = Get(engineType, "Logged");
            Check((int)history.GetType().GetProperty("Count").GetValue(history, null) <= 256 && !(bool)logOnce.Invoke(null, new object[] { "controlled unique discovery error 511" }),
                "unique discovery errors keep a bounded history while the latest repeated error stays suppressed");
        }
        var describedField = engineType.GetField("DescribedCars", BF);
        if (describedField == null) Check(false, "spawn and despawn release per-car diagnostic deduplication entries");
        else
        {
            var described = (IDictionary)describedField.GetValue(null); int before = described.Count;
            for (int i = 0; i < 16; i++)
            {
                var go = new GameObject("Diagnostic ownership fixture"); go.SetActive(false);
                var car = go.AddComponent(T("TrainCar"));
                // TrainAudio is abstract; use the game's concrete implementation
                // without initializing it or entering the live audio manager.
                var trainAudio = go.AddComponent(T("DV.ModularAudioCar.CarModularAudio"));
                if (!trainAudio)
                {
                    Object.DestroyImmediate(go);
                    Check(false, "native CarModularAudio component must exist before exercising despawn ownership");
                    return;
                }
                var engine = New(engineType.GetNestedType("Engine", BF)); Set(engine, "Car", car); Set(engine, "Audio", trainAudio);
                ((IDictionary)Get(engineType, "ByAudio"))[trainAudio] = engine;
                ((IList)Get(engineType, "Engines")).Add(engine); described[car] = "controlled description";
                Call(engineType, "DetachCar", trainAudio, true); Object.DestroyImmediate(go);
            }
            Check(described.Count == before, "sixteen spawn/despawn lifetimes leave no retained per-car diagnostic entries");
        }
    }

    static void DopplerPitchChecks(AudioFixture f)
    {
        // Exercise the real native request/apply methods without booting ECS or
        // audio playback. The inactive object does not run Doppler.Awake.
        var doppler = f.source.gameObject.AddComponent(T("DV.DopplerEffects.Doppler"));
        if (!doppler) throw new InvalidOperationException("Native Doppler fixture component was not created.");
        Set(doppler, "source", f.source); Set(f.layer, "doppler", doppler); Set(f.layer, "useDoppler", true);
        float factor = (float)Math.Pow(2, -.2);
        try
        {
            f.source.pitch = .83f; Pitch(f);
            float requested = (float)Get(doppler, "desiredPitch");
            Check(Near(requested, f.baseline * factor) && Near(f.source.pitch, .83f),
                "native Doppler receives scaled desired pitch before the AudioSource is updated");
            Call(doppler, "ApplyPitch", requested);
            Check(Near(f.source.pitch, f.baseline * factor) && Near((float)Get(f.layer, "startPitch"), 1.2f),
                "native Doppler ApplyPitch writes the scaled request while authored startPitch remains unchanged");
            Set(f.layer, "usePitchCurve", true);
            Set(f.layer, "pitchCurve", AnimationCurve.Linear(0, .5f, 1, 1.5f));
            f.setPitch.Invoke(f.layer, new object[] { .75f, false, .5f, 1.5f });
            requested = (float)Get(doppler, "desiredPitch"); Call(doppler, "ApplyPitch", requested);
            Check(Near(requested, 1.2f * 1.25f * factor) && Near(f.source.pitch, requested),
                "native curve-driven Doppler pitch preserves the curve and applies the configured multiplier");
            Check((bool)Call(module, "Stop") && Near((float)Get(doppler, "desiredPitch"), 1.2f * 1.25f),
                "disabling sound restores the native curve-driven Doppler request");
            Call(doppler, "ApplyPitch", (float)Get(doppler, "desiredPitch"));
            Check(Near(f.source.pitch, 1.2f * 1.25f), "native Doppler apply restores actual source pitch after disabling sound");
            Call(module, "Configure", true, true);
        }
        finally
        {
            Set(f.layer, "usePitchCurve", false); Set(f.layer, "useDoppler", false); Set(f.layer, "doppler", null);
            Object.DestroyImmediate(doppler); Pitch(f);
        }
    }

    static void DirectionalPitchChecks(AudioFixture f)
    {
        var donor=((IList)Get(f.catalogue,"Donors")).Cast<object>().Single(d=>(int)Get(d,"Mask")==1);
        var clipInfo=((IDictionary)Get(f.catalogue,"Clips"))[f.clip];
        var chuffs=Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"),"Chuffs");
        var maximum=options.GetType().GetField("MaximumPitch",BF);
        // Builds before 1.1.0 compared boiler area. Where that field exists, give it the
        // opposite ratio so a build still using it moves the pitch the wrong way.
        var oldEngineArea=f.engine.GetType().GetField("Area",BF);var oldDonorArea=donor.GetType().GetField("Area",BF);
        Action<double,double,float> steam=(mass,donorMass,strength)=>{
            Set(f.engine,"Steam",true); Set(f.engine,"Mass",mass*1000); Set(donor,"Mass",donorMass*1000);
            if(oldEngineArea!=null)oldEngineArea.SetValue(f.engine,donorMass);if(oldDonorArea!=null)oldDonorArea.SetValue(donor,mass);
            Set(options,"Strength",strength); Set(f.binding,"Kind",chuffs); Set(clipInfo,"Kind",chuffs);
            ((IDictionary)Get(f.engine,"ResolvedDonors")).Clear();
        };
        try
        {
            steam(44.50,47,6.4955945f);
            float c48=(float)Math.Pow(44.50/47,-.2*6.4955945f);
            long writes=(long)Get(f.binding,"ShiftWrites"); Pitch(f);
            Check(f.source.pitch>f.baseline && Near(f.source.pitch,f.baseline*c48) && (long)Get(f.binding,"ShiftWrites")==writes+1,
                "steam locomotive lighter than its sound donor raises actual AudioSource pitch and records a write");
            int firstAppliedLog=report.ToString().Split(new[]{"Applied pitch:"},StringSplitOptions.None).Length;
            Check(firstAppliedLog>1,"completed native pitch write produces an applied-pitch diagnostic");
            for(int i=0;i<20;i++)Pitch(f);
            Check(Near(f.source.pitch,f.baseline*c48) && Near((float)Get(f.layer,"startPitch"),1.2f),"repeated upward steam calls preserve native baseline without compounding");
            Check(report.ToString().Split(new[]{"Applied pitch:"},StringSplitOptions.None).Length==firstAppliedLog,"applied-pitch diagnostic is not repeated for every audio update");
            Set(engineType,"Context",f.engine);
            var shot=toolbox.GetType("DadsToolbox.LocoSound.OneShotPatch",true).GetMethod("Prefix",BF);
            var args=new object[]{f.clip,null,null,1.5f};shot.Invoke(null,args);
            Check(Near((float)args[3],1.5f*c48),"lighter steam locomotive raises native one-shot pitch before scheduling");
            steam(47,47,6.4955945f);writes=(long)Get(f.binding,"ShiftWrites");Pitch(f);
            Check(Near(f.source.pitch,f.baseline) && (long)Get(f.binding,"ShiftWrites")==writes,"steam locomotive matching its sound donor mass stays neutral with no pitch write");
            steam(94,47,1);Pitch(f);
            Check(f.source.pitch<f.baseline && Near(f.source.pitch,f.baseline*(float)Math.Pow(2,-.2)),"heavier steam locomotive lowers actual native steam layer pitch");
            steam(18.06,47,1);Pitch(f);
            Check(f.source.pitch>f.baseline,"steam locomotive much lighter than its donor still pitches upward");
            steam(47,18.06,1);Pitch(f);
            Check(f.source.pitch<f.baseline,"steam locomotive much heavier than its donor still pitches downward");
            Check(maximum!=null,"steam upper pitch cap is independently configurable");
            if(maximum!=null)
            {
                maximum.SetValue(options,1.1f);steam(5,47,10);Pitch(f);
                Check(Near(f.source.pitch,f.baseline*1.1f),"steam upper cap limits actual upward pitch writes");
                Set(options,"MinimumPitch",.8f);steam(470,47,10);Pitch(f);
                Check(Near(f.source.pitch,f.baseline*.8f),"steam lower cap limits actual downward pitch writes");
                Set(options,"MinimumPitch",.25f);maximum.SetValue(options,2f);
                steam(44.50,47,0);Pitch(f);
                Check(Near(f.source.pitch,f.baseline),"zero-percent steam strength restores native pitch");
                steam(44.50,47,1);Pitch(f);float normal=f.source.pitch;
                Set(options,"Strength",.5f);Refresh();
                Check(f.source.pitch>f.baseline && f.source.pitch<normal,"steam strength edits refresh captured input at the reduced percentage");
                steam(44.50,47,1);Pitch(f);Discover(f);
                Check(f.direct.pitch>1.1f,"lighter steam locomotive also raises owned direct AudioSource pitch");
                Set(options,"Strength",0f);Refresh();
                Check(Near(f.source.pitch,f.baseline) && Near(f.direct.pitch,1.1f),"zero steam strength restores both layered and direct sources");
                steam(47,47,1);Set(f.engine,"Stock",true);Pitch(f);
                Check(Near(f.source.pitch,f.baseline),"real vanilla identity remains protected with bidirectional steam scaling");
                Set(f.engine,"Stock",false);
                steam(44.50,47,1);f.source.clip=f.custom;Pitch(f);
                Check(Near(f.source.pitch,f.baseline),"custom replacement stays excluded from upward steam scaling");
                f.source.clip=f.clip;Set(f.binding,"Kind",Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"),"CabEquipment"));Pitch(f);
                Check(Near(f.source.pitch,f.baseline),"cab-equipment exclusion also prevents upward steam writes");
            }
            Set(f.binding,"Kind",chuffs);
            steam(94,47,1);Set(options,"NonSteamStrength",0f);Pitch(f);
            Check(Near(f.source.pitch,f.baseline*(float)Math.Pow(2,-.2)),"steam keeps its own strength when diesel strength is zero");
            Set(options,"Strength",0f);Set(options,"NonSteamStrength",10f);Pitch(f);
            Check(Near(f.source.pitch,f.baseline),"diesel strength does not move steam pitch");
            // Two donors share one recording. Equal masses give one answer; different masses stay ambiguous.
            var second=New(T("DadsToolbox.LocoSound.StockAudio+Donor"));Set(second,"Id","SecondNativeDonor");Set(second,"Mask",2);Set(second,"Mass",47000d);
            var donors=(IList)Get(f.catalogue,"Donors");donors.Add(second);
            // Each pitch write reads the donors again from the exact clip in the catalogue.
            var clipDonors=Get(clipInfo,"Donors");Set(clipInfo,"Donors",3);
            var votes=(IDictionary)Get(f.engine,"Votes");votes.Clear();votes[1]=1;
            steam(94,47,1);Set(second,"Mass",30000d);Pitch(f);
            Check(Near(f.source.pitch,f.baseline*(float)Math.Pow(2,-.2)),"donor votes settle a steam recording shared by donors of different mass");
            votes.Clear();Set(second,"Mass",47000d);
            try
            {
                steam(94,47,1);Pitch(f);
                Check(Near(f.source.pitch,f.baseline*(float)Math.Pow(2,-.2)),"steam recording shared by equal-mass donors resolves");
                Set(second,"Mass",30000d);steam(94,47,1);Pitch(f);
                Check(Near(f.source.pitch,f.baseline),"steam recording shared by donors of different mass stays unchanged until a donor is chosen");
            }
            finally { votes.Clear();donors.Remove(second);Set(clipInfo,"Donors",clipDonors);Set(f.engine,"Ambiguous",false);((IDictionary)Get(f.engine,"ResolvedDonors")).Clear(); }
            Set(f.engine,"Steam",false);Set(f.engine,"Mass",50d);Set(donor,"Mass",100d);
            Set(options,"NonSteamStrength",1f);Set(options,"NonSteamMaximumPitch",1.1f);Pitch(f);
            Check(Near(f.source.pitch,f.baseline*1.1f),"lighter diesel receives actual upward pitch bounded by its upper cap");
            Set(f.engine,"Mass",200d);Set(options,"NonSteamMinimumPitch",.9f);Pitch(f);
            Check(Near(f.source.pitch,f.baseline*.9f),"heavier diesel receives actual downward pitch bounded by its lower cap");
            Set(f.engine,"Mass",100d);Pitch(f);
            Check(Near(f.source.pitch,f.baseline),"diesel matching its actual sound donor mass remains neutral");
            Set(f.engine,"Mass",50d);Set(options,"NonSteamMaximumPitch",2f);Set(options,"NonSteamStrength",0f);Pitch(f);
            Check(Near(f.source.pitch,f.baseline),"zero-percent diesel strength restores actual native pitch");
        }
        finally
        {
            Set(engineType,"Context",null);Set(f.engine,"Steam",false);Set(f.engine,"Mass",200d);Set(f.engine,"Stock",false);
            if(oldEngineArea!=null)oldEngineArea.SetValue(f.engine,0d);if(oldDonorArea!=null)oldDonorArea.SetValue(donor,0d);
            Set(donor,"Mass",100d);Set(options,"Strength",1f);Set(options,"MinimumPitch",.25f);if(maximum!=null)maximum.SetValue(options,2f);
            Set(options,"NonSteamStrength",1f);Set(options,"NonSteamMinimumPitch",.25f);Set(options,"NonSteamMaximumPitch",2f);
            Set(f.binding,"Kind",Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"),"Unknown"));Set(clipInfo,"Kind",Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"),"Unknown"));
            f.source.clip=f.clip;((IDictionary)Get(f.engine,"ResolvedDonors")).Clear();Refresh();
            Call(T("DadsToolbox.LocoSound.DirectAudio"),"Clear",true);
        }
    }

    public static void Run() { EditorApplication.update += Start; }
    static void Start()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update -= Start;
        output = Environment.GetEnvironmentVariable("TOOLBOX_SOUND_OUT"); Directory.CreateDirectory(output);
        string game = Environment.GetEnvironmentVariable("TOOLBOX_GAME_PATH");
        string managed = Path.Combine(game, "DerailValley_Data/Managed");
        ResolveEventHandler resolver = (s, e) => {
            foreach (var folder in new[] { managed, Path.Combine(managed, "UnityModManager") })
            { var path = Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll"); if (File.Exists(path)) return Assembly.LoadFrom(path); }
            return null;
        };
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try
        {
            foreach (string file in new[] { "Assembly-CSharp.dll", "DV.LayeredAudio.dll", "DV.NAudio.dll", "DV.ThingTypes.dll" }) Assembly.LoadFrom(Path.Combine(managed, file));
            harmony = Assembly.LoadFrom(Path.Combine(managed, "UnityModManager/0Harmony.dll"));
            toolbox = Assembly.LoadFrom(Environment.GetEnvironmentVariable("TOOLBOX_FIXTURE_DLL"));
            report.AppendLine("Unity " + Application.unityVersion + "; actual DLL: " + toolbox.Location);
            using (var hash = System.Security.Cryptography.SHA256.Create())
            using (var stream = File.OpenRead(toolbox.Location))
                report.AppendLine("Toolbox SHA256: " + BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", ""));
            moduleType = toolbox.GetType("DadsToolbox.LocoSound.SoundPitchModule", true);
            engineType = toolbox.GetType("DadsToolbox.LocoSound.SoundEngine", true);
            options = New(toolbox.GetType("DadsToolbox.LocoSound.SoundOptions", true));
            module = Module();
            Call(module, "Configure", false, true);
            Check(!Active(module) && OwnedMethods(Owner).Length == 0, "saved off creates no owned patches");
            conflict = "ZSounds loaded; restart required"; Call(module, "Configure", true, true);
            Check(!Active(module) && Status(module).Contains("ZSounds"), "public audio incompatibility probe preserves desired-on while inactive");
            conflict = null; Call(module, "Configure", true, true);
            Check(Active(module), "actual six native Harmony class processors activate");
            Check(OwnedMethods(Owner).Length == 20, "exactly twenty intended native audio methods patched under exclusive owner");
            var initial = OwnedMethods(Owner).Select(m => m.ToString()).OrderBy(x => x).ToArray();
            Call(module, "Configure", true, true);
            Check(OwnedMethods(Owner).Length == 20, "repeat configure does not duplicate native hooks");
            var duplicate = Module(); Call(duplicate, "Configure", true, true);
            Check(!Active(duplicate) && Active(module), "second module instance cannot take the engine");
            Check((bool)Call(duplicate, "Unload") && OwnedMethods(Owner).Length == 20, "unloading rejected duplicate preserves first owner");
            var clock = Prefix("dads-toolbox-fixture.sound-clock", engineType.GetMethod("Tick", BF), "ClockTick");
            Prefix("dads-toolbox-fixture.sound-clock", engineType.GetMethod("ProcessPending", BF), "ClockPending");
            var processor=harmony.GetType("HarmonyLib.PatchProcessor",true);
            var metadataCounter=Prefix("dads-toolbox-fixture.sound-metadata",processor.GetMethod("GetAllPatchedMethods",BF),"CountPatchSnapshot");
            Prefix("dads-toolbox-fixture.sound-metadata",processor.GetMethod("GetPatchInfo",BF),"CountPatchRead");
            MetadataStart();
            foreach (float now in new[] { 0f, .05f, .1f, .24f, .25f, .3f, .5f }) Call(module, "Tick", now);
            int stableReads=MetadataStop();
            Check(ticks == 3 && pending == 7, "parent frame dispatcher keeps quarterly discovery cadence and one pending dispatch per update");
            Check(stableReads==0,"stable active sound ticks perform zero Harmony registry snapshots or patch-info reads");
            MetadataStart();Call(module,"Refresh");int refreshReads=MetadataStop();
            Check(Active(module) && refreshReads==0 && OwnedMethods(Owner).Length==20,
                "explicit active refresh retains the intended hook set without scanning for private legacy owners");
            conflict="CCL is temporarily unavailable";
            MetadataStart();Call(module,"Tick",1f);int lostReads=MetadataStop();
            Check(!Active(module) && lostReads>0,"cheap dependency loss stops sound and verifies patch cleanup");
            MetadataStart();foreach(float now in new[]{1.25f,1.5f,1.75f})Call(module,"Tick",now);int blockedReads=MetadataStop();
            Check(blockedReads==0,"unchanged waiting state does not repeatedly sweep retained ownership or cleanup metadata");
            conflict=null;MetadataStart();Call(module,"Tick",2f);int readyReads=MetadataStop();
            Check(Active(module) && readyReads>0,"late dependency readiness revalidates ownership and activates sound");
            Unpatch(metadataCounter,"dads-toolbox-fixture.sound-metadata");
            Unpatch(clock, "dads-toolbox-fixture.sound-clock");
            var f = CreateAudio();
            DiscoveryCostChecks(f);
            DopplerPitchChecks(f);
            DirectionalPitchChecks(f);
            float factor = (float)Math.Pow(2, -.2);
            Set(engineType, "Context", f.engine);
            var oneShot = toolbox.GetType("DadsToolbox.LocoSound.OneShotPatch", true).GetMethod("Prefix", BF);
            var shotArgs = new object[] { f.clip, null, null, 1.5f }; oneShot.Invoke(null, shotArgs);
            Check(Near((float)shotArgs[3], 1.5f * factor), "parentless native one-shot argument uses scoped car ownership before scheduling");
            shotArgs = new object[] { f.custom, null, null, 1.5f }; oneShot.Invoke(null, shotArgs);
            Check(Near((float)shotArgs[3], 1.5f), "custom one-shot clip leaves native starting pitch unchanged");
            Set(f.engine, "Mass", .01d);
            Set(options, "NonSteamMaximumPitch", 3f);
            ((IDictionary)Get(f.engine, "ResolvedDonors")).Clear();
            shotArgs = new object[] { f.clip, null, null, 2f }; oneShot.Invoke(null, shotArgs);
            Check(Near((float)shotArgs[3], 3f), "changed positive one-shot pitch is clamped before native pool deadline calculation");
            Set(f.engine, "Mass", 200d); Set(options, "NonSteamMaximumPitch", 2f);
            Set(engineType, "Context", null);
            Pitch(f);
            Check(Near(f.source.pitch, f.baseline * factor), "native Layer.SetPitch applies configured mass multiplier to native baseline");
            Check(Near((float)Get(f.layer, "startPitch"), 1.2f), "layer finalizer restores authored startPitch");
            var throwing = Prefix("dads-toolbox-fixture.sound-throw", f.setPitch, "ThrowDuringPitch", 0);
            bool threw = false;
            try { Pitch(f); } catch (TargetInvocationException ex) { threw = ex.InnerException is InvalidOperationException; }
            Check(threw && Near((float)Get(f.layer, "startPitch"), 1.2f), "native pitch finalizer restores temporary baseline when a later prefix throws");
            Unpatch(throwing, "dads-toolbox-fixture.sound-throw");
            for (int i = 0; i < 30; i++) Pitch(f);
            Check(Near(f.source.pitch, f.baseline * factor), "repeated native pitch calls do not compound");
            Set(f.engine, "Stock", true); Pitch(f);
            Check(Near(f.source.pitch, f.baseline), "vanilla/non-CCL protected state stays native");
            Set(f.engine, "Stock", false);
            Set(f.binding, "Kind", Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"), "CabEquipment")); Pitch(f);
            Check(Near(f.source.pitch, f.baseline), "cab-equipment classification excludes pitch writes");
            Set(f.binding, "Kind", Enum.Parse(T("DadsToolbox.LocoSound.SoundKind"), "Unknown"));
            f.source.clip = f.custom; Pitch(f);
            Check(Near(f.source.pitch, f.baseline), "replacement clip is not adopted by layer binding");
            f.source.clip = f.clip; Pitch(f);
            Discover(f);
            Check(Near(f.direct.pitch, 1.1f * factor), "native playOnAwake direct source receives size pitch");
            f.direct.pitch = .77f; Refresh();
            Check(Near(f.direct.pitch, .77f), "foreign direct-source pitch change relinquishes ownership");
            Call(T("DadsToolbox.LocoSound.DirectAudio"), "Clear", false); Discover(f);
            Check(Near(f.direct.pitch, .77f), "full reference rebuild preserves relinquished source marker");
            Call(T("DadsToolbox.LocoSound.DirectAudio"), "Remove", f.engine, false); Discover(f);
            Check(Near(f.direct.pitch, .77f), "per-car rebuild preserves relinquished source marker");
            var target = f.setPitch;
            var other = ForeignPatch(Other, target);
            Check(OwnedMethods(Other).Length == 1, "foreign Harmony observer shares native target");
            Check((bool)Call(module, "Stop"), "stop succeeds after restoring owned native continuous layer");
            Check(Near(f.source.pitch, f.baseline) && Near(f.direct.pitch, .77f), "stop restores owned layer and preserves foreign direct pitch");
            Check(OwnedMethods(Owner).Length == 0 && OwnedMethods(Other).Length == 1, "stop removes only sound feature hooks");
            Check((bool)moduleType.GetProperty("DesiredEnabled").GetValue(module, null), "runtime stop preserves saved desired preference");
            Call(module, "Tick", 100f);
            Call(module, "Refresh");
            Check(!Active(module) && OwnedMethods(Owner).Length == 0 && Near(f.source.pitch, f.baseline), "explicit stop prevents Tick and manual Refresh from reactivating audio while parent is off");
            Check((bool)moduleType.GetProperty("DesiredEnabled").GetValue(module, null), "stopped Tick/Refresh retain the saved desired-on preference");
            Call(module, "Configure", true, true); Pitch(f); Discover(f);
            Check(Active(module) && Near(f.source.pitch, f.baseline * factor) && Near(f.direct.pitch, .77f), "re-enable restores effect without reclaiming relinquished source");
            Check(OwnedMethods(Owner).Select(m => m.ToString()).OrderBy(x => x).SequenceEqual(initial), "re-enable restores exact native hook set");
            conflict = "Late ZSounds activation"; Call(module, "Configure", true, true);
            Check(!Active(module) && Near(f.source.pitch, f.baseline), "late native conflict stops and restores only sound module");
            conflict = null; Call(module, "Configure", true, true);
            Check((bool)Call(module, "Unload"), "final unload cleans stopped engine");
            Call(module, "Configure", true, true);
            Check(!Active(module) && OwnedMethods(Owner).Length == 0, "final unloaded instance cannot restart");
            Check(((IDictionary)Get(engineType, "Layers")).Count == 0 && Get(engineType, "Config") == null, "unload clears audio bindings/options/context for fresh lifetime");
            module = Module(s => { throw new InvalidOperationException("host logger failed"); });
            Call(module, "Configure", true, true);
            Check(Active(module), "fresh lifetime tolerates host logger faults and activates");
            Check((bool)Call(module, "Unload") && OwnedMethods(Other).Length == 1, "fresh lifetime unload preserves foreign patch");
            module = Module(probe: () => { throw new InvalidOperationException("probe failed"); });
            Call(module, "Configure", true, true);
            Check(!Active(module) && Status(module).Contains("check failed"), "failing compatibility probe fails closed locally");
            Check((bool)Call(module, "Unload"), "failed-closed module unload is safe");
            Unpatch(other, Other);
            var ownerCollision = ForeignPatch(Owner, target);
            module = Module(); Call(module, "Configure", true, true);
            Check(!Active(module) && Status(module).Contains("already in use"), "residual integrated owner rejects duplicate installation before engine takeover");
            Check((bool)Call(module, "Unload") && OwnedMethods(Owner).Length == 1, "rejected owner collision cannot unpatch existing owner");
            Unpatch(ownerCollision, Owner);
        }
        catch (Exception ex) { failures++; report.AppendLine("ERROR " + ex); }
        finally
        {
            try { if (module != null) Call(module, "Unload"); } catch (Exception ex) { report.AppendLine("CLEANUP " + ex); failures++; }
            countMetadata=false;
            foreach (var id in new[] { Owner, Other, "dads-toolbox-fixture.sound-clock", "dads-toolbox-fixture.sound-throw", "dads-toolbox-fixture.sound-metadata", "dads-toolbox-fixture.sound-signatures" })
                try { if (harmony != null) Unpatch(Activator.CreateInstance(harmony.GetType("HarmonyLib.Harmony"), id), id); } catch { }
            foreach (var obj in objects.AsEnumerable().Reverse()) if (obj) Object.DestroyImmediate(obj);
            report.AppendLine("Checks: " + checks + "; failures: " + failures);
            File.WriteAllText(Path.Combine(output, "native-fixture-checks.txt"), report.ToString());
            AppDomain.CurrentDomain.AssemblyResolve -= resolver;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
