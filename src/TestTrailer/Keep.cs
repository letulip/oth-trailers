using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine.SceneManagement;
using N3 = System.Numerics.Vector3;

namespace TestTrailer
{
    // UserData/TestTrailer/Parked.cfg (Pure/ParkedFile.cs: read once, written whole, .1 … .5 kept, an unreadable file
    // set aside): the mod's folder and log, and a guest's game refused – the host keeps the session's trailers
    internal static class Store
    {
        private static ParkedFile _file;

        private static ParkedFile Kept => _file ??= new ParkedFile(Folder, m => MelonLogger.Msg(m), w => MelonLogger.Warning(w));

        public static string Folder => Path.Combine(MelonEnvironment.UserDataDirectory, "TestTrailer");
        public static string FilePath => Path.Combine(Folder, "Parked.cfg");

        public static List<Record> All => Kept.All;

        public static Record Of(string profile, string owner) => Kept.Of(profile, owner);

        // A profile's trailer for one player (this game's own: owner "") kept, or (null) taken out; written when it changed
        public static void Put(string profile, string owner, Record record, string why, bool rotate = true)
        {
            // No profile name read: nothing kept, never under a made-up name; a guest's game keeps nothing
            if (profile == null)
                return;
            try
            {
                var runner = Probe.Runner();
                if (runner != null && runner.IsClient && !runner.IsServer)
                {
                    Once.Warn("guest keeps none", "kept: nothing written – this game is a guest (the host keeps the session's trailers)");
                    return;
                }
            }
            catch (Exception)
            {
                // the session unread: as alone
            }
            Kept.Put(profile, owner, record, why, rotate);
        }
    }

    // Which world this is: the game's profile name and the map's scene name
    internal static class World
    {
        // The profile's name, which our mods keep their own files under: Profile.Name before the beta of 17 November
        // 2026; after it the name the profile had before its save moved (Profile.LegacyName), or a new profile's own
        // (ProfileSave.Header.Name) – read by reflection, as their members differ between the game's builds (RealFuel's
        // GameCompat.ProfileName)
        public static string Profile()
        {
            try
            {
                var save = OverlandSaver.CurrentProfileSave;
                if (save == null)
                    return null;
                string name = Text(Value(save, "Profile"), "Name");
                if (string.IsNullOrEmpty(name))
                    name = Text(Value(save, "Profile"), "LegacyName");
                if (string.IsNullOrEmpty(name))
                    name = Text(Value(save, "Header"), "Name");
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static object Value(object target, string property) =>
            target?.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(target);

        private static string Text(object target, string property) => Value(target, property) as string;

        // The map: the game's own current game scene (SceneLoader.CurrentScene), else Unity's active scene
        // The area: the game's own area name (AnalyticsManager.GetCurrentAreaName – spec 22: SceneLoader.CurrentScene is
        // 'FusionLevelLoader' in every area), else the game's current scene, else Unity's active scene
        public const string LoaderScene = AreaNames.LoaderScene;

        public static string Map(out string how)
        {
            string area = null, loader = null, active = null;
            try
            {
                area = AnalyticsManager.GetCurrentAreaName();
            }
            catch (Exception)
            {
                // unread: the scenes
            }
            try
            {
                loader = SceneLoader.CurrentScene.name;
            }
            catch (Exception)
            {
                // unread: the active scene
            }
            try
            {
                active = SceneManager.GetActiveScene().name;
            }
            catch (Exception)
            {
                // unread
            }
            how = $"area '{area ?? "unread"}' (AnalyticsManager.GetCurrentAreaName), SceneLoader.CurrentScene '{loader ?? "unread"}', active scene '{active ?? "unread"}'";
            // placeholders (empty, Unknown, None, a loader, a menu) are never a name
            return AreaNames.Choose(area, loader, active);
        }

        public static bool Placeholder(string name) => AreaNames.Placeholder(name);
    }
}
