using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SCTelemetry.Telemetry.History
{
    /// <summary>Totales de todas las sesiones.</summary>
    /// <summary>Uso y rentabilidad de una nave en todo el historial. Una sesión con varias naves reparte tiempo y balance a partes iguales.</summary>
    public sealed class ShipStat
    {
        public string Name { get; set; }
        public int Sessions { get; set; }
        public double Hours { get; set; }
        /// <summary>Suma de <see cref="SessionSummary.Result"/> repartida entre las naves, y las horas a las que corresponde.</summary>
        public double Net { get; set; }
        public double NetHours { get; set; }
        public double NetPerHour => NetHours > 0.05 ? Net / NetHours : 0;
    }

    public sealed class HistoryTotals
    {
        public int Sessions { get; set; }
        public int UniverseSessions { get; set; }
        public TimeSpan PlayTime { get; set; }
        public int QuantumJumps { get; set; }
        public int MissionsCompleted { get; set; }
        public double Spent { get; set; }
        public double Earned { get; set; }
        public double Awards { get; set; }
        /// <summary>Tiempo de las sesiones en el universo persistente: base de los aUEC por hora.</summary>
        public TimeSpan UniversePlayTime { get; set; }
        public double CommercePerHour => PerHour(Earned);
        public double AwardsPerHour => PerHour(Awards);
        /// <summary>Compras de vehículos y equipo de nave, incluidas en <see cref="Spent"/>.</summary>
        public double Invested { get; set; }
        public double OperatingSpent => Spent - Invested;
        /// <summary>Balance registrado en el log por hora (sin naves ni equipo; faltan muchos pagos de misiones).</summary>
        public double NetPerHour => PerHour(Earned + Awards - OperatingSpent);
        /// <summary>Variación del saldo real en las sesiones vistas por la app, y las horas que cubren.</summary>
        public double RealChange { get; set; }
        public double RealHours { get; set; }
        public double RealPerHour => RealHours > 0.05 ? RealChange / RealHours : 0;
        private double PerHour(double v) => UniversePlayTime.TotalHours > 0.05 ? v / UniversePlayTime.TotalHours : 0;
        /// <summary>Sesión del universo en la que más se ganó (<see cref="SessionSummary.Result"/>), si alguna ganó algo.</summary>
        public SessionSummary BestSession { get; set; }
        /// <summary>Naves del universo persistente por horas de uso (las 5 primeras).</summary>
        public IReadOnlyList<ShipStat> ShipStats { get; set; } = Array.Empty<ShipStat>();
        public int OwnVehiclesLost { get; set; }
        public IReadOnlyList<(string name, int sessions)> TopVehicles { get; set; } = Array.Empty<(string, int)>();
        public IReadOnlyList<(string name, int sessions)> TopLocations { get; set; } = Array.Empty<(string, int)>();
    }

    /// <summary>
    /// Historial de sesiones a partir de los Game.log guardados (logbackups). Analiza en segundo plano y guarda
    /// una caché binaria para no repetir el trabajo: solo se reanalizan los ficheros nuevos o modificados.
    /// </summary>
    public sealed class SessionHistory
    {
        private const int CacheVersion = 5; // 2: misiones abandonadas (<EndMission>); 3: ventas rechazadas ya no cuentan como ingreso; 4: premios de misión (Awards); 5: compras de naves y equipo

        private readonly string _cachePath;
        private readonly object _sync = new object();
        private Dictionary<string, SessionSummary> _cache = new Dictionary<string, SessionSummary>(StringComparer.OrdinalIgnoreCase);
        private List<SessionSummary> _sessions = new List<SessionSummary>();

        /// <summary>Sesiones de más reciente a más antigua.</summary>
        public IReadOnlyList<SessionSummary> Sessions { get { lock (_sync) { ApplyWallet(_sessions); return _sessions; } } }
        public bool IsLoading { get; private set; }
        /// <summary>Progreso del análisis (0–1).</summary>
        public float Progress { get; private set; }
        public string LastError { get; private set; }

        private readonly WalletLedger _wallet;

        public SessionHistory(string cachePath, WalletLedger wallet = null)
        {
            _cachePath = cachePath;
            _wallet = wallet;
        }

        // En la tablet no hay libro de saldos: se respetan los datos que llegan del PC
        private void ApplyWallet(List<SessionSummary> sessions)
        {
            if (_wallet == null) return;
            foreach (var s in sessions)
            {
                var w = _wallet.Find(s.StartUtc);
                if (w == null) continue;
                s.WalletFromUtc = w.FromUtc;
                s.WalletToUtc = w.ToUtc;
                s.WalletStart = w.Start;
                s.WalletEnd = w.End;
            }
        }

        /// <summary>Analiza los ficheros (los que no estén ya en caché) y actualiza <see cref="Sessions"/>.</summary>
        public Task RefreshAsync(IReadOnlyList<string> logFiles, CancellationToken ct = default) =>
            Task.Run(() => Refresh(logFiles, ct), ct);

        public void Refresh(IReadOnlyList<string> logFiles, CancellationToken ct = default)
        {
            IsLoading = true;
            Progress = 0;
            LastError = null;
            try
            {
                if (_cache.Count == 0) LoadCache();
                var result = new List<SessionSummary>(logFiles.Count);
                bool dirty = false;

                for (int i = 0; i < logFiles.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    string f = logFiles[i];
                    try
                    {
                        var fi = new FileInfo(f);
                        if (!fi.Exists) continue;
                        if (!_cache.TryGetValue(f, out var s) || s.FileSize != fi.Length || s.FileWriteUtc != fi.LastWriteTimeUtc)
                        {
                            s = SessionSummarizer.FromFile(f);
                            _cache[f] = s;
                            dirty = true;
                        }
                        if (s.StartUtc != default) result.Add(s);
                    }
                    catch (IOException ex) { LastError = $"{Path.GetFileName(f)}: {ex.Message}"; }
                    Progress = (i + 1f) / logFiles.Count;

                    // Se publican las sesiones ya analizadas y se guarda la caché a trozos: si se cierra a medias,
                    // la próxima vez no se repite todo
                    if ((i + 1) % 5 == 0 && i + 1 < logFiles.Count)
                    {
                        var partial = new List<SessionSummary>(result);
                        partial.Sort((a, b) => b.StartUtc.CompareTo(a.StartUtc));
                        lock (_sync) _sessions = partial;
                        if (dirty && (i + 1) % 20 == 0) SaveCache();
                    }
                }

                result.Sort((a, b) => b.StartUtc.CompareTo(a.StartUtc));
                lock (_sync) _sessions = result;
                if (dirty) SaveCache();
            }
            finally
            {
                IsLoading = false;
                Progress = 1;
            }
        }

        public HistoryTotals ComputeTotals()
        {
            var s = Sessions;
            return new HistoryTotals
            {
                Sessions = s.Count,
                UniverseSessions = s.Count(x => x.EnteredUniverse),
                PlayTime = TimeSpan.FromTicks(s.Sum(x => x.Duration.Ticks)),
                QuantumJumps = s.Sum(x => x.QuantumJumps),
                MissionsCompleted = s.Sum(x => x.MissionsCompleted),
                Spent = s.Sum(x => x.Spent),
                Earned = s.Sum(x => x.Earned),
                Awards = s.Sum(x => x.Awards),
                Invested = s.Sum(x => x.Invested),
                RealChange = s.Sum(x => (double)x.RealChange),
                RealHours = s.Where(x => x.HasRealBalance).Sum(x => x.RealHours),
                UniversePlayTime = TimeSpan.FromTicks(s.Where(x => x.EnteredUniverse).Sum(x => x.Duration.Ticks)),
                BestSession = s.Where(x => x.EnteredUniverse && x.Result > 0).OrderByDescending(x => x.Result).FirstOrDefault(),
                OwnVehiclesLost = s.Sum(x => x.OwnVehiclesLost),
                ShipStats = ShipStatsOf(s),
                TopVehicles = Top(s.SelectMany(x => x.Vehicles)),
                TopLocations = Top(s.SelectMany(x => x.Locations)),
            };
        }

        private static IReadOnlyList<ShipStat> ShipStatsOf(IReadOnlyList<SessionSummary> sessions)
        {
            var by = new Dictionary<string, ShipStat>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in sessions)
            {
                if (!x.EnteredUniverse || x.Vehicles.Count == 0) continue;
                double n = x.Vehicles.Count, hours = x.Duration.TotalHours / n, net = x.Result / n, netHours = x.ResultHours / n;
                foreach (var v in x.Vehicles.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!by.TryGetValue(v, out var st)) by[v] = st = new ShipStat { Name = v };
                    st.Sessions++; st.Hours += hours; st.Net += net; st.NetHours += netHours;
                }
            }
            return by.Values.OrderByDescending(v => v.Hours).ThenBy(v => v.Name).Take(5).ToArray();
        }

        private static IReadOnlyList<(string, int)> Top(IEnumerable<string> items) =>
            items.GroupBy(x => x).Select(g => (g.Key, g.Count())).OrderByDescending(t => t.Item2).ThenBy(t => t.Key).Take(5).ToArray();

        // ── Caché binaria ──

        private void LoadCache()
        {
            if (string.IsNullOrEmpty(_cachePath) || !File.Exists(_cachePath)) return;
            try
            {
                using (var br = new BinaryReader(File.OpenRead(_cachePath), Encoding.UTF8))
                {
                    if (br.ReadInt32() != CacheVersion) return;
                    int n = br.ReadInt32();
                    var d = new Dictionary<string, SessionSummary>(n, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < n; i++)
                    {
                        var s = ReadSummary(br);
                        ReadMoney(br, s);
                        d[s.FilePath] = s;
                    }
                    _cache = d;
                }
            }
            catch (Exception ex)
            {
                LastError = "Caché del historial ilegible, se regenera: " + ex.Message;
                _cache.Clear();
            }
        }

        private void SaveCache()
        {
            if (string.IsNullOrEmpty(_cachePath)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_cachePath));
                string tmp = _cachePath + ".tmp";
                using (var bw = new BinaryWriter(File.Create(tmp), Encoding.UTF8))
                {
                    bw.Write(CacheVersion);
                    bw.Write(_cache.Count);
                    foreach (var s in _cache.Values) { WriteSummary(bw, s); WriteMoney(bw, s); }
                }
                if (File.Exists(_cachePath)) File.Delete(_cachePath);
                File.Move(tmp, _cachePath);
            }
            catch (Exception ex)
            {
                LastError = "No se pudo guardar la caché del historial: " + ex.Message;
            }
        }

        /// <summary>Sustituye la lista de sesiones (p. ej. con las recibidas del PC en la tablet).</summary>
        public void SetSessions(IEnumerable<SessionSummary> sessions)
        {
            var list = sessions?.OrderByDescending(x => x.StartUtc).ToList() ?? new List<SessionSummary>();
            lock (_sync) _sessions = list;
            Progress = 1;
            IsLoading = false;
        }

        /// <summary>Marca una carga externa en curso (p. ej. pidiendo el historial al PC desde la tablet).</summary>
        public void BeginExternalLoad(string error = null)
        {
            IsLoading = error == null;
            Progress = 0;
            LastError = error;
        }

        public static void WriteSummary(BinaryWriter bw, SessionSummary s)
        {
            bw.Write(s.FilePath ?? "");
            bw.Write(s.FileSize);
            bw.Write(s.FileWriteUtc.ToBinary());
            bw.Write(s.StartUtc.ToBinary());
            bw.Write(s.EndUtc.ToBinary());
            bw.Write(s.Build ?? "");
            bw.Write(s.EnteredUniverse);
            bw.Write(s.UniverseJoins);
            bw.Write(s.ArenaCommander);
            bw.Write(s.QuantumJumps);
            bw.Write(s.MissionsAccepted);
            bw.Write(s.MissionsCompleted);
            bw.Write(s.MissionsFailed);
            bw.Write(s.Spent);
            bw.Write(s.Earned);
            bw.Write(s.Purchases);
            bw.Write(s.Destructions);
            bw.Write(s.OwnVehiclesLost);
            bw.Write(s.Deaths);
            bw.Write(s.Awards);
            WriteList(bw, s.Vehicles);
            WriteList(bw, s.Locations);
        }

        public static SessionSummary ReadSummary(BinaryReader br) => new SessionSummary
        {
            FilePath = br.ReadString(),
            FileSize = br.ReadInt64(),
            FileWriteUtc = DateTime.FromBinary(br.ReadInt64()),
            StartUtc = DateTime.FromBinary(br.ReadInt64()),
            EndUtc = DateTime.FromBinary(br.ReadInt64()),
            Build = br.ReadString(),
            EnteredUniverse = br.ReadBoolean(),
            UniverseJoins = br.ReadInt32(),
            ArenaCommander = br.ReadBoolean(),
            QuantumJumps = br.ReadInt32(),
            MissionsAccepted = br.ReadInt32(),
            MissionsCompleted = br.ReadInt32(),
            MissionsFailed = br.ReadInt32(),
            Spent = br.ReadDouble(),
            Earned = br.ReadDouble(),
            Purchases = br.ReadInt32(),
            Destructions = br.ReadInt32(),
            OwnVehiclesLost = br.ReadInt32(),
            Deaths = br.ReadInt32(),
            Awards = br.ReadDouble(),
            Vehicles = ReadList(br),
            Locations = ReadList(br),
        };

        /// <summary>
        /// Inversiones y saldo real. Van aparte de <see cref="WriteSummary"/> para que una tablet con una versión
        /// anterior siga entendiendo el historial (el relé los envía detrás de todas las sesiones).
        /// </summary>
        public static void WriteMoney(BinaryWriter bw, SessionSummary s)
        {
            bw.Write(s.Investments.Count);
            foreach (var (time, amount) in s.Investments) { bw.Write(time.ToBinary()); bw.Write(amount); }
            bw.Write(s.WalletFromUtc.ToBinary());
            bw.Write(s.WalletToUtc.ToBinary());
            bw.Write(s.WalletStart);
            bw.Write(s.WalletEnd);
        }

        public static void ReadMoney(BinaryReader br, SessionSummary s)
        {
            int n = br.ReadInt32();
            var l = new List<(DateTime, double)>(n);
            for (int i = 0; i < n; i++) l.Add((DateTime.FromBinary(br.ReadInt64()), br.ReadDouble()));
            s.Investments = l;
            s.WalletFromUtc = DateTime.FromBinary(br.ReadInt64());
            s.WalletToUtc = DateTime.FromBinary(br.ReadInt64());
            s.WalletStart = br.ReadInt64();
            s.WalletEnd = br.ReadInt64();
        }

        private static List<string> ReadList(BinaryReader br)
        {
            int n = br.ReadInt32();
            var l = new List<string>(n);
            for (int i = 0; i < n; i++) l.Add(br.ReadString());
            return l;
        }

        private static void WriteList(BinaryWriter bw, List<string> l)
        {
            bw.Write(l?.Count ?? 0);
            if (l != null) foreach (var x in l) bw.Write(x ?? "");
        }
    }
}
