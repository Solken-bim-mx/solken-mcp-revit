namespace RevitMCPCommandSet.Models.Common
{
    /// <summary>
    /// Datos devueltos por sync_with_central, dentro de AIResult.Response.
    /// </summary>
    public class SyncWithCentralResultData
    {
        /// <summary>
        /// true si el documento es un modelo compartido (workshared/central)
        /// y por lo tanto se ejecutó SynchronizeWithCentral; false si solo
        /// era un modelo local y se hizo un Save() normal.
        /// </summary>
        public bool WasWorkshared { get; set; }

        /// <summary>
        /// Ruta visible del modelo central (vacía si WasWorkshared es false
        /// o si la ruta no pudo resolverse, p. ej. central en BIM 360/ACC).
        /// </summary>
        public string CentralPath { get; set; } = string.Empty;

        /// <summary>
        /// Momento (UTC, ISO 8601) en que terminó la sincronización/guardado.
        /// </summary>
        public string SyncedAtUtc { get; set; } = string.Empty;
    }
}
