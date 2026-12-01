using UnityEngine;
using SCTelemetry.Telemetry.Localization;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    public enum Severity { None, Off, On, Ok, Warn, Crit }

    internal static class Ui
    {
        private static readonly string[] SeverityClasses = { "off", "on", "ok", "warn", "crit" };

        public static Label Label(VisualElement parent, string cls, string text = "")
        {
            // Sin formato enriquecido: los textos del juego pueden traer '<' (p. ej. "<EM4>") y se cortarían.
            var l = new Label(Loc.T(text)) { enableRichText = false };
            if (!string.IsNullOrEmpty(cls))
                foreach (var c in cls.Split(' ')) l.AddToClassList(c);
            parent?.Add(l);
            return l;
        }

        public static VisualElement Box(VisualElement parent, string cls)
        {
            var v = new VisualElement();
            if (!string.IsNullOrEmpty(cls))
                foreach (var c in cls.Split(' ')) v.AddToClassList(c);
            parent?.Add(v);
            return v;
        }

        /// <summary>Lista con scroll vertical que ocupa el espacio libre de la tarjeta (clase card-scroll).</summary>
        public static ScrollView Scroll(VisualElement parent)
        {
            var s = new ScrollView(ScrollViewMode.Vertical)
            {
                // Sin barras visibles: se desplaza con la rueda o arrastrando (táctil).
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped,
            };
            s.AddToClassList("card-scroll");
            parent?.Add(s);
            return s;
        }

        /// <summary>Asigna texto solo si cambia (evita repintados innecesarios).</summary>
        public static void Set(Label l, string text)
        {
            text = Loc.T(text ?? string.Empty);
            if (l.text != text) l.text = text;
        }

        public static void SetSeverity(VisualElement e, Severity s)
        {
            foreach (var c in SeverityClasses) e.RemoveFromClassList(c);
            switch (s)
            {
                case Severity.Off: e.AddToClassList("off"); break;
                case Severity.On: e.AddToClassList("on"); break;
                case Severity.Ok: e.AddToClassList("ok"); break;
                case Severity.Warn: e.AddToClassList("warn"); break;
                case Severity.Crit: e.AddToClassList("crit"); break;
            }
        }

        public static void Show(VisualElement e, bool visible) =>
            e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }

    /// <summary>Etiqueta pequeña + valor grande + unidad.</summary>
    internal sealed class Stat
    {
        private readonly Label _value;
        private readonly Label _unit;

        public Stat(VisualElement parent, string label, string unit = "")
        {
            var root = Ui.Box(parent, "stat");
            Ui.Label(root, "stat-label", label);
            var line = Ui.Box(root, "stat-line");
            _value = Ui.Label(line, "stat-value", "—");
            _unit = Ui.Label(line, "stat-unit", unit);
        }

        public void Set(string value, string unit = null)
        {
            Ui.Set(_value, string.IsNullOrEmpty(value) ? "—" : value);
            if (unit != null) Ui.Set(_unit, unit);
        }

        public void Clear() => Ui.Set(_value, "—");
    }

    /// <summary>Barra horizontal con etiqueta y valor.</summary>
    internal sealed class Meter
    {
        private readonly Label _value;
        private readonly VisualElement _fill;

        public Meter(VisualElement parent, string label)
        {
            var root = Ui.Box(parent, "meter");
            var head = Ui.Box(root, "meter-head");
            Ui.Label(head, "meter-label", label);
            _value = Ui.Label(head, "meter-value", "—");
            var track = Ui.Box(root, "meter-track");
            _fill = Ui.Box(track, "meter-fill");
        }

        /// <param name="ratio">0..1</param>
        public void Set(float ratio, string text, Severity severity = Severity.None)
        {
            ratio = Mathf.Clamp01(float.IsNaN(ratio) ? 0 : ratio);
            _fill.style.width = Length.Percent(ratio * 100f);
            Ui.Set(_value, text);
            Ui.SetSeverity(_fill, severity);
        }

        /// <summary>Severidad por umbrales: bajo = malo (combustible, salud...).</summary>
        public void SetLevel(float ratio, string text, float warnBelow = 0.35f, float critBelow = 0.15f) =>
            Set(ratio, text, ratio < critBelow ? Severity.Crit : ratio < warnBelow ? Severity.Warn : Severity.Ok);

        public void Clear() => Set(0, "—");
    }

    /// <summary>Chip de estado (encendido/apagado/aviso).</summary>
    internal sealed class Chip
    {
        public Label Element { get; }

        public Chip(VisualElement parent, string text)
        {
            Element = Ui.Label(parent, "chip", text);
        }

        public void Set(Severity s, string text = null)
        {
            Ui.SetSeverity(Element, s);
            if (text != null) Ui.Set(Element, text);
        }

        public void SetOn(bool on) => Set(on ? Severity.On : Severity.Off);
    }

    internal static class SeverityExt
    {
        public static Severity ToSeverity(this SCTelemetry.Telemetry.State.AlertLevel l) => l switch
        {
            SCTelemetry.Telemetry.State.AlertLevel.Critical => Severity.Crit,
            SCTelemetry.Telemetry.State.AlertLevel.Warning => Severity.Warn,
            _ => Severity.Ok,
        };
    }

    /// <summary>Icono + etiqueta + valor grande + unidad. El icono y el valor toman el color del estado.</summary>
    internal sealed class IconStat
    {
        public VisualElement Root { get; }
        private readonly IconElement _icon;
        private readonly Label _value, _unit, _sub;

        public IconStat(VisualElement parent, IconKind icon, string label, string unit = "", string cls = null)
        {
            Root = Ui.Box(parent, "istat" + (cls != null ? " " + cls : ""));
            _icon = new IconElement(icon, cls != null && cls.Contains("istat-big") ? 30 : 18);
            _icon.AddToClassList("istat-icon");
            Root.Add(_icon);
            var col = Ui.Box(Root, "istat-col");
            Ui.Label(col, "stat-label", label);
            var line = Ui.Box(col, "stat-line");
            _value = Ui.Label(line, "stat-value", "—");
            _unit = Ui.Label(line, "stat-unit", unit);
            _sub = Ui.Label(col, "istat-sub");
            Ui.Show(_sub, false);
        }

        public void Set(string value, Severity s = Severity.None, string unit = null)
        {
            Ui.Set(_value, string.IsNullOrEmpty(value) ? "—" : value);
            if (unit != null) Ui.Set(_unit, unit);
            _icon.Color = s == Severity.None ? StateColors.Muted : StateColors.For(s);
            _value.EnableInClassList("val-warn", s == Severity.Warn);
            _value.EnableInClassList("val-crit", s == Severity.Crit);
        }

        public void Sub(string text)
        {
            Ui.Set(_sub, text);
            Ui.Show(_sub, !string.IsNullOrEmpty(text));
        }

        public void Clear() => Set("—");
    }

    /// <summary>Icono + barra con etiqueta y valor.</summary>
    internal sealed class IconMeter
    {
        public VisualElement Root { get; }
        private readonly IconElement _icon;
        private readonly Meter _meter;

        public IconMeter(VisualElement parent, IconKind icon, string label, string cls = null)
        {
            Root = Ui.Box(parent, "imeter" + (cls != null ? " " + cls : ""));
            _icon = new IconElement(icon, 20);
            _icon.AddToClassList("imeter-icon");
            Root.Add(_icon);
            var col = Ui.Box(Root, "imeter-col");
            _meter = new Meter(col, label);
        }

        public void Set(float ratio, string text, Severity s)
        {
            _meter.Set(ratio, text, s);
            _icon.Color = s == Severity.None ? StateColors.On : StateColors.For(s);
        }

        public void Clear()
        {
            _meter.Clear();
            _icon.Color = StateColors.Off;
        }
    }

    /// <summary>Baldosa de estado: icono grande + rótulo, coloreados según el estado (tren, VTOL, potencia, IFCS...).</summary>
    internal sealed class Tile
    {
        public VisualElement Root { get; }
        private readonly IconElement _icon;
        private readonly Label _label;

        public Tile(VisualElement parent, IconKind icon, string label, float iconSize = 22)
        {
            Root = Ui.Box(parent, "tile");
            _icon = new IconElement(icon, iconSize);
            Root.Add(_icon);
            _label = Ui.Label(Root, "tile-label", label);
        }

        public void Set(Severity s, string label = null)
        {
            if (label != null) Ui.Set(_label, label);
            _icon.Color = StateColors.For(s == Severity.None ? Severity.Off : s);
            Ui.SetSeverity(Root, s);
        }

        public void Show(bool visible) => Ui.Show(Root, visible);
        public void SetDim(bool dim) => Root.EnableInClassList("dim", dim);
    }

    /// <summary>Testigo de cabina: rótulo en una caja que se ilumina según el estado.</summary>
    internal sealed class AnnunciatorTile
    {
        public Label Root { get; }

        public AnnunciatorTile(VisualElement parent, string code, string tooltip)
        {
            Root = Ui.Label(parent, "annun", code);
            Root.tooltip = Loc.T(tooltip);
        }

        public void Set(Severity s) => Ui.SetSeverity(Root, s);
        public void SetDim(bool dim) => Root.EnableInClassList("dim", dim);
    }
}
