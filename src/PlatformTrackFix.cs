using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DadsToolbox
{
    // DV People ties each waiting and getting-off point to a track by its saved
    // name. When another mod, such as DoubleTrack, renames that track, the point
    // gets no track, or one with the same name somewhere else on the map. No train
    // is then seen there: no conductor, and nobody boards. DV People has already
    // looked up the track beside the point, so use that one instead.
    //
    // Only the track in use changes. DV People writes the saved name to its group
    // files, so that is never touched.
    public sealed class PlatformTrackFix
    {
        public const string HarmonyId = "jimtaplin.derailvalley.toolbox.platformtracks";
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        // DV People boards passengers from cars within 15 m of a point.
        private const float NearMetres = 15f;

        private static FieldInfo savedName, boundTrack, kind;
        private static PropertyInfo root;
        private static MethodInfo search;
        private static object waiting, gettingOff;
        private static Action<string> report;
        private static object searchedMarker;
        private static RailTrack searchedTrack;
        private static int corrected;
        private static bool reported;

        private Harmony harmony;
        private Func<bool> peopleLoaded;
        private bool wasLoaded;
        public static bool LogEach;
        public bool Active { get; private set; }
        public string Status { get; private set; } = "Inactive";

        public bool Install(Assembly people, Action<string> log)
        {
            if (Active) return true;
            var marker = people == null ? null : people.GetType("DV_People.PeopleMarker", false);
            var main = people == null ? null : people.GetType("DV_People.Main", false);
            var bind = marker == null ? null : marker.GetMethod("BindSavedPassengerBoardingTrack", Any, null, Type.EmptyTypes, null);
            search = marker == null ? null : marker.GetMethod("ResolvePassengerBoardingTrack", Any, null, Type.EmptyTypes, null);
            savedName = marker == null ? null : marker.GetField("PassengerBoardingTrackName", Any);
            boundTrack = marker == null ? null : marker.GetField("_passengerBoardingTrack", Any);
            kind = marker == null ? null : marker.GetField("MarkerType", Any);
            root = marker == null ? null : marker.GetProperty("Root", Any);
            var session = main == null ? null : main.GetProperty("SessionActive", Any);
            if (bind == null || bind.IsStatic || search == null || search.IsStatic || search.ReturnType != typeof(RailTrack) ||
                savedName == null || savedName.FieldType != typeof(string) ||
                boundTrack == null || boundTrack.FieldType != typeof(RailTrack) ||
                kind == null || !kind.FieldType.IsEnum ||
                !Enum.IsDefined(kind.FieldType, "SpawnPassenger") || !Enum.IsDefined(kind.FieldType, "DeboardTarget") ||
                root == null || root.PropertyType != typeof(GameObject) ||
                session == null || session.PropertyType != typeof(bool) || !session.GetGetMethod(true).IsStatic)
            {
                Release();
                Status = "Inactive: incompatible DV People platform points.";
                return false;
            }

            if (Owned(bind) || Owned(search))
            {
                Release();
                Status = "Inactive: this fix already has a patch owner (duplicate copy).";
                return false;
            }

            try
            {
                waiting = Enum.Parse(kind.FieldType, "SpawnPassenger");
                gettingOff = Enum.Parse(kind.FieldType, "DeboardTarget");
                peopleLoaded = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), session.GetGetMethod(true));
                wasLoaded = peopleLoaded();
                report = log;
                reported = false;
                corrected = 0;
                harmony = new Harmony(HarmonyId);
                harmony.Patch(search, postfix: new HarmonyMethod(typeof(PlatformTrackFix).GetMethod("AfterSearch", Any)));
                harmony.Patch(bind, prefix: new HarmonyMethod(typeof(PlatformTrackFix).GetMethod("BeforeBind", Any)),
                    postfix: new HarmonyMethod(typeof(PlatformTrackFix).GetMethod("AfterBind", Any)));
                Active = true;
                Status = "Active: platform points on renamed tracks use the track beside them.";
                if (log != null) log(Status);
                return true;
            }
            catch (Exception ex)
            {
                Release();
                Status = "Inactive: platform point correction failed: " + ex.GetType().Name + ": " + ex.Message;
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

        // One line for each world loaded, once DV People has placed every group.
        public void Tick()
        {
            if (!Active) return;
            bool loaded = peopleLoaded();
            if (loaded == wasLoaded) return;
            wasLoaded = loaded;
            if (loaded && report != null)
                report(corrected == 0 ? "No platform points needed correcting." :
                    "Matched " + corrected + " platform points to the track beside them.");
            corrected = 0;
        }

        private void Release()
        {
            if (harmony != null) harmony.UnpatchAll(HarmonyId);
            harmony = null;
            peopleLoaded = null;
            savedName = boundTrack = kind = null;
            root = null;
            search = null;
            waiting = gettingOff = null;
            searchedMarker = null;
            searchedTrack = null;
            report = null;
        }

        private static bool Owned(MethodBase method)
        {
            var info = Harmony.GetPatchInfo(method);
            return info != null && info.Owners.Contains(HarmonyId);
        }

        private static void BeforeBind() { searchedMarker = null; }

        // Searching covers every track on the map, so keep DV People's answer.
        private static void AfterSearch(object __instance, RailTrack __result)
        {
            searchedMarker = __instance;
            searchedTrack = __result;
        }

        private static void AfterBind(object __instance)
        {
            try
            {
                string saved = (string)savedName.GetValue(__instance);
                if (string.IsNullOrEmpty(saved)) return;
                object type = kind.GetValue(__instance);
                if (!type.Equals(waiting) && !type.Equals(gettingOff)) return;
                var point = (GameObject)root.GetValue(__instance, null);
                if (!point) return;

                Vector3 position = point.transform.position;
                var bound = (RailTrack)boundTrack.GetValue(__instance);
                if (IsNear(bound, position)) return;
                // DV People skips its search when it has a cached track, which
                // can be the wrong one.
                var beside = ReferenceEquals(searchedMarker, __instance)
                    ? searchedTrack : (RailTrack)search.Invoke(__instance, null);
                // The search for a getting-off point has no distance limit.
                if (!IsNear(beside, position)) return;

                boundTrack.SetValue(__instance, beside);
                corrected++;
                if (LogEach && report != null)
                    report("'" + saved + "' is " + (bound ? "far away" : "missing") + "; using '" + beside.name + "'.");
            }
            catch (Exception ex)
            {
                if (reported || report == null) return;
                reported = true;
                report("Problem correcting a platform point; further reports suppressed: " + ex);
            }
            finally
            {
                searchedMarker = null;
                searchedTrack = null;
            }
        }

        private static bool IsNear(RailTrack track, Vector3 position)
        {
            // The game returns the squared distance.
            return track && RailTrack.GetClosestPoint(track, position, 0f).Item2 <= NearMetres * NearMetres;
        }
    }
}
