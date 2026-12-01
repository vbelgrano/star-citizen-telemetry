using System;
using System.Collections.Generic;

namespace SCTelemetry.Telemetry.Live
{
    /// <summary>Serie temporal circular de tamaño fijo (muestras de un valor).</summary>
    public sealed class TrendSeries
    {
        private readonly DateTime[] _t;
        private readonly float[] _v;
        private int _start, _count;

        public TrendSeries(int capacity)
        {
            _t = new DateTime[capacity];
            _v = new float[capacity];
        }

        public int Count => _count;
        public int Capacity => _v.Length;

        public void Add(DateTime t, float v)
        {
            int i = (_start + _count) % _v.Length;
            _t[i] = t;
            _v[i] = v;
            if (_count < _v.Length) _count++;
            else _start = (_start + 1) % _v.Length;
        }

        public void Clear() { _start = 0; _count = 0; }

        public (DateTime t, float v) this[int index]
        {
            get
            {
                int i = (_start + index) % _v.Length;
                return (_t[i], _v[i]);
            }
        }

        public float? Last => _count == 0 ? (float?)null : this[_count - 1].v;

        /// <summary>Copia las muestras posteriores a <paramref name="sinceUtc"/> (para dibujar).</summary>
        public int CopySince(DateTime sinceUtc, List<(DateTime t, float v)> into)
        {
            into.Clear();
            for (int k = 0; k < _count; k++)
            {
                var p = this[k];
                if (p.t >= sinceUtc) into.Add(p);
            }
            return into.Count;
        }

        /// <summary>Pendiente (unidades por segundo) por mínimos cuadrados de las muestras de la ventana. null si hay pocas.</summary>
        public double? Slope(DateTime sinceUtc, int minSamples, TimeSpan minSpan)
        {
            double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            DateTime first = default, last = default;
            for (int k = 0; k < _count; k++)
            {
                var p = this[k];
                if (p.t < sinceUtc) continue;
                if (n == 0) first = p.t;
                last = p.t;
                double x = (p.t - sinceUtc).TotalSeconds;
                n++; sx += x; sy += p.v; sxx += x * x; sxy += x * p.v;
            }
            if (n < minSamples || last - first < minSpan) return null;
            double den = n * sxx - sx * sx;
            return Math.Abs(den) < 1e-9 ? (double?)null : (n * sxy - sx * sy) / den;
        }
    }

    /// <summary>
    /// Historia reciente y valores derivados de la telemetría en directo: gráficas, consumo de hidrógeno,
    /// autonomía estimada, máximos y distancia de la sesión. Se alimenta con cada snapshot (hilo principal).
    /// </summary>
    public sealed class LiveTrends
    {
        public static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(500);
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan FuelWindow = TimeSpan.FromSeconds(60);
        private const int Capacity = 600; // 5 min a 2 Hz

        public TrendSeries Speed { get; } = new TrendSeries(Capacity);
        public TrendSeries Altitude { get; } = new TrendSeries(Capacity);
        public TrendSeries Hydrogen { get; } = new TrendSeries(Capacity);
        public TrendSeries Quantum { get; } = new TrendSeries(Capacity);
        public TrendSeries GForce { get; } = new TrendSeries(Capacity);

        public float MaxSpeed { get; private set; }
        public float MaxG { get; private set; }
        /// <summary>Distancia aproximada recorrida en nave (integrando la velocidad), en metros.</summary>
        public double DistanceMeters { get; private set; }

        /// <summary>Consumo de hidrógeno en fracción del depósito por minuto (0,05 = 5 %/min). null = sin consumo apreciable.</summary>
        public double? HydrogenPerMinute { get; private set; }
        /// <summary>Tiempo hasta vaciar el hidrógeno al ritmo actual.</summary>
        public TimeSpan? HydrogenTimeLeft { get; private set; }

        public string VehicleName { get; private set; }
        public DateTime LastSampleUtc { get; private set; }

        private DateTime _fuelWindowStart;

        public void Reset()
        {
            Speed.Clear(); Altitude.Clear(); Hydrogen.Clear(); Quantum.Clear(); GForce.Clear();
            MaxSpeed = 0; MaxG = 0; DistanceMeters = 0;
            HydrogenPerMinute = null; HydrogenTimeLeft = null;
            VehicleName = null; LastSampleUtc = default; _fuelWindowStart = default;
        }

        /// <summary>Añade una muestra si ha pasado <see cref="SampleInterval"/> y hay datos de nave recientes.</summary>
        public void Add(LiveTelemetrySnapshot s, DateTime nowUtc)
        {
            if (s == null || s.Vehicle?.Flight?.Instruments == null) return;
            if (LiveTelemetrySnapshot.IsStale(s.VehicleUtc, TimeSpan.FromSeconds(2), nowUtc)) return;
            if (LastSampleUtc != default && nowUtc - LastSampleUtc < SampleInterval) return;

            var i = s.Vehicle.Flight.Instruments;

            // Otra nave: los datos de consumo de la anterior no sirven.
            if (s.Vehicle.Name != VehicleName)
            {
                VehicleName = s.Vehicle.Name;
                Hydrogen.Clear();
                Quantum.Clear();
                _fuelWindowStart = nowUtc;
                HydrogenPerMinute = null;
                HydrogenTimeLeft = null;
            }

            if (LastSampleUtc != default)
            {
                double dt = (nowUtc - LastSampleUtc).TotalSeconds;
                if (dt > 0 && dt <= 3) DistanceMeters += i.Speed * dt;
            }

            Speed.Add(nowUtc, i.Speed);
            if (i.Altitude.HasValue) Altitude.Add(nowUtc, i.Altitude.Value);
            bool fuelUnknown = s.Vehicle.FuelUnknown; // planta apagada: los 0 no son una lectura
            if (i.QuantumFuel.HasValue && !fuelUnknown) Quantum.Add(nowUtc, i.QuantumFuel.Value);
            if (i.GMeter.HasValue) GForce.Add(nowUtc, i.GMeter.Value.Current);

            // Repostaje (sube más de un 2 %): se reinicia la ventana de consumo.
            var prevH2 = Hydrogen.Last;
            if (prevH2.HasValue && i.HydrogenFuel > prevH2.Value + 0.02f) _fuelWindowStart = nowUtc;
            if (!fuelUnknown) Hydrogen.Add(nowUtc, i.HydrogenFuel);

            if (i.Speed > MaxSpeed) MaxSpeed = i.Speed;
            // El medidor de G da picos absurdos al encender la nave (visto: 25 g): se ignoran valores > 30.
            if (i.GMeter.HasValue && i.GMeter.Value.Current > MaxG && i.GMeter.Value.Current < 30) MaxG = i.GMeter.Value.Current;

            if (fuelUnknown) { HydrogenPerMinute = null; HydrogenTimeLeft = null; }
            else UpdateFuel(nowUtc, i.HydrogenFuel);
            LastSampleUtc = nowUtc;
        }

        private void UpdateFuel(DateTime nowUtc, float h2)
        {
            var since = nowUtc - FuelWindow;
            if (since < _fuelWindowStart) since = _fuelWindowStart;
            var slope = Hydrogen.Slope(since, minSamples: 20, minSpan: TimeSpan.FromSeconds(15));
            if (slope.HasValue && slope.Value < -1e-5)
            {
                HydrogenPerMinute = -slope.Value * 60.0;
                HydrogenTimeLeft = TimeSpan.FromMinutes(Math.Min(h2 / HydrogenPerMinute.Value, 24 * 60));
            }
            else
            {
                HydrogenPerMinute = null;
                HydrogenTimeLeft = null;
            }
        }
    }
}
