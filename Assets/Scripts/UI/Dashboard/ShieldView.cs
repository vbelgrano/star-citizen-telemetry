using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>
    /// Nave vista desde arriba con cuatro arcos de escudo pulsables (delante, detrás, izquierda, derecha) y el centro
    /// para igualar. Estilo de consola: líneas finas en ámbar.
    /// </summary>
    public sealed class ShieldView : VisualElement
    {
        public enum Zone { None, Front, Back, Left, Right, Center }

        /// <summary>Se pulsa una zona.</summary>
        public event Action<Zone> Pressed;

        private bool _on = true, _known;
        private Zone _flash;
        private float _flashUntil;
        private Zone _hover;

        private static readonly Color Amber = new Color(1f, 0.71f, 0.25f);
        private static readonly Color Cyan = new Color(0.25f, 0.77f, 1f);
        private static readonly Color Dim = new Color(0.28f, 0.33f, 0.4f);

        public ShieldView()
        {
            AddToClassList("shield-view");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(e =>
            {
                var z = ZoneAt(e.localPosition);
                if (z == Zone.None) return;
                _flash = z;
                _flashUntil = Time.unscaledTime + 0.35f;
                MarkDirtyRepaint();
                schedule.Execute(MarkDirtyRepaint).StartingIn(400);
                Pressed?.Invoke(z);
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                var z = ZoneAt(e.localPosition);
                if (z != _hover) { _hover = z; MarkDirtyRepaint(); }
            });
            RegisterCallback<PointerLeaveEvent>(_ => { _hover = Zone.None; MarkDirtyRepaint(); });
        }

        /// <summary>Generadores de escudo encendidos (null = no se sabe).</summary>
        public void SetPowered(bool? on)
        {
            bool known = on.HasValue, v = on ?? true;
            if (known == _known && v == _on) return;
            _known = known;
            _on = v;
            MarkDirtyRepaint();
        }

        private (Vector2 c, float r) Geometry()
        {
            var r = contentRect;
            float size = Mathf.Min(r.width, r.height);
            return (r.center, size * 0.46f);
        }

        private Zone ZoneAt(Vector2 p)
        {
            var (c, r) = Geometry();
            var d = p - c;
            float dist = d.magnitude;
            if (dist < r * 0.3f) return Zone.Center;
            if (dist > r * 1.1f || dist < r * 0.5f) return Zone.None;
            float a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; // 0 = derecha, 90 = abajo
            if (a >= -135f && a < -45f) return Zone.Front;
            if (a >= -45f && a < 45f) return Zone.Right;
            if (a >= 45f && a < 135f) return Zone.Back;
            return Zone.Left;
        }

        private void Draw(MeshGenerationContext ctx)
        {
            var (c, r) = Geometry();
            if (r < 10) return;
            var p = ctx.painter2D;
            bool flashing = Time.unscaledTime < _flashUntil;
            Color baseCol = _known && !_on ? Dim : Cyan;

            // Retícula de consola: anillo fino y cruz
            p.lineWidth = 1f;
            p.strokeColor = new Color(Amber.r, Amber.g, Amber.b, 0.25f);
            p.BeginPath(); p.Arc(c, r * 1.08f, Angle.Degrees(0), Angle.Degrees(360)); p.Stroke();
            p.BeginPath(); p.Arc(c, r * 0.3f, Angle.Degrees(0), Angle.Degrees(360)); p.Stroke();
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + 90f * i) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                p.BeginPath(); p.MoveTo(c + dir * r * 0.55f); p.LineTo(c + dir * r * 1.08f); p.Stroke();
            }

            // Arcos de escudo
            Arc(p, c, r, -132, -48, Zone.Front, baseCol, flashing);
            Arc(p, c, r, -42, 42, Zone.Right, baseCol, flashing);
            Arc(p, c, r, 48, 132, Zone.Back, baseCol, flashing);
            Arc(p, c, r, 138, 222, Zone.Left, baseCol, flashing);

            // Nave (vista superior, morro arriba)
            float s = r * 0.42f;
            Vector2 P(float x, float y) => c + new Vector2(x * s, y * s);
            p.lineWidth = 1.6f;
            p.strokeColor = Amber;
            p.fillColor = new Color(Amber.r, Amber.g, Amber.b, 0.12f);
            p.BeginPath();
            p.MoveTo(P(0, -1f));
            p.LineTo(P(0.22f, -0.35f)); p.LineTo(P(0.85f, 0.35f)); p.LineTo(P(0.85f, 0.55f));
            p.LineTo(P(0.3f, 0.5f)); p.LineTo(P(0.25f, 0.85f)); p.LineTo(P(-0.25f, 0.85f));
            p.LineTo(P(-0.3f, 0.5f)); p.LineTo(P(-0.85f, 0.55f)); p.LineTo(P(-0.85f, 0.35f));
            p.LineTo(P(-0.22f, -0.35f));
            p.ClosePath();
            p.Fill();
            p.Stroke();

            // Centro: igualar
            bool centerLit = (flashing && _flash == Zone.Center) || _hover == Zone.Center;
            p.fillColor = centerLit ? new Color(Amber.r, Amber.g, Amber.b, 0.35f) : new Color(0, 0, 0, 0);
            p.strokeColor = centerLit ? Amber : new Color(Amber.r, Amber.g, Amber.b, 0.5f);
            p.BeginPath(); p.Arc(c, r * 0.14f, Angle.Degrees(0), Angle.Degrees(360)); p.Fill(); p.Stroke();
        }

        private void Arc(Painter2D p, Vector2 c, float r, float from, float to, Zone z, Color col, bool flashing)
        {
            bool lit = flashing && _flash == z;
            bool hover = _hover == z;
            p.lineCap = LineCap.Butt;
            p.lineWidth = r * (lit ? 0.2f : hover ? 0.16f : 0.12f);
            p.strokeColor = lit ? Amber : hover ? Color.Lerp(col, Color.white, 0.25f) : new Color(col.r, col.g, col.b, 0.75f);
            p.BeginPath();
            p.Arc(c, r * 0.85f, Angle.Degrees(from), Angle.Degrees(to));
            p.Stroke();
        }
    }
}
