using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    // Historical task logs are immutable evidence. New diagnostics are explicitly opt-in.
    internal static class TestEvidence
    {
        internal static bool Enabled => Environment.GetEnvironmentVariable("DIMENSION_TEST_EVIDENCE") == "1";

        private static string OutputPath(string name)
        {
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/TestEvidence",
                TestContext.CurrentContext.Test.ClassName ?? "Manual"));
            Directory.CreateDirectory(directory);
            var filename = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return Path.Combine(directory, filename);
        }

        internal static void WriteJson(string name, object value)
        {
            if (Enabled) File.WriteAllText(OutputPath(name), JsonUtility.ToJson(value, true));
        }
        internal static void WriteText(string name, string value)
        {
            if (Enabled) File.WriteAllText(OutputPath(name), value);
        }
        internal static void WriteLines(string name, IEnumerable<string> lines)
        {
            if (Enabled) File.WriteAllLines(OutputPath(name), lines);
        }
    }
}
