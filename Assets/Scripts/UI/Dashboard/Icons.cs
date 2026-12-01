using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    public enum IconKind
    {
        None,
        // Nave
        Ship, Gear, Vtol, Landed, Lights, Doors, Engine, Power, Cooler, Shield, LifeSupport, Gravity, Sensor,
        Weapon, Quantum, Fuel, Boost, Link, Speed, Altitude, Atmosphere, Countermeasure, Hull,
        // Personaje
        Person, Heart, Oxygen, Food, Water, Temperature, Radiation, Skull,
        // Contexto
        Location, Armistice, Jurisdiction, Crime, Mission, Money, Server, Map, Chart, Clock, Warning, Settings, Sound,
        // Conexiones
        Live, LogFile, Tablet, Pc,
    }

    /// <summary>
    /// Icono vectorial dibujado con Painter2D (sin ficheros de imagen): nítido a cualquier tamaño y coloreable.
    /// Diseños propios sobre una cuadrícula de 24×24.
    /// </summary>
    public sealed class IconElement : VisualElement
    {
        private IconKind _kind;
        private Color _color = new Color(0.47f, 0.55f, 0.63f);

        public IconElement(IconKind kind, float size = 18)
        {
            _kind = kind;
            AddToClassList("icon");
            style.width = size;
            style.height = size;
            style.flexShrink = 0;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public IconKind Kind
        {
            get => _kind;
            set { if (_kind != value) { _kind = value; MarkDirtyRepaint(); } }
        }

        public Color Color
        {
            get => _color;
            set { if (_color != value) { _color = value; MarkDirtyRepaint(); } }
        }

        // ── Dibujo ──

        private Painter2D _p;
        private float _s, _ox, _oy;

        private Vector2 P(float x, float y) => new Vector2(_ox + x * _s, _oy + y * _s);

        private void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            if (r.width < 2 || r.height < 2 || _kind == IconKind.None) return;
            float size = Mathf.Min(r.width, r.height);
            _s = size / 24f;
            _ox = r.x + (r.width - size) / 2f;
            _oy = r.y + (r.height - size) / 2f;
            _p = ctx.painter2D;
            _p.strokeColor = _color;
            _p.fillColor = _color;
            _p.lineWidth = Mathf.Max(1.2f, 1.9f * _s);
            _p.lineCap = LineCap.Round;
            _p.lineJoin = LineJoin.Round;
            DrawKind();
        }

        private void Line(float x1, float y1, float x2, float y2)
        {
            _p.BeginPath(); _p.MoveTo(P(x1, y1)); _p.LineTo(P(x2, y2)); _p.Stroke();
        }

        private void Poly(bool closed, bool fill, params float[] xy)
        {
            _p.BeginPath();
            _p.MoveTo(P(xy[0], xy[1]));
            for (int i = 2; i < xy.Length; i += 2) _p.LineTo(P(xy[i], xy[i + 1]));
            if (closed) _p.ClosePath();
            if (fill) _p.Fill(); else _p.Stroke();
        }

        private void Circle(float cx, float cy, float rr, bool fill = false)
        {
            _p.BeginPath();
            _p.Arc(P(cx, cy), rr * _s, Angle.Degrees(0), Angle.Degrees(360));
            _p.ClosePath();
            if (fill) _p.Fill(); else _p.Stroke();
        }

        private void Arc(float cx, float cy, float rr, float a0, float a1)
        {
            _p.BeginPath();
            _p.Arc(P(cx, cy), rr * _s, Angle.Degrees(a0), Angle.Degrees(a1));
            _p.Stroke();
        }

        /// <summary>Sector de corona (radiación).</summary>
        private void Wedge(float cx, float cy, float r0, float r1, float a0, float a1)
        {
            _p.BeginPath();
            _p.Arc(P(cx, cy), r1 * _s, Angle.Degrees(a0), Angle.Degrees(a1));
            _p.Arc(P(cx, cy), r0 * _s, Angle.Degrees(a1), Angle.Degrees(a0), ArcDirection.CounterClockwise);
            _p.ClosePath();
            _p.Fill();
        }

        private void ShieldPath(bool fill)
        {
            Poly(true, fill, 12, 2.5f, 20, 5.5f, 20, 11, 17.5f, 16.5f, 12, 21.5f, 6.5f, 16.5f, 4, 11, 4, 5.5f);
        }

        private void DrawKind()
        {
            switch (_kind)
            {
                case IconKind.Ship:
                    Poly(true, false, 12, 2.5f, 20, 20, 12, 15.5f, 4, 20);
                    break;
                case IconKind.Gear:
                    Line(12, 2.5f, 12, 13);
                    Line(12, 7, 17, 3.5f);
                    Circle(12, 17.5f, 4);
                    Circle(12, 17.5f, 1, true);
                    break;
                case IconKind.Vtol:
                    Line(3, 7, 21, 7);
                    Line(7, 10, 7, 19); Poly(false, false, 4.5f, 16.5f, 7, 19, 9.5f, 16.5f);
                    Line(17, 10, 17, 19); Poly(false, false, 14.5f, 16.5f, 17, 19, 19.5f, 16.5f);
                    break;
                case IconKind.Landed:
                    Poly(true, false, 4, 13, 12, 6, 20, 13);
                    Line(8, 13, 7, 18.5f);
                    Line(16, 13, 17, 18.5f);
                    Line(2, 20.5f, 22, 20.5f);
                    break;
                case IconKind.Lights:
                    Circle(12, 12, 4.5f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        Line(12 + Mathf.Cos(a) * 7, 12 + Mathf.Sin(a) * 7, 12 + Mathf.Cos(a) * 10, 12 + Mathf.Sin(a) * 10);
                    }
                    break;
                case IconKind.Doors:
                    Poly(true, false, 6, 2.5f, 18, 2.5f, 18, 21.5f, 6, 21.5f);
                    Circle(14.5f, 12.5f, 1.2f, true);
                    break;
                case IconKind.Engine:
                    Poly(true, false, 8, 3, 16, 3, 18, 11, 6, 11);
                    Poly(false, false, 9, 14, 12, 21.5f, 15, 14);
                    break;
                case IconKind.Power:
                    Poly(true, true, 13.5f, 2, 5.5f, 13.5f, 11, 13.5f, 10, 22, 18.5f, 10, 13, 10);
                    break;
                case IconKind.Cooler:
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * Mathf.PI / 3f + Mathf.PI / 2f;
                        float dx = Mathf.Cos(a) * 9.5f, dy = Mathf.Sin(a) * 9.5f;
                        Line(12 - dx, 12 - dy, 12 + dx, 12 + dy);
                    }
                    Circle(12, 12, 2.5f);
                    break;
                case IconKind.Shield:
                    ShieldPath(false);
                    break;
                case IconKind.Hull:
                    ShieldPath(false);
                    Poly(false, false, 9, 8, 12, 12, 10, 14, 13, 17);
                    break;
                case IconKind.LifeSupport:
                    Circle(12, 12, 9);
                    Line(12, 7, 12, 17);
                    Line(7, 12, 17, 12);
                    break;
                case IconKind.Gravity:
                    Line(12, 2.5f, 12, 16.5f);
                    Poly(false, false, 7.5f, 12, 12, 16.5f, 16.5f, 12);
                    Line(4.5f, 21, 19.5f, 21);
                    break;
                case IconKind.Sensor:
                    Circle(5.5f, 18.5f, 1.5f, true);
                    Arc(5.5f, 18.5f, 6, 270, 360);
                    Arc(5.5f, 18.5f, 11, 270, 360);
                    Arc(5.5f, 18.5f, 16, 275, 355);
                    break;
                case IconKind.Weapon:
                    Circle(12, 12, 6.5f);
                    Line(12, 2, 12, 7); Line(12, 17, 12, 22); Line(2, 12, 7, 12); Line(17, 12, 22, 12);
                    Circle(12, 12, 1.2f, true);
                    break;
                case IconKind.Countermeasure:
                    Circle(12, 12, 2.5f, true);
                    Line(12, 3, 12, 7); Line(12, 17, 12, 21); Line(3, 12, 7, 12); Line(17, 12, 21, 12);
                    Line(5.5f, 5.5f, 8.5f, 8.5f); Line(15.5f, 15.5f, 18.5f, 18.5f); Line(18.5f, 5.5f, 15.5f, 8.5f); Line(8.5f, 15.5f, 5.5f, 18.5f);
                    break;
                case IconKind.Quantum:
                    Circle(10, 14, 6.5f);
                    Circle(10, 14, 2, true);
                    Line(14.5f, 9.5f, 21, 3);
                    Poly(false, false, 15.5f, 3, 21, 3, 21, 8.5f);
                    break;
                case IconKind.Fuel:
                    _p.BeginPath();
                    _p.MoveTo(P(12, 2.5f));
                    _p.LineTo(P(17.5f, 12.5f));
                    _p.Arc(P(12, 15), 5.5f * _s, Angle.Degrees(-25), Angle.Degrees(205));
                    _p.ClosePath();
                    _p.Stroke();
                    break;
                case IconKind.Boost:
                    Poly(false, false, 4.5f, 5.5f, 11, 12, 4.5f, 18.5f);
                    Poly(false, false, 12, 5.5f, 18.5f, 12, 12, 18.5f);
                    break;
                case IconKind.Link:
                    Circle(9, 12, 4.5f);
                    Circle(15, 12, 4.5f);
                    break;
                case IconKind.Speed:
                    Arc(12, 14, 9, 150, 390);
                    Line(12, 14, 17, 8);
                    Circle(12, 14, 1.3f, true);
                    break;
                case IconKind.Altitude:
                    Poly(false, false, 2, 20.5f, 9, 8.5f, 13, 14.5f, 16, 11, 22, 20.5f);
                    Line(18, 3, 18, 8); Poly(false, false, 16, 5, 18, 3, 20, 5);
                    break;
                case IconKind.Atmosphere:
                    Circle(8.5f, 14, 4, true);
                    Circle(13.5f, 11, 5, true);
                    Circle(17.5f, 15, 3.5f, true);
                    Poly(true, true, 4.5f, 15, 21, 15, 21, 18.5f, 4.5f, 18.5f);
                    break;
                case IconKind.Person:
                    Circle(12, 7, 4);
                    _p.BeginPath();
                    _p.MoveTo(P(4, 21.5f));
                    _p.Arc(P(12, 21.5f), 8 * _s, Angle.Degrees(180), Angle.Degrees(360));
                    _p.Stroke();
                    break;
                case IconKind.Heart:
                    _p.BeginPath();
                    _p.MoveTo(P(12, 20.5f));
                    _p.LineTo(P(4.2f, 11.5f));
                    _p.Arc(P(8.4f, 8.5f), 4.6f * _s, Angle.Degrees(145), Angle.Degrees(360));
                    _p.Arc(P(15.6f, 8.5f), 4.6f * _s, Angle.Degrees(180), Angle.Degrees(395));
                    _p.ClosePath();
                    _p.Fill();
                    break;
                case IconKind.Oxygen:
                    Circle(9, 14.5f, 5);
                    Circle(16.5f, 7.5f, 3);
                    Circle(17.5f, 17, 2);
                    break;
                case IconKind.Food:
                    Line(7.5f, 2.5f, 7.5f, 21.5f);
                    Line(5, 2.5f, 5, 8); Line(10, 2.5f, 10, 8);
                    Poly(false, false, 5, 8, 7.5f, 10, 10, 8);
                    Line(16.5f, 2.5f, 16.5f, 21.5f);
                    Poly(false, false, 16.5f, 2.5f, 19.5f, 6, 19.5f, 12, 16.5f, 12);
                    break;
                case IconKind.Water:
                    Poly(true, false, 6, 3.5f, 18, 3.5f, 16, 21, 8, 21);
                    Line(7, 10, 17, 10);
                    break;
                case IconKind.Temperature:
                    Circle(12, 17.5f, 3.5f, true);
                    Poly(false, false, 10, 15, 10, 4.5f, 14, 4.5f, 14, 15);
                    Line(12, 8, 12, 15);
                    break;
                case IconKind.Radiation:
                    Circle(12, 12, 2, true);
                    Wedge(12, 12, 4, 9.5f, 240, 300);
                    Wedge(12, 12, 4, 9.5f, 0, 60);
                    Wedge(12, 12, 4, 9.5f, 120, 180);
                    break;
                case IconKind.Skull:
                    Arc(12, 10.5f, 7.5f, 160, 380);
                    Poly(false, false, 4.9f, 13, 7.5f, 16, 16.5f, 16, 19.1f, 13);
                    Circle(9, 10.5f, 1.6f, true);
                    Circle(15, 10.5f, 1.6f, true);
                    Line(9.5f, 16, 9.5f, 20.5f); Line(12, 16, 12, 20.5f); Line(14.5f, 16, 14.5f, 20.5f);
                    break;
                case IconKind.Location:
                    Arc(12, 9, 6, 150, 390);
                    Poly(false, false, 6.8f, 12, 12, 21.5f, 17.2f, 12);
                    Circle(12, 9, 2, true);
                    break;
                case IconKind.Armistice:
                    ShieldPath(false);
                    Line(8.5f, 10, 15.5f, 10);
                    Line(8.5f, 14, 15.5f, 14);
                    break;
                case IconKind.Jurisdiction:
                    Line(6, 2.5f, 6, 21.5f);
                    Poly(true, false, 6, 3.5f, 18.5f, 3.5f, 15.5f, 7.5f, 18.5f, 11.5f, 6, 11.5f);
                    break;
                case IconKind.Crime:
                case IconKind.Warning:
                    Poly(true, false, 12, 3, 21.5f, 20, 2.5f, 20);
                    Line(12, 9, 12, 14);
                    Circle(12, 17, 1, true);
                    break;
                case IconKind.Mission:
                    Poly(true, false, 5, 5, 19, 5, 19, 21.5f, 5, 21.5f);
                    Poly(true, false, 9, 3, 15, 3, 15, 7, 9, 7);
                    Poly(false, false, 8, 14, 11, 17, 16, 11);
                    break;
                case IconKind.Money:
                    Circle(12, 12, 9.5f);
                    Poly(false, false, 15, 8, 10, 8, 9, 10, 15, 13.5f, 14, 16, 9, 16);
                    Line(12, 5.5f, 12, 18.5f);
                    break;
                case IconKind.Server:
                    Poly(true, false, 4, 4, 20, 4, 20, 10, 4, 10);
                    Poly(true, false, 4, 14, 20, 14, 20, 20, 4, 20);
                    Circle(7.5f, 7, 1, true);
                    Circle(7.5f, 17, 1, true);
                    break;
                case IconKind.Map:
                    Poly(true, false, 3, 5, 9, 3, 15, 5, 21, 3, 21, 19, 15, 21, 9, 19, 3, 21);
                    Line(9, 3, 9, 19);
                    Line(15, 5, 15, 21);
                    break;
                case IconKind.Chart:
                    Poly(false, false, 3, 3, 3, 21, 21, 21);
                    Poly(false, false, 6, 16, 10, 11, 14, 14, 20, 6);
                    break;
                case IconKind.Clock:
                    Circle(12, 12, 9.5f);
                    Poly(false, false, 12, 6.5f, 12, 12, 16, 14);
                    break;
                case IconKind.Settings:
                    Circle(12, 12, 6.5f);
                    Circle(12, 12, 2.5f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        Line(12 + Mathf.Cos(a) * 6.5f, 12 + Mathf.Sin(a) * 6.5f, 12 + Mathf.Cos(a) * 9.8f, 12 + Mathf.Sin(a) * 9.8f);
                    }
                    break;
                case IconKind.Sound:
                    Poly(true, false, 3, 9, 7.5f, 9, 13, 4, 13, 20, 7.5f, 15, 3, 15);
                    Arc(13, 12, 4.5f, -50, 50);
                    Arc(13, 12, 8.5f, -50, 50);
                    break;
                case IconKind.Live: // emisión en directo
                    Circle(12, 12, 2.2f, true);
                    Arc(12, 12, 6, -45, 45); Arc(12, 12, 6, 135, 225);
                    Arc(12, 12, 10, -45, 45); Arc(12, 12, 10, 135, 225);
                    break;
                case IconKind.LogFile: // hoja con esquina doblada y líneas
                    Poly(true, false, 5, 2.5f, 14, 2.5f, 19, 7.5f, 19, 21.5f, 5, 21.5f);
                    Poly(false, false, 14, 2.5f, 14, 7.5f, 19, 7.5f);
                    Line(8, 12, 16, 12); Line(8, 15.5f, 16, 15.5f); Line(8, 19, 13, 19);
                    break;
                case IconKind.Tablet:
                    Poly(true, false, 2.5f, 5, 21.5f, 5, 21.5f, 19, 2.5f, 19);
                    Circle(19, 12, 0.9f, true);
                    break;
                case IconKind.Pc: // monitor con peana
                    Poly(true, false, 3, 4, 21, 4, 21, 16, 3, 16);
                    Line(12, 16, 12, 20); Line(8, 20.5f, 16, 20.5f);
                    break;
            }
        }
    }

    /// <summary>Colores de estado compartidos (coinciden con las variables del USS).</summary>
    public static class StateColors
    {
        public static readonly Color Ok = new Color32(72, 210, 140, 255);
        public static readonly Color Warn = new Color32(255, 184, 64, 255);
        public static readonly Color Crit = new Color32(255, 82, 82, 255);
        public static readonly Color On = new Color32(64, 196, 255, 255);
        public static readonly Color Off = new Color32(80, 96, 112, 255);
        public static readonly Color Muted = new Color32(120, 140, 160, 255);
        public static readonly Color Text = new Color32(214, 226, 238, 255);

        public static Color For(Severity s) => s switch
        {
            Severity.Ok => Ok,
            Severity.Warn => Warn,
            Severity.Crit => Crit,
            Severity.On => On,
            Severity.Off => Off,
            _ => Muted,
        };
    }
}
