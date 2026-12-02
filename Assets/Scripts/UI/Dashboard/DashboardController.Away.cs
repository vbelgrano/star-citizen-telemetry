using System;
using SCTelemetry.Telemetry.Localization;
using SCTelemetry.Telemetry.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCTelemetry.UI.Dashboard
{
    /// <summary>Aviso "mientras no mirabas": al volver a la app tras un rato fuera, lo importante que ha pasado.</summary>
    public sealed partial class DashboardController
    {
        private const double AwayMinSeconds = 45, AwayShowSeconds = 90;
        private VisualElement _awayBanner;
        private Label _awayText;
        private bool _awayWasFocused = true;
        private DateTime _awayBlurUtc;
        private float _awayHideAt;

        private void BuildAway()
        {
            _awayBanner = _root.Q("away-banner");
            _awayText = _root.Q<Label>("away-text");
            if (_awayBanner == null || _awayText == null) return;
            _awayText.enableRichText = false;
            var close = _root.Q<Button>("away-close");
            if (close != null) close.clicked += HideAway;
            _awayBanner.style.display = DisplayStyle.None;
            _awayWasFocused = Application.isFocused;
        }

        private void HideAway()
        {
            if (_awayBanner != null) _awayBanner.style.display = DisplayStyle.None;
            _awayHideAt = 0;
        }

        private void TickAway(float now)
        {
            if (_awayBanner == null) return;
            bool focused = Application.isFocused;
            if (_awayWasFocused && !focused) _awayBlurUtc = DateTime.UtcNow;
            else if (!_awayWasFocused && focused) ShowAwaySummary();
            _awayWasFocused = focused;
            if (_awayHideAt > 0 && now >= _awayHideAt) HideAway();
        }

        private void ShowAwaySummary()
        {
            var away = DateTime.UtcNow - _awayBlurUtc;
            if (away.TotalSeconds < AwayMinSeconds || _hub?.State == null) return;
            var lines = AwayDigest.Build(_hub.State.Timeline, _awayBlurUtc);
            if (lines.Count == 0) return;
            var sb = new System.Text.StringBuilder(Loc.T($"Mientras no mirabas (hace {Duration(away)}):"));
            foreach (var l in lines) sb.Append("\n· ").Append(Loc.T(l));
            _awayText.text = sb.ToString();
            _awayBanner.style.display = DisplayStyle.Flex;
            _awayHideAt = Time.unscaledTime + (float)AwayShowSeconds;
        }
    }
}
