using System.Text.RegularExpressions;

namespace SCTelemetry.Telemetry.State
{
    /// <summary>
    /// Distingue las compras que son inversión (vehículos y equipo de nave) del gasto corriente, a partir del nombre
    /// interno del objeto en el log. Los vehículos y el equipo de nave empiezan por el fabricante en MAYÚSCULAS
    /// ("DRAK_Vulture"); el equipo personal, en minúsculas ("behr_rifle_..."). Los misiles son munición: gasto corriente.
    /// </summary>
    public static class PurchaseKind
    {
        private static readonly Regex Investment = new Regex(
            @"^(?:(?:AEGS|ANVL|ARGO|BANU|CNOU|CRUS|DRAK|ESPR|GAMA|GLSN|GRIN|KRIG|MIRA|MISC|ORIG|RSI|TMBL|VNCL|XIAN|XNAA)_" +
            @"|[A-Z]{3,5}_\w*(?:Cannon|Repeater|Gatling|Scattergun|MassDriver)" +
            @"|(?:QDRV|JDRV|POWR|COOL|SHLD|RADR)_" +
            @"|Cargo_ShipMining_Pod)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static bool IsInvestment(string itemName) => itemName != null && Investment.IsMatch(itemName);
    }
}
