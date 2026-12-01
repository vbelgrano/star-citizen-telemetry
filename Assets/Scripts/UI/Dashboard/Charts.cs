using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>
    /// Brújula de cinta (estilo HUD): muestra ±<see cref="SpanDegrees"/>/2 alrededor del rumbo, marcas cada 10°
    /// y rótulos cada 30° (N, 030, 060, E…). El rumbo actual va en el centro.
    /// </summary>
    public sealed class CompassTape : VisualElement
    {
        public float SpanDegrees { get; set; } = 120f;
        private float _heading = float.NaN;
        private readonly List<Label> _labels = new List<Label>();
        private readonly Label _value;

        public CompassTape()
        {
            AddToClassList("compass");
            generateVisualContent += Draw;
            _value = new Label("—") { enableRichText = false };
            _value.AddToClassList("compass-value");
            Add(_value);
            for (int i = 0; i < 6; i++)
            {
                var l = new Label { enableRichText = false, pickingMode = PickingMode.Ignore };
                l.AddToClassList("compass-label");
                _labels.Add(l);
                Add(l);
            }
            RegisterCallback<GeometryChangedEvent>(_ => Layout());
        }

        public void SetHeading(float? heading)
        {
            float h = heading.HasValue ? (heading.Value % 360 + 360) % 360 : float.NaN;
            if (Mathf.Approximately(h, _heading) || (float.IsNaN(h) && float.IsNaN(_heading))) return;
            _heading = h;
            _value.text = float.IsNaN(h) ? "—" : Mathf.RoundToInt(h).ToString("000") + "°";
            Layout();
            MarkDirtyRepaint();
        }

        private float X(float deg)
        {
            float w = contentRect.width;
            float d = Mathf.DeltaAngle(_heading, deg);
            return w / 2f + d / SpanDegrees * w;
        }

        private void Layout()
        {
            foreach (var l in _labels) l.style.display = DisplayStyle.None;
            if (float.IsNaN(_heading) || contentRect.width < 10) return;

            int idx = 0;
            float first = Mathf.Floor((_heading - SpanDegrees / 2f) / 30f) * 30f;
            for (float deg = first; deg <= _heading + SpanDegrees / 2f && idx < _labels.Count; deg += 30f)
            {
                float x = X(deg);
                if (x < 12 || x > contentRect.width - 12) continue;
                // No tapar el valor central
                if (Mathf.Abs(x - contentRect.width / 2f) < 26) continue;
                var l = _labels[idx++];
                int d = ((int)Mathf.Round(deg) % 360 + 360) % 360;
                l.text = d switch { 0 => "N", 90 => "E", 180 => "S", 270 => Loc.IsEnglish ? "W" : "O", _ => (d / 10).ToString("00") };
                l.style.left = x - 12;
                l.style.display = DisplayStyle.Flex;
                l.EnableInClassList("compass-cardinal", d % 90 == 0);
            }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            if (r.width < 10) return;
            var p = ctx.painter2D;
            p.lineWidth = 1.2f;
            p.strokeColor = StateColors.Muted;
            p.lineCap = LineCap.Butt;

            if (!float.IsNaN(_heading))
            {
                float first = Mathf.Floor((_heading - SpanDegrees / 2f) / 10f) * 10f;
                for (float deg = first; deg <= _heading + SpanDegrees / 2f; deg += 10f)
                {
                    float x = X(deg);
                    if (x < 0 || x > r.width) continue;
                    bool major = ((int)Mathf.Round(deg) % 30 + 30) % 30 == 0;
                    p.BeginPath();
                    p.MoveTo(new Vector2(x, r.height));
                    p.LineTo(new Vector2(x, r.height - (major ? 10 : 5)));
                    p.Stroke();
                }
            }

            // Marcador central
            p.fillColor = StateColors.On;
            p.BeginPath();
            p.MoveTo(new Vector2(r.width / 2f - 5, r.height));
            p.LineTo(new Vector2(r.width / 2f + 5, r.height));
            p.LineTo(new Vector2(r.width / 2f, r.height - 7));
            p.ClosePath();
            p.Fill();
        }
    }

    /// <summary>Gráfica de línea simple para series temporales (últimos minutos).</summary>
    public sealed class LineChart : VisualElement
    {
        private readonly List<(DateTime t, float v)> _points = new List<(DateTime, float)>();
        private DateTime _from, _to;
        private float _min, _max;
        private readonly Label _title, _maxLabel, _minLabel, _current;
        private Color _color = StateColors.On;
        private string _format = "0.0";
        private string _unit = "";

        /// <summary>Si se fijan, el eje Y no se autoescala (p. ej. 0–1 para combustible).</summary>
        public float? FixedMin { get; set; }
        public float? FixedMax { get; set; }

        public LineChart(string title, string unit, string format = "0.0")
        {
            AddToClassList("chart");
            _unit = unit;
            _format = format;
            generateVisualContent += Draw;

            var head = new VisualElement();
            head.AddToClassList("chart-head");
            _title = new Label(SCTelemetry.Telemetry.Localization.Loc.T(title)) { enableRichText = false };
            _title.AddToClassList("chart-title");
            _current = new Label("—") { enableRichText = false };
            _current.AddToClassList("chart-current");
            head.Add(_title);
            head.Add(_current);
            Add(head);

            _maxLabel = new Label { enableRichText = false, pickingMode = PickingMode.Ignore };
            _maxLabel.AddToClassList("chart-axis");
            _maxLabel.AddToClassList("chart-axis-max");
            _minLabel = new Label { enableRichText = false, pickingMode = PickingMode.Ignore };
            _minLabel.AddToClassList("chart-axis");
            _minLabel.AddToClassList("chart-axis-min");
            Add(_maxLabel);
            Add(_minLabel);
        }

        public Color LineColor { get => _color; set { _color = value; MarkDirtyRepaint(); } }

        private static CultureInfo Es => Loc.Culture;

        public void SetData(IReadOnlyList<(DateTime t, float v)> points, DateTime fromUtc, DateTime toUtc, Func<float, string> formatter = null)
        {
            _points.Clear();
            for (int i = 0; i < points.Count; i++) _points.Add(points[i]);
            _from = fromUtc;
            _to = toUtc;

            float min = float.MaxValue, max = float.MinValue;
            foreach (var p in _points) { if (p.v < min) min = p.v; if (p.v > max) max = p.v; }
            if (_points.Count == 0) { min = 0; max = 1; }
            if (FixedMin.HasValue) min = FixedMin.Value;
            if (FixedMax.HasValue) max = FixedMax.Value;
            if (max - min < 1e-3f) { max += 1; min -= FixedMin.HasValue ? 0 : 1; }
            _min = min; _max = max;

            Func<float, string> f = formatter ?? (x => x.ToString(_format, Es));
            _maxLabel.text = f(max);
            _minLabel.text = f(min);
            _current.text = _points.Count > 0 ? f(_points[_points.Count - 1].v) + (string.IsNullOrEmpty(_unit) ? "" : " " + _unit) : "—";
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            const float top = 18, bottom = 4, left = 2, right = 2;
            float w = r.width - left - right, h = r.height - top - bottom;
            if (w < 10 || h < 10) return;
            var p = ctx.painter2D;

            // Rejilla
            p.lineWidth = 1;
            p.strokeColor = new Color(0.15f, 0.2f, 0.27f);
            for (int i = 0; i <= 2; i++)
            {
                float y = top + h * i / 2f;
                p.BeginPath(); p.MoveTo(new Vector2(left, y)); p.LineTo(new Vector2(left + w, y)); p.Stroke();
            }

            if (_points.Count < 2) return;
            double span = Math.Max(1, (_to - _from).TotalSeconds);
            p.lineWidth = 1.8f;
            p.strokeColor = _color;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            bool started = false;
            foreach (var pt in _points)
            {
                float x = left + (float)((pt.t - _from).TotalSeconds / span) * w;
                float y = top + h - Mathf.Clamp01((pt.v - _min) / (_max - _min)) * h;
                if (!started) { p.MoveTo(new Vector2(x, y)); started = true; }
                else p.LineTo(new Vector2(x, y));
            }
            p.Stroke();
        }
    }
}
