using System;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace revit_mcp_plugin.Core
{
    /// <summary>
    /// Resuelve la debilidad #10 del FODA de Solken (2026-11-06): un cuadro de
    /// dialogo modal abierto en Revit bloquea el hilo principal de la
    /// aplicacion por completo, no solo el comando MCP en curso -- por lo que
    /// CUALQUIER comando (incluso uno sin relacion con el que abrio el
    /// dialogo) hace timeout mientras el dialogo este abierto, y el error que
    /// se reportaba hasta ahora era un TimeoutException generico, facil de
    /// confundir con un bug de codigo nuevo.
    ///
    /// Esta clase se suscribe UNA VEZ, en Application.OnStartup, al evento
    /// UIControlledApplication.DialogBoxShowing (disponible para
    /// aplicaciones externas desde el arranque, sin necesitar un
    /// UIApplication todavia activo) y guarda el ultimo dialogo visto en
    /// AppDomain.CurrentDomain.SetData/GetData.
    ///
    /// Se usa AppDomain.CurrentDomain en vez de un campo static normal
    /// porque RevitMCPPlugin y RevitMCPCommandSet son dos .addin
    /// independientes (dos ensamblados .dll distintos, sin referencia de
    /// proyecto entre ellos) que de todas formas se cargan en el MISMO
    /// proceso de Revit -- AppDomain.CurrentDomain es el unico punto de
    /// datos realmente compartido entre ambos sin tener que acoplar los dos
    /// proyectos. El lado de lectura vive en
    /// commandset/Services/ModalDialogAwareness.cs, que solo conoce las
    /// mismas dos claves de texto, no esta clase.
    /// </summary>
    public static class ModalDialogWatcher
    {
        public const string LastDialogIdKey = "Solken.LastModalDialog.Id";
        public const string LastDialogShownAtUtcTicksKey = "Solken.LastModalDialog.ShownAtUtcTicks";

        private static bool _subscribed;

        /// <summary>
        /// Suscribe el watcher al evento DialogBoxShowing. Idempotente --
        /// llamarlo mas de una vez (por ejemplo si Revit MCP se "apaga y
        /// enciende" con el boton del ribbon) no duplica la suscripcion.
        /// </summary>
        public static void Subscribe(UIControlledApplication application)
        {
            if (_subscribed || application == null)
            {
                return;
            }

            try
            {
                application.DialogBoxShowing += OnDialogBoxShowing;
                _subscribed = true;
            }
            catch
            {
                // Si por alguna razon esta version de Revit no expone el
                // evento, Solken sigue funcionando igual que antes -- solo
                // sin el diagnostico extra de dialogos modales.
            }
        }

        /// <summary>
        /// Se llama despues de que un comando MCP termina con exito (ver
        /// CommandExecutor.cs / SocketService.cs). Si el hilo de Revit
        /// respondio, cualquier dialogo que estuvieramos seniando como
        /// "visto hace poco" ya no puede estar bloqueando nada -- se limpia
        /// para no arrastrar un falso positivo en el siguiente timeout real
        /// (de otra causa) que ocurra despues.
        /// </summary>
        public static void ClearLastDialog()
        {
            AppDomain.CurrentDomain.SetData(LastDialogIdKey, null);
            AppDomain.CurrentDomain.SetData(LastDialogShownAtUtcTicksKey, null);
        }

        private static void OnDialogBoxShowing(object sender, DialogBoxShowingEventArgs e)
        {
            string description = DescribeDialog(e);

            AppDomain.CurrentDomain.SetData(LastDialogIdKey, description);
            AppDomain.CurrentDomain.SetData(LastDialogShownAtUtcTicksKey, DateTime.UtcNow.Ticks);
        }

        private static string DescribeDialog(DialogBoxShowingEventArgs e)
        {
            if (e is TaskDialogShowingEventArgs taskDialog)
            {
                string message = taskDialog.Message;
                return string.IsNullOrWhiteSpace(message)
                    ? taskDialog.DialogId
                    : $"{taskDialog.DialogId}: {message}";
            }

            if (e is MessageBoxShowingEventArgs messageBox)
            {
                return string.IsNullOrWhiteSpace(messageBox.Message)
                    ? "Cuadro de mensaje de Revit"
                    : messageBox.Message;
            }

            return string.IsNullOrWhiteSpace(e?.DialogId) ? "Cuadro de dialogo de Revit" : e.DialogId;
        }
    }
}
