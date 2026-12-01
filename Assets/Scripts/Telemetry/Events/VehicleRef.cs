using System;
using System.Collections.Generic;

namespace SCTelemetry.Telemetry
{
    /// <summary>
    /// Referencia a una entidad de nave tal como aparece en el log: 'RSI_Galaxy_939514380714' [939514380714].
    /// </summary>
    public sealed class VehicleRef : IEquatable<VehicleRef>
    {
        /// <summary>Nombre de entidad completo, p. ej. "RSI_Galaxy_939514380714".</summary>
        public string EntityName { get; }
        /// <summary>Id de entidad (GEID), 0 si no se conoce.</summary>
        public long EntityId { get; }
        /// <summary>Clase sin el sufijo numérico, p. ej. "RSI_Galaxy".</summary>
        public string ClassName { get; }
        /// <summary>Código de fabricante, p. ej. "RSI", "DRAK".</summary>
        public string ManufacturerCode { get; }
        /// <summary>Nombre legible del fabricante si se conoce; si no, el código.</summary>
        public string ManufacturerName =>
            ManufacturerCode != null && Manufacturers.TryGetValue(ManufacturerCode, out var n) ? n : ManufacturerCode;
        /// <summary>Modelo sin fabricante, con espacios: "Constellation Mk5 Centaurus".</summary>
        public string ModelName { get; }

        public VehicleRef(string entityName, long entityId, string className = null)
        {
            EntityName = entityName ?? string.Empty;
            EntityId = entityId;
            ClassName = className ?? StripNumericSuffix(EntityName);

            int us = ClassName.IndexOf('_');
            ManufacturerCode = us > 0 ? ClassName.Substring(0, us) : null;
            ModelName = (us > 0 ? ClassName.Substring(us + 1) : ClassName).Replace('_', ' ');
        }

        public static VehicleRef Parse(string entityName, string entityId, string className = null)
        {
            long.TryParse(entityId, out var id);
            return new VehicleRef(entityName?.Trim(), id, className);
        }

        public static string StripNumericSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? string.Empty;
            int us = name.LastIndexOf('_');
            if (us <= 0 || us == name.Length - 1) return name;
            for (int i = us + 1; i < name.Length; i++)
                if (name[i] < '0' || name[i] > '9')
                    return name;
            return name.Substring(0, us);
        }

        public static readonly IReadOnlyDictionary<string, string> Manufacturers = new Dictionary<string, string>
        {
            { "AEGS", "Aegis Dynamics" }, { "ANVL", "Anvil Aerospace" }, { "AOPOA", "Aopoa" },
            { "ARGO", "Argo Astronautics" }, { "BANU", "Banu" }, { "CNOU", "Consolidated Outland" },
            { "CRUS", "Crusader Industries" }, { "DRAK", "Drake Interplanetary" }, { "ESPR", "Esperia" },
            { "GAMA", "Gatac Manufacture" }, { "GLSN", "Gallenson Tactical" }, { "GRIN", "Greycat Industrial" },
            { "KRIG", "Kruger Intergalactic" }, { "MISC", "MISC" }, { "MRAI", "Mirai" },
            { "ORIG", "Origin Jumpworks" }, { "RSI", "Roberts Space Industries" }, { "TMBL", "Tumbril" },
            { "VNCL", "Vanduul" }, { "XIAN", "Aopoa" }, { "XNAA", "Aopoa" },
        };

        public bool Equals(VehicleRef other) =>
            other != null && (EntityId != 0 ? EntityId == other.EntityId : EntityName == other.EntityName);

        public override bool Equals(object obj) => Equals(obj as VehicleRef);
        public override int GetHashCode() => EntityId != 0 ? EntityId.GetHashCode() : EntityName.GetHashCode();
        public override string ToString() => $"{ClassName} [{EntityId}]";
    }
}
