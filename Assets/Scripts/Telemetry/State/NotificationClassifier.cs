using System;
using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.State
{
    public enum NotificationKind
    {
        Other,
        ContractAccepted, ContractComplete, ContractFailed, ContractShared, ContractNotAccepted,
        ObjectiveNew, ObjectiveComplete, ObjectiveWithdrawn, ObjectiveFailed,
        ArmisticeEnter, ArmisticeLeave,
        MonitoredEnter, MonitoredExit,
        RestrictedEnter, RestrictedLeave,
        Jurisdiction,
    }

    /// <summary>
    /// Clasifica los avisos del HUD por su título. Los textos dependen del idioma del juego:
    /// se incluyen los vistos en logs reales en inglés y español (los marcados "supuesto" no se han visto aún).
    /// </summary>
    public static class NotificationClassifier
    {
        private static readonly Regex JurisdictionEn = new Regex(@"^Entered (.+?) Jurisdiction$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex JurisdictionEs = new Regex(@"^Has entrado en la jurisdicci[oó]n de (.+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static NotificationKind Classify(string title, out string jurisdiction)
        {
            jurisdiction = null;
            string t = (title ?? string.Empty).Trim();
            if (t.Length == 0) return NotificationKind.Other;

            if (Is(t, "Contract Accepted", "Contrato aceptado")) return NotificationKind.ContractAccepted;
            if (Is(t, "Contract Complete", "Contrato completado")) return NotificationKind.ContractComplete;
            if (Is(t, "Contract Failed", "Contrato fallido" /* supuesto */)) return NotificationKind.ContractFailed;
            if (Is(t, "Contract Shared", "Contrato compartido")) return NotificationKind.ContractShared;
            if (Is(t, "Contract Not Accepted", "Contrato no aceptado" /* supuesto */)) return NotificationKind.ContractNotAccepted;
            if (Is(t, "New Objective", "Nuevo objetivo")) return NotificationKind.ObjectiveNew;
            if (Is(t, "Objective Complete", "Objetivo completado")) return NotificationKind.ObjectiveComplete;
            if (Is(t, "Objective Withdrawn", "Objetivo retirado" /* supuesto */)) return NotificationKind.ObjectiveWithdrawn;
            if (Is(t, "Objective Failed", "Objetivo fallido" /* supuesto */)) return NotificationKind.ObjectiveFailed;

            if (Starts(t, "Entering Armistice Zone", "Entrando a la Zona de Armisticio")) return NotificationKind.ArmisticeEnter;
            if (Starts(t, "Leaving Armistice Zone", "Saliendo de la Zona de Armisticio")) return NotificationKind.ArmisticeLeave;
            if (Starts(t, "Entered Monitored Space", "Espacio monitorizado entrando")) return NotificationKind.MonitoredEnter;
            if (Starts(t, "Exited Monitored Space", "Espacio monitorizado abandonando")) return NotificationKind.MonitoredExit;
            if (Starts(t, "Leaving Restricted Area", "Saliendo de la Zona Restringida")) return NotificationKind.RestrictedLeave;
            if (Is(t, "Restricted Area", "Area restringida") || Is(t, "Área restringida", "Zona restringida")) return NotificationKind.RestrictedEnter;

            var m = JurisdictionEn.Match(t);
            if (!m.Success) m = JurisdictionEs.Match(t);
            if (m.Success)
            {
                jurisdiction = m.Groups[1].Value.Trim();
                return NotificationKind.Jurisdiction;
            }
            return NotificationKind.Other;
        }

        // "Awarded 21875 aUEC" (visto en logs reales en inglés). El texto en español no se ha visto: se admiten
        // variantes probables ("supuesto").
        private static readonly Regex RewardRx = new Regex(
            @"^(?:Awarded|Otorgados?|Concedidos?|Recibidos?|Premio(?: de)?)\s+([\d.,]+)\s*aUEC$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Premio de misión en aUEC ("Awarded N aUEC"). Falso si el aviso no es un premio.</summary>
        public static bool TryParseReward(string title, out double amount)
        {
            amount = 0;
            var m = RewardRx.Match((title ?? string.Empty).Trim());
            if (!m.Success) return false;
            string digits = m.Groups[1].Value.Replace(".", "").Replace(",", "");
            return double.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out amount)
                   && amount > 0;
        }

        public static bool IsMission(NotificationKind k) => k >= NotificationKind.ContractAccepted && k <= NotificationKind.ObjectiveFailed;

        private static bool Is(string t, string en, string es) =>
            string.Equals(t, en, StringComparison.OrdinalIgnoreCase) || string.Equals(t, es, StringComparison.OrdinalIgnoreCase);

        private static bool Starts(string t, string en, string es) =>
            t.StartsWith(en, StringComparison.OrdinalIgnoreCase) || t.StartsWith(es, StringComparison.OrdinalIgnoreCase);
    }
}
