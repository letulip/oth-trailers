using System;
using System.Collections.Generic;
using System.IO;

namespace TestTrailer.Tests
{
    // A folder of its own under the system's temporary folder, deleted after the test: nothing outside it is touched
    internal sealed class Temp : IDisposable
    {
        public readonly string Path;

        public Temp()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TestTrailer.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Sub(string name)
        {
            string full = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(full);
            return full;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch (Exception)
            {
                // left in the temporary folder
            }
        }
    }

    // What the code under test logs, kept for the asserts
    internal sealed class Log
    {
        public readonly List<string> Messages = new(), Warnings = new();

        public void Msg(string s) => Messages.Add(s);

        public void Warn(string s) => Warnings.Add(s);
    }

    // A clock the test moves
    internal sealed class Clock
    {
        public DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

        public DateTime Get() => Now;
    }
}
