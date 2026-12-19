using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using UnityEngine;
using UnityEditor;

public static class NativePrimerChecks
{
    const BindingFlags F = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string n) { return AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(n)).First(t=>t!=null); }
    static object Field(Type t,string n) { return t.GetField(n,F).GetValue(null); }
    static object Get(object x,string n) { return x.GetType().GetField(n,F).GetValue(x); }
    static void Set(object x,string n,object v) { x.GetType().GetField(n,F).SetValue(x,v); }
    static List<string> report = new List<string>();
    static int checks, failures;
    static void Check(bool ok,string label) { checks++; if(!ok) failures++; report.Add((ok?"PASS ":"FAIL ")+label); }
    static Type provider, manager, livery;
    static IDictionary themes;
    static Component Car(string id)
    {
        var go=new GameObject(id); go.SetActive(false);
        var car=go.AddComponent(T("TrainCar"));
        var l=ScriptableObject.CreateInstance(livery); Set(l,"id",id);
        var parent=ScriptableObject.CreateInstance(livery.GetField("parentType",F).FieldType);
        Set(parent,"id",id); Set(l,"parentType",parent); Set(l,"prefab",go); Set(car,"carLivery",l);
        var logic=FormatterServices.GetUninitializedObject(car.GetType().GetField("logicCar",F).FieldType);
        Set(logic,"carGuid",id); Set(car,"logicCar",logic);
        return car;
    }
    static void Theme(string name,params Component[] cars)
    {
        var t=ScriptableObject.CreateInstance(T("SkinManagerMod.CustomPaintTheme")); t.name=name;
        foreach(var c in cars) ((HashSet<string>)Get(t,"SupportedCCLIds")).Add(c.name);
        themes[name]=t;
    }
    // Supply arbitrary chooser outputs without replacing the provider or its cache.
    static object Chooser()
    {
        var b=T("SkinManagerMod.SkinChooser");
        var m=b.GetMethod("TryChooseSkin",F);
        var d=AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("PrimerFixture"),AssemblyBuilderAccess.Run)
            .DefineDynamicModule("Fixture").DefineType("ProgrammedChooser",TypeAttributes.Public,b);
        var answer=d.DefineField("answer",typeof(string),FieldAttributes.Public);
        var accept=d.DefineField("accept",typeof(bool),FieldAttributes.Public);
        var method=d.DefineMethod(m.Name,MethodAttributes.Public|MethodAttributes.Virtual,typeof(bool),m.GetParameters().Select(p=>p.ParameterType).ToArray());
        var il=method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld,answer); il.Emit(OpCodes.Stind_Ref);
        il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld,accept); il.Emit(OpCodes.Ret);
        d.DefineMethodOverride(method,m);
        return Activator.CreateInstance(d.CreateType());
    }
    static void Pick(Component car,string expected,string label)
    {
        var result=(string)provider.GetMethod("GetNewSkin",F).Invoke(null,new object[]{car});
        var pair=provider.GetProperty("LastChosenSkin",F).GetValue(null,null);
        Check(result==expected && (string)Get(pair,"SkinName")==expected && Get(pair,"CarType")==Get(car,"carLivery"),
            label+" returned "+(result??"<unset>")+" and checked cache");
    }
    static void Save(Component car,string paint)
    {
        var map=(IDictionary)Field(manager,"carGuidToAppliedSkinMap");
        var inside=(IDictionary)Field(manager,"interiorSkinMap");
        var painter=car.GetComponent(T("DV.Customization.Paint.TrainCarPaint")) as Behaviour;
        if(!painter) {
            painter=(Behaviour)car.gameObject.AddComponent(T("DV.Customization.Paint.TrainCarPaint"));
            painter.enabled=false;
            Set(car,"<PaintExterior>k__BackingField",painter);
        }
        var apply=manager.GetMethods(F).Single(m=>m.Name=="ApplySkin" && m.GetParameters()[1].ParameterType==typeof(string));
        apply.Invoke(null,new object[]{car,paint,Enum.Parse(apply.GetParameters()[2].ParameterType,"Exterior")});
        Check(Get(painter,"currentTheme")==themes[paint],"explicit paint "+paint);
        var put=manager.GetMethod("SetAppliedCarSkin",F);
        put.Invoke(null,new object[]{car,paint,Enum.Parse(put.GetParameters()[2].ParameterType,"Exterior")});
        var json=manager.GetMethod("GetCarsSaveData",F).Invoke(null,null);
        map.Clear(); inside.Clear();
        manager.GetMethod("LoadCarsSaveData",F).Invoke(null,new[]{json});
        var pair=manager.GetMethod("GetCurrentCarSkin",F).Invoke(null,new object[]{car,true});
        Check((string)Get(pair,"Item1")==paint && (string)map[car.name]==paint && !inside.Contains(car.name),
            "Skin Manager save/reload "+paint+" with unset interior");
    }
    public static void Run() { EditorApplication.update+=Start; }
    static void Start()
    {
        if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update-=Start;
        var game=Environment.GetEnvironmentVariable("TOOLBOX_GAME_PATH");
        var managed=Path.Combine(game,"DerailValley_Data/Managed");
        var dirs=new[]{managed,managed+"/UnityModManager",game+"/Mods/SkinManagerMod",game+"/Mods/PassengerJobs",
            game+"/Mods/DVCustomCarLoader",game+"/Mods/DVLangHelper"};
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string file=new AssemblyName(e.Name).Name+".dll";
            foreach(var dir in dirs) if(File.Exists(Path.Combine(dir,file))) return Assembly.LoadFrom(Path.Combine(dir,file));
            return null;
        };
        try
        {
            Assembly.LoadFrom(managed+"/Assembly-CSharp.dll"); Assembly.LoadFrom(managed+"/DV.ThingTypes.dll");
            Assembly.LoadFrom(dirs[1]+"/0Harmony.dll"); Assembly.LoadFrom(dirs[1]+"/UnityModManager.dll");
            var sm=Assembly.LoadFrom(dirs[2]+"/SkinManagerMod.dll");
            var box=Assembly.LoadFrom(Environment.GetEnvironmentVariable("TOOLBOX_FIXTURE_DLL"));
            var settings=T("SkinManagerMod.Main").GetProperty("Settings",F);
            var opts=Activator.CreateInstance(settings.PropertyType);
            Set(opts,"defaultSkinsMode",Enum.ToObject(opts.GetType().GetField("defaultSkinsMode",F).FieldType,3));
            settings.SetValue(null,opts,null);
            provider=T("SkinManagerMod.SkinProvider"); manager=T("SkinManagerMod.SkinManager"); livery=T("DV.ThingTypes.TrainCarLivery");
            themes=(IDictionary)Field(provider,"_themeDict");
            var choices=(IList)Field(provider,"SkinChoosers"); var test=Chooser(); choices.Add(test);
            var freight=Car("BoxcarBrown"); var loco=Car("CCL-GP7"); var tender=Car("TenderSteamHeavy");
            var a=Car("PassengerRed"); var b=Car("CCL-Coach");
            Theme("Null",freight,loco,tender,a,b);
            ((IDictionary)Field(provider,"_builtInThemeDict"))["Null"]=themes["Null"];
            Theme("DVRT",freight,loco,a); Theme("DVRT_New",tender); Theme("Private",freight);
            Set(test,"accept",true); Set(test,"answer","Null"); Pick(freight,"Null","baseline");
            var fix=Activator.CreateInstance(box.GetType("DadsToolbox.AutomaticPrimerFix",true));
            int warnings=0;
            Action<Assembly,string> configure=(optional,reason)=>fix.GetType().GetMethod("Configure").Invoke(fix,
                new object[]{sm,optional,reason,(Action<string>)(line=>{warnings++;report.Add(line);})});
            configure(null,null);
            foreach(var s in new[]{"Null"," nUlL ","",null,"  ","Missing","DVRT_New"})
            { Set(test,"answer",s); Pick(freight,"DVRT","invalid "+(s??"<C# null>")); }
            var alias=ScriptableObject.CreateInstance(T("SkinManagerMod.CustomPaintTheme"));
            alias.name="PrimerAlias"; ((HashSet<string>)Get(alias,"SupportedCCLIds")).Add(freight.name);
            themes["PrimerAlias"]=alias;
            var builtins=(IDictionary)Field(provider,"_builtInThemeDict");
            builtins["Null"]=alias; Set(test,"answer","PrimerAlias"); Pick(freight,"DVRT","primer identity");
            builtins["Null"]=themes["Null"]; themes.Remove("PrimerAlias");
            Set(test,"answer","Private"); Pick(freight,"Private","valid custom");
            Set(test,"answer","Null"); Pick(loco,"DVRT","CCL ID"); Pick(tender,"DVRT_New","factory fallback");
            Pick(b,null,"no factory"); Pick(b,null,"no factory repeated"); Check(warnings==1,"one warning");
            Set(test,"accept",false); Pick(freight,"DVRT","declined"); Pick(tender,"DVRT_New","declined default missing");
            Assembly.LoadFrom(dirs[2]+"/SkinManagerMod.CCL.dll");
            var sets=(IDictionary)Field(T("SkinManagerMod.CCL.Bootstrap"),"_fullTrainsetMap");
            var set=Array.CreateInstance(livery,2); set.SetValue(Get(tender,"carLivery"),0); set.SetValue(Get(loco,"carLivery"),1);
            var trains=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(set.GetType()));
            trains.Add(set); sets[Get(loco,"carLivery")]=trains;
            var ccl=Activator.CreateInstance(T("SkinManagerMod.CCL.CCLTrainsetSkinChooser"));
            choices.Add(ccl);
            var args=new object[]{loco,null};
            Check((bool)ccl.GetType().GetMethod("TryChooseSkin").Invoke(ccl,args) && (string)args[1]=="DVRT_New","CCL chooser inherited incompatible tender paint");
            Pick(loco,"DVRT","CCL chooser corrected"); choices.Remove(ccl);
            Save(loco,(string)Get(provider.GetProperty("LastChosenSkin",F).GetValue(null,null),"SkinName"));
            var next=Activator.CreateInstance(test.GetType()); Set(next,"accept",true); Set(next,"answer","Private");
            choices.Add(next); Pick(freight,"Private","decline passes through"); choices.Clear();
            foreach(var name in new[]{"Null","Relic","Relic_Rusty","Private","DVRT"})
            {
                if(!themes.Contains(name)) Theme(name,freight);
                Save(freight,name);
            }
            Assembly.LoadFrom(dirs[3]+"/PassengerJobs.dll");
            var bridge=Assembly.LoadFrom(dirs[3]+"/PassengerJobs.Skins.dll");
            var entry=FormatterServices.GetUninitializedObject(T("UnityModManagerNet.UnityModManager+ModEntry"));
            Set(entry,"Logger",Activator.CreateInstance(T("UnityModManagerNet.UnityModManager+ModEntry+ModLogger"),new object[]{"primer-fixture"}));
            T("PassengerJobs.PJMain").GetProperty("ModEntry",F).SetValue(null,entry,null);
            var pt=T("PassengerJobs.Skins.PassengerSkinChooser"); var pj=Activator.CreateInstance(pt); choices.Add(pj);
            var train=Array.CreateInstance(livery,2); train.SetValue(Get(a,"carLivery"),0); train.SetValue(Get(b,"carLivery"),1);
            Action begin=()=>pt.GetMethod("OnBeginSpawnConsist",F).Invoke(pj,new object[]{train});
            Action end=()=>pt.GetMethod("OnAfterSpawnConsist",F).Invoke(pj,new object[]{null});
            begin(); Check((string)Get(pj,"_chosenConsistSkin")=="Null","native PreferDefaults forced only common built-in primer"); end();
            configure(bridge,null);
            begin(); Pick(a,null,"no shared paint A"); Pick(b,null,"no shared paint B"); end();
            Theme("Shared",a,b); begin();
            Check((string)Get(pj,"_chosenConsistSkin")=="Shared","shared cache corrected before spawning");
            Pick(a,"Shared","mixed A"); Pick(b,"Shared","mixed B"); end();
            Theme("DVRT",a,b,freight,loco); begin();
            Pick(a,"DVRT","common factory A"); Pick(b,"DVRT","common factory B"); end();
            Pick(freight,"DVRT","post-consist");
            configure(bridge,"Off"); choices.Clear(); choices.Add(test); Set(test,"accept",true);
            Pick(freight,"Null","disabled");
            configure(bridge,null); Pick(freight,"DVRT","re-enabled"); configure(null,"Off");
        }
        catch(Exception e) { failures++; report.Add(e.ToString()); }
        report.Add("Checks: "+checks+"; failures: "+failures);
        File.WriteAllLines(Path.Combine(Environment.GetEnvironmentVariable("TOOLBOX_FIXTURE_OUT"),"native-fixture-checks.txt"),report);
        EditorApplication.Exit(failures==0?0:1);
    }
}
