using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.Sources;

namespace SCTelemetry.Tests
{
    /// <summary>
    /// Pasa el parser por todos los logs reales de la instalación local (si existe).
    /// Comprueba que nada lanza excepciones y que cada tipo de evento importante aparece.
    /// Se ignora automáticamente en máquinas sin Star Citizen.
    /// </summary>
    public class RealLogsTests
    {
        private static IReadOnlyList<string> FindLogs()
        {
            string gameLog = GameLogLocator.Resolve(null);
            if (gameLog == null) return Array.Empty<string>();
            var files = GameLogLocator.FindBackupLogs(gameLog).ToList();
            files.Add(gameLog);
            return files;
        }

        [Test]
        public void ParsesAllLocalLogsWithoutErrors()
        {
            var files = FindLogs();
            if (files.Count == 0)
                Assert.Ignore("No hay instalación de Star Citizen en la ruta por defecto.");

            var counts = new Dictionary<string, int>();
            var errors = new List<string>();
            long lines = 0;

            foreach (var file in files)
            {
                var parser = TelemetryParser.CreateDefault();
                parser.RuleFailed += (rule, raw, ex) => errors.Add($"{rule.Id}: {ex.Message} <- {raw}");
                var output = new List<TelemetryEvent>();

                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs))
                {
                    string raw;
                    while ((raw = reader.ReadLine()) != null)
                        parser.ParseLine(raw, output);
                }
                parser.Flush(output);
                lines += parser.LinesSeen;

                foreach (var e in output)
                {
                    string key = e.GetType().Name;
                    counts.TryGetValue(key, out var c);
                    counts[key] = c + 1;
                    Assert.AreNotEqual(default(DateTime), e.Timestamp, $"Evento sin timestamp: {e.RawLine}");
                }
            }

            TestContext.WriteLine($"{files.Count} ficheros, {lines:N0} líneas");
            foreach (var kv in counts.OrderByDescending(kv => kv.Value))
                TestContext.WriteLine($"  {kv.Key,-32} {kv.Value,8:N0}");

            Assert.IsEmpty(errors, string.Join("\n", errors.Take(20)));
            Assert.Greater(counts.Count, 0, "No se ha reconocido ningún evento.");
            Assert.IsTrue(counts.ContainsKey(nameof(SessionStartedEvent)), "Falta SessionStartedEvent");
        }
    }
}
