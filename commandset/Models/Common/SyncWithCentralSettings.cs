using Newtonsoft.Json;

namespace RevitMCPCommandSet.Models.Common
{
    /// <summary>
    /// Parámetros del comando sync_with_central (2026-12-02).
    ///
    /// Hallazgo que motivó esta tool: no existía ninguna forma de que Solken
    /// guardara/sincronizara el modelo de Revit con el central -- cualquier
    /// edición hecha vía MCP (operate_element, update_element_parameter, etc.)
    /// quedaba solo en la sesión local del usuario hasta que él mismo
    /// recordaba sincronizar manualmente. En un flujo con varios editores del
    /// mismo modelo central eso es una fuente directa de "se perdió mi
    /// cambio" / conflictos de workset no resueltos.
    ///
    /// Esta escritura es de las "quirúrgicas y cruzan sistemas" que el
    /// protocolo de Solken reserva para cuando Carlos la pida explícitamente
    /// -- nunca se debe disparar de forma rutinaria ni automática.
    /// </summary>
    public class SyncWithCentralSettings
    {
        /// <summary>
        /// Comentario que queda en el historial de sincronización central.
        /// Si viene vacío se usa un comentario por defecto.
        /// </summary>
        [JsonProperty("comment")]
        public string Comment { get; set; } = null;

        /// <summary>
        /// Si true, compacta el modelo central durante la sincronización
        /// (Compact Central Model). Operación más lenta -- úsese rara vez,
        /// no en cada sincronización.
        /// </summary>
        [JsonProperty("compactCentralModel")]
        public bool CompactCentralModel { get; set; } = false;

        /// <summary>
        /// Si true, libera (relinquish) todos los worksets, vistas, familias
        /// y elementos retenidos por esta sesión local al sincronizar --
        /// equivalente a marcar todas las casillas "Relinquish All" del
        /// diálogo de Synchronize With Central. Default true: Solken no
        /// debe quedarse reteniendo propiedad de elementos entre sesiones.
        /// </summary>
        [JsonProperty("releaseAllWorksets")]
        public bool ReleaseAllWorksets { get; set; } = true;
    }
}
