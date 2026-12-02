using System;

namespace RevitMCPCommandSet.Services
{
    /// <summary>
    /// Lado de lectura del fix de la debilidad #10 del FODA de Solken
    /// (2026-11-06, ver plugin/Core/ModalDialogWatcher.cs para el detalle
    /// completo del problema y por que se comparte estado via
    /// AppDomain.CurrentDomain en vez de un campo estatico normal).
    ///
    /// Esta clase vive en RevitMCPCommandSet (no en RevitMCPPlugin) a
    /// proposito: es el proyecto que compila para TODAS las versiones de
    /// Revit (R20-R27) usando codigo propio, nunca el paquete NuGet cerrado
    /// RevitMCPSDK -- a diferencia de ExternalEventCommandBase, que para
    /// R20-R26 viene de ese paquete y no se puede editar. Por eso el fix no
    /// toca RaiseAndWaitForCompletion: cada Command ya llama esa funcion
    /// directamente, asi que basta con envolver su "throw new
    /// TimeoutException(...)" existente para que, cuando el timeout
    /// coincide con un dialogo modal abierto, el mensaje lo diga
    /// explicitamente en vez de reportar un timeout generico.
    ///
    /// Primera version (2026-11-06, antes de probar en vivo): solo
    /// reportaba el dialogo si aparecia DESPUES de que el comando disparara
    /// su ExternalEvent. Prueba en vivo el mismo dia demostro que esa logica
    /// estaba al reves -- el caso real y mas comun es que el usuario YA
    /// tenia un dialogo abierto (ej. "Limpiar elementos no utilizados",
    /// un aviso de supresion con dependencias) ANTES de pedirle algo a
    /// Solken, no que el dialogo aparezca durante la espera del comando.
    /// Fix: en vez de comparar el orden exacto contra raisedAtUtc, se
    /// reporta cualquier dialogo visto dentro de una ventana de antigüedad
    /// razonable, y el estado se limpia explicitamente despues de cada
    /// Execute() exitoso (ver ModalDialogWatcher.ClearLastDialog(), llamado
    /// desde CommandExecutor.cs/SocketService.cs) para que un dialogo ya
    /// cerrado no quede "fantasma" explicando un timeout futuro de otra
    /// causa.
    /// </summary>
    public static class ModalDialogAwareness
    {
        private const string LastDialogIdKey = "Solken.LastModalDialog.Id";
        private const string LastDialogShownAtUtcTicksKey = "Solken.LastModalDialog.ShownAtUtcTicks";

        // Generoso a proposito: un dialogo real puede quedar abierto varios
        // minutos mientras el usuario decide que hacer (ej. revisando una
        // lista de 793 elementos a suprimir antes de confirmar o cancelar).
        private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

        /// <summary>
        /// Si Revit mostro un cuadro de dialogo modal hace poco (dentro de
        /// <see cref="MaxAge"/>) y ningun comando ha terminado con exito
        /// desde entonces, devuelve un mensaje claro para usarlo en vez del
        /// TimeoutException generico. Si no hay ningun dialogo reciente,
        /// devuelve null -- en ese caso el timeout tiene otra causa y el
        /// mensaje original del comando sigue siendo el correcto.
        /// </summary>
        public static string DescribeIfBlocking(DateTime raisedAtUtc)
        {
            string dialogId = AppDomain.CurrentDomain.GetData(LastDialogIdKey) as string;
            object ticksObj = AppDomain.CurrentDomain.GetData(LastDialogShownAtUtcTicksKey);

            if (string.IsNullOrEmpty(dialogId) || !(ticksObj is long ticks))
            {
                return null;
            }

            DateTime shownAtUtc = new DateTime(ticks, DateTimeKind.Utc);
            TimeSpan age = DateTime.UtcNow - shownAtUtc;
            if (age > MaxAge)
            {
                return null;
            }

            return $"Revit tiene un cuadro de dialogo modal abierto (\"{dialogId}\", mostrado a las " +
                   $"{shownAtUtc:HH:mm:ss} UTC) que esta bloqueando TODA la conexion MCP, no solo este " +
                   "comando. Cierra ese dialogo en Revit y vuelve a intentar.";
        }
    }
}
