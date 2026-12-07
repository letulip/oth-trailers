using System;

namespace TestTrailer
{
    // Which names are an area's (spec 22), Unity-free so the tests check the choices (tests/TestTrailer.Tests): World.Map
    // picks the first real name, Trailers.AreaKnown decides when the area is known, Keeper adopts an old shared-name line.
    internal static class AreaNames
    {
        // SceneLoader.CurrentScene in every area; the one name 0.0.18 and before kept every trailer under
        public const string LoaderScene = "FusionLevelLoader";
        // How long the same name as the previous world's waits (a reload into it) and how long after the car comes the old
        // shared name is taken when no real name arrives
        public const double SameAfter = 15.0, LegacyAfter = 15.0;

        // The names that are never an area's: the game's loader, menu and setup scenes, its unknown answers, and the mod's
        // own "?" (an unread map) – matched whole, ignoring case; anything else is a name
        public static readonly string[] Placeholders = { "FusionLevelLoader", "MainMenu", "Bootstrap", "PersistentObjects", "Unknown", "None", "?" };

        public static bool Placeholder(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;
            string trimmed = name.Trim();
            foreach (var p in Placeholders)
                if (string.Equals(trimmed, p, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        // The game's area name, else its current scene, else Unity's active scene, else "?"
        public static string Choose(string area, string loader, string active) =>
            !Placeholder(area) ? area.Trim() : !Placeholder(loader) ? loader : !Placeholder(active) ? active : "?";

        public enum Verdict
        {
            Wait,
            Known,
            Legacy,
        }

        // Known: a real name, and – the same as the previous world's – only after 15 s with no portal (a reload into it);
        // else the old shared name 15 s after this player's car came; else wait
        public static Verdict Decide(string area, string previous, double waited, double sinceCar, bool portalWorld)
        {
            bool placeholder = Placeholder(area);
            bool same = previous != null && area == previous;
            if (!placeholder && (!same || (waited >= SameAfter && !portalWorld)))
                return Verdict.Known;
            if (sinceCar >= LegacyAfter)
                return Verdict.Legacy;
            return Verdict.Wait;
        }

        // In a world kept under the old shared name: a later real name takes over, unless after a portal it is still the
        // previous world's
        public static bool TakesOver(string area, string previous, bool portalWorld) =>
            !(Placeholder(area) || (area == previous && portalWorld));

        // A line kept under a placeholder (the loader scene's name) is adopted into a real area – when the ground there
        // confirms its place (Keeper.OldLineFits, not decided here)
        public static bool Adopts(string keptMap, string area) => Placeholder(keptMap) && !Placeholder(area);
    }
}
