using System.Collections.Generic;

namespace RevitMCPCommandSet.Models.Common
{
    public class DeleteParameterResultData
    {
        public string ParameterName { get; set; }

        /// <summary>"Full" o "NarrowCategories" -- el modo con que se ejecutó.</summary>
        public string Mode { get; set; }

        /// <summary>Categorías (nombre visible, ej. "Suelos") que estaban enlazadas ANTES de esta operación.</summary>
        public List<string> PreviousCategories { get; set; } = new List<string>();

        /// <summary>Categorías que quedaron enlazadas DESPUÉS. Vacío si Mode="Full".</summary>
        public List<string> RemainingCategories { get; set; } = new List<string>();

        public bool WasBound { get; set; }
    }
}
