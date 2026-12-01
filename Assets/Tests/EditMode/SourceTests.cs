using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using SCTelemetry.Simulation;
using SCTelemetry.Telemetry;
using SCTelemetry.Telemetry.Sources;

namespace SCTelemetry.Tests
{
    public class SourceTests
    {
        private string _dir;

        private const string Header1 = "<2026-11-28T18:49:19.251Z> BackupNameAttachment=\" Build(1) 28 Nov 26 (19 49 10)\"  -- used by backup system";
        private const string Header2 = "<2026-11-29T10:00:00.000Z> BackupNameAttachment=\" Build(1) 29 Nov 26 (10 00 00)\"  -- used by backup system";
        private const string Started = "<2026-11-28T18:49:19.251Z> Log started on Sat Nov 28 18:49:19 2026";
        private const string Arrived = "<2026-11-28T19:00:00.000Z> [Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation][CL][1] | NOT AUTH | RSI_Galaxy_1[1]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived at final destination [Team_CGP4][QuantumTravel]";
        private const string Spawned = "<2026-11-28T19:00:05.000Z> [CSessionManager::OnClientSpawned] Spawned!";

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "SCTelemetryTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch { /* ignorar */ }
        }

        private static void WaitUntil(Func<bool> condition, int timeoutMs = 5000)
        {
            var sw = Stopwatch.StartNew();
            while (!condition())
            {
                if (sw.ElapsedMilliseconds > timeoutMs)
                    Assert.Fail("Tiempo de espera agotado");
                Thread.Sleep(20);
            }
        }

        private static void Append(string path, string text)
        {
            using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                fs.Write(bytes, 0, bytes.Length);
            }
        }

        private static List<TelemetryEvent> DrainAll(TelemetryPipeline p)
        {
            var list = new List<TelemetryEvent>();
            while (p.TryDequeue(out var e)) list.Add(e);
            return list;
        }

        [Test]
        public void Tailer_ReadsExistingThenNewLines_AndHandlesPartialLines()
        {
            string log = Path.Combine(_dir, "Game.log");
            File.WriteAllText(log, Header1 + "\r\n" + Started + "\r\n");

            var lines = new ConcurrentQueue<string>();
            int resets = 0;
            using (var t = new LogTailer(log) { PollIntervalMs = 20 })
            {
                t.LineRead += lines.Enqueue;
                t.SourceReset += _ => Interlocked.Increment(ref resets);
                t.Start();

                WaitUntil(() => lines.Count == 2);
                Assert.AreEqual(1, resets);

                // Línea escrita en dos trozos: no debe emitirse hasta tener el '\n'.
                Append(log, Arrived.Substring(0, 40));
                Thread.Sleep(150);
                Assert.AreEqual(2, lines.Count);
                Append(log, Arrived.Substring(40) + "\r\n");
                WaitUntil(() => lines.Count == 3);

                Assert.AreEqual(Arrived, lines.Last());
                Assert.IsFalse(lines.Any(l => l.Contains("\r")));
            }
        }

        [Test]
        public void Tailer_StartAtEnd_SkipsExistingContent()
        {
            string log = Path.Combine(_dir, "Game.log");
            File.WriteAllText(log, Header1 + "\n" + Started + "\n");

            var lines = new ConcurrentQueue<string>();
            using (var t = new LogTailer(log) { PollIntervalMs = 20, StartAtEnd = true })
            {
                t.LineRead += lines.Enqueue;
                bool idle = false;
                t.Idle += () => idle = true;
                t.Start();
                WaitUntil(() => idle);
                Assert.AreEqual(0, lines.Count);

                Append(log, Spawned + "\n");
                WaitUntil(() => lines.Count == 1);
                Assert.AreEqual(Spawned, lines.Single());
            }
        }

        [Test]
        public void Tailer_DetectsGameRelaunch()
        {
            string log = Path.Combine(_dir, "Game.log");
            File.WriteAllText(log, Header1 + "\n" + Started + "\n" + Arrived + "\n" + Spawned + "\n");

            var lines = new ConcurrentQueue<string>();
            int resets = 0;
            using (var t = new LogTailer(log) { PollIntervalMs = 20 })
            {
                t.LineRead += lines.Enqueue;
                t.SourceReset += _ => Interlocked.Increment(ref resets);
                t.Start();
                WaitUntil(() => lines.Count == 4);

                // Simula el relanzamiento: el fichero se mueve y se crea uno nuevo, más corto y con otra cabecera.
                File.Move(log, Path.Combine(_dir, "backup.log"));
                File.WriteAllText(log, Header2 + "\n");
                WaitUntil(() => resets == 2);
                WaitUntil(() => lines.Count == 5);
                Assert.AreEqual(Header2, lines.Last());
            }
        }

        [Test]
        public void Tailer_DetectsRelaunch_EvenIfNewFileIsLonger()
        {
            string log = Path.Combine(_dir, "Game.log");
            File.WriteAllText(log, Header1 + "\n");

            int resets = 0;
            var lines = new ConcurrentQueue<string>();
            using (var t = new LogTailer(log) { PollIntervalMs = 50 })
            {
                t.LineRead += lines.Enqueue;
                t.SourceReset += _ => Interlocked.Increment(ref resets);
                t.Start();
                WaitUntil(() => lines.Count == 1);

                File.WriteAllText(log, Header2 + "\n" + Started + "\n" + Arrived + "\n");
                WaitUntil(() => resets == 2);
                WaitUntil(() => lines.Count == 4);
            }
        }

        [Test]
        public void Tailer_WaitsForMissingFile()
        {
            string log = Path.Combine(_dir, "Game.log");
            var lines = new ConcurrentQueue<string>();
            using (var t = new LogTailer(log) { PollIntervalMs = 20 })
            {
                t.LineRead += lines.Enqueue;
                t.Start();
                Thread.Sleep(100);
                Assert.IsTrue(t.IsRunning);
                File.WriteAllText(log, Header1 + "\n" + Started + "\n");
                WaitUntil(() => lines.Count == 2);
            }
        }

        [Test]
        public void Pipeline_MarksInitialContentAsCatchUp_AndNewLinesAsLive()
        {
            string log = Path.Combine(_dir, "Game.log");
            File.WriteAllText(log, Header1 + "\n" + Started + "\n" + Arrived + "\n");

            using (var p = new TelemetryPipeline(new LogTailer(log) { PollIntervalMs = 20 }))
            {
                bool caughtUp = false;
                p.CaughtUp += () => caughtUp = true;
                p.Start();
                WaitUntil(() => caughtUp);

                var initial = DrainAll(p);
                Assert.IsInstanceOf<LogResetEvent>(initial[0]);
                Assert.IsInstanceOf<SessionStartedEvent>(initial[1]);
                Assert.IsInstanceOf<QuantumArrivedEvent>(initial[2]);
                Assert.IsTrue(initial.All(e => e.IsCatchUp));

                Append(log, Spawned + "\n");
                WaitUntil(() => p.PendingEvents > 0);
                var live = DrainAll(p);
                Assert.AreEqual(1, live.Count);
                Assert.IsInstanceOf<PlayerSpawnedEvent>(live[0]);
                Assert.IsFalse(live[0].IsCatchUp);
            }
        }

        [Test]
        public void Pipeline_DrainPublishesToBus()
        {
            string log = Path.Combine(_dir, "Game.log");
            File.WriteAllText(log, Header1 + "\n" + Started + "\n" + Arrived + "\n" + Arrived + "\n");

            var bus = new EventBus();
            int arrived = 0, any = 0;
            var sub = bus.Subscribe<QuantumArrivedEvent>(_ => arrived++);
            bus.AnyEvent += _ => any++;

            using (var p = new TelemetryPipeline(new LogTailer(log) { PollIntervalMs = 20 }))
            {
                bool caughtUp = false;
                p.CaughtUp += () => caughtUp = true;
                p.Start();
                WaitUntil(() => caughtUp);

                Assert.AreEqual(2, p.Drain(bus, 2)); // respeta el máximo
                p.Drain(bus);
            }

            Assert.AreEqual(2, arrived);
            Assert.AreEqual(4, any); // reset + started + 2 arrived

            sub.Dispose();
            bus.Publish(new QuantumArrivedEvent());
            Assert.AreEqual(2, arrived);
        }

        [Test]
        public void Bus_HandlerExceptionDoesNotStopOthers()
        {
            var bus = new EventBus();
            int ok = 0, failures = 0;
            bus.Subscribe<PlayerSpawnedEvent>(_ => throw new Exception("boom"));
            bus.Subscribe<PlayerSpawnedEvent>(_ => ok++);
            bus.HandlerFailed += (e, ex) => failures++;
            bus.Publish(new PlayerSpawnedEvent());
            Assert.AreEqual(1, ok);
            Assert.AreEqual(1, failures);
        }

        [Test]
        public void Replay_EmitsAllLinesInOrder_WithCompressedGaps()
        {
            string a = Path.Combine(_dir, "a.log");
            string b = Path.Combine(_dir, "b.log");
            File.WriteAllText(a, Started + "\n" + Arrived + "\n"); // ~10 min de diferencia
            File.WriteAllText(b, Header2 + "\n" + Spawned + "\n");

            var lines = new ConcurrentQueue<string>();
            var resets = new ConcurrentQueue<string>();
            bool idle = false;
            using (var r = new LogReplaySource(a, b) { Speed = 100, MaxGapSeconds = 5 })
            {
                r.LineRead += lines.Enqueue;
                r.SourceReset += resets.Enqueue;
                r.Idle += () => idle = true;

                var sw = Stopwatch.StartNew();
                r.Start();
                WaitUntil(() => idle);
                // Gap de 10 min recortado a 5 s y acelerado x100 => ~50 ms, no 6 s.
                Assert.Less(sw.ElapsedMilliseconds, 2000);
            }

            CollectionAssert.AreEqual(new[] { Started, Arrived, Header2, Spawned }, lines.ToArray());
            CollectionAssert.AreEqual(new[] { a, b }, resets.ToArray());
        }

        [Test]
        public void Locator_PicksMostRecentGameNLog()
        {
            string live = Path.Combine(_dir, "LIVE");
            Directory.CreateDirectory(live);
            string main = Path.Combine(live, "Game.log");
            string second = Path.Combine(live, "Game(1).log");
            File.WriteAllText(main, "x");
            File.WriteAllText(second, "x");
            File.WriteAllText(Path.Combine(live, "GameOther.log"), "x"); // no es un log del juego
            var old = DateTime.UtcNow.AddHours(-2);
            File.SetCreationTimeUtc(main, old);
            File.SetLastWriteTimeUtc(main, old);

            Assert.AreEqual(second, GameLogLocator.Resolve(live));
            Assert.AreEqual(second, GameLogLocator.Resolve(_dir));

            File.SetLastWriteTimeUtc(main, DateTime.UtcNow.AddMinutes(1));
            Assert.AreEqual(main, GameLogLocator.Resolve(live));

            Assert.IsTrue(GameLogLocator.IsGameLogName("Game(12).log"));
            Assert.IsFalse(GameLogLocator.IsGameLogName("Game(x).log"));
            Assert.IsFalse(GameLogLocator.IsGameLogName("GameOther.log"));
        }

        [Test]
        public void Tailer_SwitchesToNewFileFromResolver()
        {
            string a = Path.Combine(_dir, "Game.log");
            string b = Path.Combine(_dir, "Game(1).log");
            File.WriteAllText(a, Header1 + "\n" + Started + "\n");

            string target = a;
            var lines = new ConcurrentQueue<string>();
            var resets = new ConcurrentQueue<string>();
            using (var t = new LogTailer(a) { PollIntervalMs = 20, ResolveIntervalMs = 50, PathResolver = () => Volatile.Read(ref target) })
            {
                t.LineRead += lines.Enqueue;
                t.SourceReset += resets.Enqueue;
                t.Start();
                WaitUntil(() => lines.Count == 2);

                File.WriteAllText(b, Header2 + "\n" + Spawned + "\n");
                Volatile.Write(ref target, b);
                WaitUntil(() => lines.Count == 4);
                Assert.AreEqual(b, t.Path);
                CollectionAssert.AreEqual(new[] { a, b }, resets.ToArray());
                Assert.AreEqual(Spawned, lines.Last());
            }
        }

        [Test]
        public void Locator_ResolvesFileFolderAndRoot()
        {
            string live = Path.Combine(_dir, "LIVE");
            string ptu = Path.Combine(_dir, "PTU");
            Directory.CreateDirectory(live);
            Directory.CreateDirectory(ptu);
            string liveLog = Path.Combine(live, "Game.log");
            string ptuLog = Path.Combine(ptu, "Game.log");
            File.WriteAllText(liveLog, "x");
            File.WriteAllText(ptuLog, "x");
            File.SetLastWriteTimeUtc(liveLog, DateTime.UtcNow.AddHours(-1));
            File.SetCreationTimeUtc(liveLog, DateTime.UtcNow.AddHours(-1));

            Assert.AreEqual(liveLog, GameLogLocator.Resolve(liveLog));
            Assert.AreEqual(liveLog, GameLogLocator.Resolve(live));
            Assert.AreEqual(ptuLog, GameLogLocator.Resolve(_dir)); // el más reciente
            Assert.IsNull(GameLogLocator.Resolve(Path.Combine(_dir, "nope")));

            Directory.CreateDirectory(Path.Combine(live, "logbackups"));
            File.WriteAllText(Path.Combine(live, "logbackups", "Game Build(1) 1.log"), "x");
            Assert.AreEqual(1, GameLogLocator.FindBackupLogs(liveLog).Count);
        }

        [Test]
        public void CandidateInstallRoots_IncludeWineAndLutrisOnLinux()
        {
            var roots = GameLogLocator.CandidateInstallRoots("/home/piloto", windows: false);
            Assert.IsTrue(roots.Any(r => r.Replace('\\', '/') == "/home/piloto/Games/star-citizen/drive_c/Program Files/Roberts Space Industries/StarCitizen"));
            Assert.IsTrue(roots.Any(r => r.Replace('\\', '/').StartsWith("/home/piloto/.wine/drive_c")));
            var win = GameLogLocator.CandidateInstallRoots(null, windows: true);
            Assert.AreEqual(GameLogLocator.DefaultInstallRoot, win[0]);
            Assert.IsTrue(win.Contains(@"D:\Program Files\Roberts Space Industries\StarCitizen"));
        }

        [Test]
        public void Resolve_AcceptsInstallRootChannelFolderOrFile()
        {
            string root = Path.Combine(Path.GetTempPath(), "sct-gamefolder-" + Guid.NewGuid().ToString("N"));
            string live = Path.Combine(root, "LIVE");
            Directory.CreateDirectory(live);
            string log = Path.Combine(live, "Game.log");
            File.WriteAllText(log, "x");
            try
            {
                Assert.AreEqual(log, GameLogLocator.Resolve(root));
                Assert.AreEqual(log, GameLogLocator.Resolve(live));
                Assert.AreEqual(log, GameLogLocator.Resolve("\"" + log + "\""));
                Assert.IsNull(GameLogLocator.Resolve(Path.Combine(root, "no-existe")));
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
