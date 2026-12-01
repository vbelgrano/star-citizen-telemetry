using System.Collections.Generic;
using SCTelemetry.Telemetry.Localization;
using SCTelemetry.UI.Dashboard;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Ships
{
    /// <summary>Imagen y datos de la nave actual. Ocupa el hueco libre de la tarjeta y se oculta si no hay nada.</summary>
    public sealed class ShipView
    {
        private readonly VisualElement _root, _image;
        private readonly Label _facts, _notes, _noArt;
        private readonly bool _withFacts;
        private string _className;
        private bool _preferImage;
        private readonly HoloRenderer _holo = new HoloRenderer();
        private float _yaw = 210f, _lastTick;
        private const float DegreesPerSecond = 12f;

        /// <param name="parent">Tarjeta donde va la nave (ocupa su hueco libre).</param>
        /// <param name="factsParent">Tarjeta donde van los datos de la ficha, o null para no mostrarlos.</param>
        public ShipView(VisualElement parent, VisualElement factsParent = null)
        {
            _withFacts = factsParent != null;
            _root = Ui.Box(parent, "ship-view");
            _image = Ui.Box(_root, "ship-img");
            _noArt = Ui.Label(_image, "ship-noart");
            _facts = Ui.Label(factsParent ?? _root, "list-sub");
            _notes = Ui.Label(factsParent ?? _root, "list-sub");
            Ui.Show(_noArt, false);
            Ui.Show(_root, false);
            Ui.Show(_facts, false);
            Ui.Show(_notes, false);

            _image.schedule.Execute(Animate).Every(33);
            _image.RegisterCallback<DetachFromPanelEvent>(_ => _holo.Dispose());
        }

        /// <summary>Gira el holograma; no dibuja nada si la tarjeta no está a la vista.</summary>
        private void Animate()
        {
            float now = Time.realtimeSinceStartup;
            float elapsed = Mathf.Min(now - _lastTick, 0.1f);
            _lastTick = now;
            if (!_holo.HasModel || _image.panel == null) return;
            for (VisualElement e = _image; e != null; e = e.parent)
                if (e.resolvedStyle.display == DisplayStyle.None) return;

            var rect = _image.contentRect;
            if (float.IsNaN(rect.width) || rect.width < 24f || rect.height < 24f) return;
            _yaw = Mathf.Repeat(_yaw + DegreesPerSecond * elapsed, 360f);
            float scale = Mathf.Min(_image.scaledPixelsPerPoint, 1024f / Mathf.Max(rect.width, rect.height));
            _holo.Render(Mathf.RoundToInt(rect.width * scale), Mathf.RoundToInt(rect.height * scale), _yaw);
            _image.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_holo.Texture));
            _image.MarkDirtyRepaint();
        }

        /// <param name="preferImage">true = imagen 2D si la hay; false = holograma 3D si lo hay. El otro sirve de repuesto.</param>
        public void Set(string className, bool preferImage)
        {
            if (className == _className && preferImage == _preferImage) return;
            _className = className;
            _preferImage = preferImage;

            var ship = ShipCatalog.Find(className);
            var image = preferImage ? ShipCatalog.Image(ship) : null;
            bool holo = _holo.Load(image == null && ship != null ? ship.holoName : null);
            if (!holo && image == null) image = ShipCatalog.Image(ship);
            var facts = new List<string>();
            if (_withFacts && ship != null)
            {
                if (!string.IsNullOrEmpty(ship.role)) facts.Add($"Rol: {ship.role}");
                if (!string.IsNullOrEmpty(ship.size)) facts.Add($"Tamaño: {ship.size}");
                if (ship.crew > 0) facts.Add($"Tripulación: {ship.crew}");
                if (ship.cargoScu > 0) facts.Add($"Capacidad de carga: {ship.cargoScu} SCU");
            }
            var notes = _withFacts && ship != null ? ship.notes : null;

            Ui.Set(_facts, string.Join(" · ", facts));
            Ui.Show(_facts, facts.Count > 0);
            Ui.Set(_notes, notes ?? "");
            Ui.Show(_notes, !string.IsNullOrEmpty(notes));
            _image.style.backgroundImage = image != null ? new StyleBackground(image) : new StyleBackground(StyleKeyword.None);
            // Sin holo ni imagen: un recuadro que lo dice, en vez de esconder la nave
            bool art = holo || image != null;
            Ui.Set(_noArt, Loc.T("Sin imagen ni holograma para esta nave"));
            Ui.Show(_noArt, !art);
            Ui.Show(_image, true);
            Ui.Show(_root, art || className != null);
        }
    }
}
