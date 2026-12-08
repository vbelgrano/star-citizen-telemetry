using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SCTelemetry.Telemetry.Parsing;
using SCTelemetry.Telemetry.State;

namespace SCTelemetry.Telemetry.History
{
    /// <summary>Resumen de una sesión de juego (un Game.log).</summary>
    public sealed class SessionSummary
    {
        public string FilePath { get; set; }
        /// <summary>Canal del juego: LIVE, PTU...</summary>
        public string Channel => Sources.GameLogLocator.ChannelOf(FilePath ?? "");
        public long FileSize { get; set; }
        public DateTime FileWriteUtc { get; set; }

        public DateTime StartUtc { get; set; }
        public DateTime EndUtc { get; set; }
        public TimeSpan Duration => EndUtc > StartUtc ? EndUtc - StartUtc : TimeSpan.Zero;
        public string Build { get; set; }

        public bool EnteredUniverse { get; set; }
        public int UniverseJoins { get; set; }
        public bool ArenaCommander { get; set; }
        public int QuantumJumps { get; set; }
        public int MissionsAccepted { get; set; }
        public int MissionsCompleted { get; set; }
        public int MissionsFailed { get; set; }
        public double Spent { get; set; }
        public double Earned { get; set; }
        /// <summary>Premios de misión (aviso "Awarded N aUEC"), aparte del comercio.</summary>
        public double Awards { get; set; }
        public int Purchases { get; set; }
        public int Destructions { get; set; }
        public int OwnVehiclesLost { get; set; }
        public int Deaths { get; set; }
        public List<string> Vehicles { get; set; } = new List<string>();
        public List<string> Locations { get; set; } = new List<string>();

        /// <summary>Compras de vehículos y equipo de nave (incluidas en <see cref="Spent"/>), con su hora.</summary>
        public List<(DateTime TimeUtc, double Amount)> Investments { get; set; } = new List<(DateTime, double)>();
        public double Invested => Investments.Sum(x => x.Amount);

        // Saldo real visto por la app (ver WalletLedger); vacío si no estaba abierta
        public DateTime WalletFromUtc { get; set; }
        public DateTime WalletToUtc { get; set; }
        public long WalletStart { get; set; }
        public long WalletEnd { get; set; }
        public double RealHours => WalletToUtc > WalletFromUtc ? (WalletToUtc - WalletFromUtc).TotalHours : 0;
        public bool HasRealBalance => RealHours > 0.05;
        public long RealChange => HasRealBalance ? WalletEnd - WalletStart : 0;

        public double Balance => Earned - Spent;
        /// <summary>Balance registrado en el log: comercio + premios − gasto corriente (sin naves ni equipo).</summary>
        public double Net => Earned + Awards - (Spent - Invested);
        /// <summary>
        /// Lo ganado sin contar inversiones: con saldo real, su variación más lo invertido en ese intervalo; si no, <see cref="Net"/>.
        /// </summary>
        public double Result => HasRealBalance
            ? RealChange + Investments.Where(x => x.TimeUtc >= WalletFromUtc && x.TimeUtc <= WalletToUtc).Sum(x => x.Amount)
            : Net;
        public double ResultHours => HasRealBalance ? RealHours : Duration.TotalHours;
        public override string ToString() =>
            $"{StartUtc:yyyy-MM-dd HH:mm} [{Channel}] {Duration:hh\\:mm} saltos={QuantumJumps} misiones={MissionsCompleted}/{MissionsAccepted} " +
            $"gasto={Spent:N0} ingreso={Earned:N0} naves=[{string.Join(", ", Vehicles)}]";
    }

    /// <summary>Genera el <see cref="SessionSummary"/> de un log con el mismo parser y GameState que la app.</summary>
    public static class SessionSummarizer
    {
        public static SessionSummary FromFile(string path, TelemetryParser parser = null)
        {
            var fi = new FileInfo(path);
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
            {
                var s = FromLines(ReadLines(reader), parser);
                s.FilePath = path;
                s.FileSize = fi.Length;
                s.FileWriteUtc = fi.LastWriteTimeUtc;
                return s;
            }
        }

        private static IEnumerable<string> ReadLines(StreamReader r)
        {
            string line;
            while ((line = r.ReadLine()) != null) yield return line;
        }

        public static SessionSummary FromLines(IEnumerable<string> lines, TelemetryParser parser = null)
        {
            parser ??= TelemetryParser.CreateDefault();
            var state = new GameState();
            var summary = new SessionSummary();
            var vehicles = new List<string>();
            var locations = new List<string>();
            var events = new List<TelemetryEvent>(4);
            var accepted = new HashSet<string>();
            DateTime first = default, last = default;

            void Note(List<string> list, string item)
            {
                if (!string.IsNullOrEmpty(item) && !list.Contains(item)) list.Add(item);
            }

            foreach (var raw in lines)
            {
                events.Clear();
                parser.ParseLine(raw, events);

                // Primera y última marca de tiempo de la sesión (de cualquier línea con timestamp).
                if (raw.Length > 25 && raw[0] == '<' && LogLine.TryParse(raw, out var ll))
                {
                    if (first == default) first = ll.Timestamp;
                    last = ll.Timestamp;
                    if (summary.Build == null && ll.Message.StartsWith("BackupNameAttachment=", StringComparison.Ordinal))
                    {
                        int b = ll.Message.IndexOf("Build(", StringComparison.Ordinal);
                        int e = b < 0 ? -1 : ll.Message.IndexOf(')', b);
                        if (e > b) summary.Build = ll.Message.Substring(b + 6, e - b - 6);
                    }
                }

                foreach (var ev in events)
                {
                    // Una sesión = un fichero: el SessionStarted inicial no debe borrar nada.
                    if (ev is SessionStartedEvent && state.SessionStartedUtc != null) continue;
                    state.Apply(ev);

                    switch (ev)
                    {
                        case JoinPuEvent _:
                            summary.UniverseJoins++;
                            summary.EnteredUniverse = true;
                            break;
                        case ServerConnectedEvent c when c.GameRules != null && c.GameRules.StartsWith("EA_", StringComparison.Ordinal):
                            summary.ArenaCommander = true;
                            break;
                        case QuantumArrivedEvent _:
                            summary.QuantumJumps++;
                            break;
                        case VehicleControlReleasedEvent r:
                            Note(vehicles, GameState.Pretty(r.Vehicle));
                            break;
                        case QuantumTargetSelectedEvent q:
                            Note(vehicles, GameState.Pretty(q.Vehicle));
                            break;
                        case LocationReportedEvent l:
                            Note(locations, DisplayNames.Location(l.Location));
                            break;
                        case ShopPurchaseRequestedEvent _:
                            summary.Purchases++;
                            break;
                        case HudNotificationEvent n:
                            // El aviso de "contrato aceptado" se repite para la misma misión: contar misiones distintas.
                            if (NotificationClassifier.Classify(n.Title, out _) == NotificationKind.ContractAccepted)
                                accepted.Add(n.MissionId?.ToString() ?? "name:" + n.Body);
                            break;
                        case VehicleDestroyedEvent vd:
                            summary.Destructions++;
                            if (state.PlayerGeid != 0 && vd.LevelTo >= 2 &&
                                (vd.OwnerId == state.PlayerGeid || vd.DriverId == state.PlayerGeid))
                                summary.OwnVehiclesLost++;
                            break;
                    }
                }
            }

            summary.StartUtc = state.SessionStartedUtc ?? first;
            summary.EndUtc = last;
            summary.MissionsCompleted = state.CompletedMissions;
            summary.MissionsFailed = state.FailedMissions;
            summary.Spent = state.Spent;
            summary.Earned = state.Earned;
            summary.Awards = state.AwardsEarned;
            summary.Investments = state.Investments.Where(x => !x.Failed).Select(x => (x.TimeUtc, -x.Amount)).ToList();
            summary.MissionsAccepted = accepted.Count;
            summary.Deaths = state.Deaths;
            summary.Vehicles = vehicles;
            summary.Locations = locations;
            return summary;
        }
    }
}
