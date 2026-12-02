using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPSDK.API.Base;
using RevitMCPCommandSet.Models.Common;
using RevitMCPCommandSet.Services;
using System;

namespace RevitMCPCommandSet.Commands
{
    /// <summary>
    /// Comando sync_with_central: guarda (Save) el modelo local o lo
    /// sincroniza (SynchronizeWithCentral) si es workshared.
    ///
    /// Timeout de 180000 ms (3 min): SynchronizeWithCentral puede tardar
    /// bastante en modelos grandes con muchos worksets -- un timeout corto
    /// como el de las demás commands (10-15 s) produciría falsos timeouts
    /// mientras la sincronización sigue en curso en Revit.
    /// </summary>
    public class SyncWithCentralCommand : ExternalEventCommandBase
    {
        private SyncWithCentralEventHandler _handler => (SyncWithCentralEventHandler)Handler;
        public override string CommandName => "sync_with_central";

        public SyncWithCentralCommand(UIApplication uiApp)
            : base(new SyncWithCentralEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                SyncWithCentralSettings settings = parameters != null && parameters["data"] != null
                    ? parameters["data"].ToObject<SyncWithCentralSettings>()
                    : new SyncWithCentralSettings();

                _handler.SetParameters(settings);
                DateTime __raisedAtUtc = DateTime.UtcNow;
                if (RaiseAndWaitForCompletion(180000))
                {
                    return _handler.Result;
                }
                else
                {
                    throw new TimeoutException(RevitMCPCommandSet.Services.ModalDialogAwareness.DescribeIfBlocking(__raisedAtUtc) ?? "La sincronización con el central excedió el tiempo de espera (3 min). Verifica en Revit si sigue en curso o si quedó un diálogo bloqueando.");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Error al sincronizar/guardar el modelo: {ex.Message}");
            }
        }
    }
}
