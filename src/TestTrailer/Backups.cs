using System;
using System.IO;
using System.Threading;
using MelonLoader;
using MelonLoader.Utils;

namespace TestTrailer
{
    // The game's saves copied as they are, once each game start, before any world loads (spec 13: «самое важное – сейвы
    // не сломать»): every save folder the game uses that exists, into UserData/TestTrailer/Backups/<date time>/, one
    // subfolder each. The mod never writes the game's save; this is a copy only – the sources are only read, never written,
    // moved or deleted. The last 5 copies are kept, and the oldest one at least 7 days older than the newest (other older ones of
    // ours deleted); no new copy when the saves are as in the newest one; a folder over 500 MB, or one whose copy
    // fails, is skipped and logged. It runs on a thread of its own with System.IO only (no Unity call), so nothing in the
    // game waits on it, and it never throws. The copying itself is Unity-free: Pure/BackupCopier.cs.
    internal static class Backups
    {
        public const int Keep = BackupCopier.Keep;

        public static string Root => Path.Combine(MelonEnvironment.UserDataDirectory, "TestTrailer", "Backups");

        public static void Start()
        {
            try
            {
                var thread = new Thread(Run) { IsBackground = true, Name = "TestTrailer backups", Priority = ThreadPriority.BelowNormal };
                thread.Start();
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: backups: not started ({e.GetType().Name}: {e.Message}); nothing copied");
            }
        }

        private static void Run()
        {
            try
            {
                MelonLogger.Msg("Test Trailer: " + new BackupCopier(Root, BackupCopier.GameSources).Make());
            }
            catch (Exception e)
            {
                MelonLogger.Warning($"Test Trailer: backups: failed ({e.GetType().Name}: {e.Message}); the game's saves untouched");
            }
        }
    }
}
