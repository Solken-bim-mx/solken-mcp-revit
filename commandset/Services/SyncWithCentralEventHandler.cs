using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPSDK.API.Interfaces;
using RevitMCPCommandSet.Models.Common;
using System;
using System.Threading;

namespace RevitMCPCommandSet.Services
{
    /// <summary>
    /// Handler para sync_with_central: guarda el modelo (Save) si es local,
    /// o sincroniza con el central (SynchronizeWithCentral) si es workshared.
    ///
    /// Agregado 2026-12-02 (prioridad #3 del backlog de herramientas de
    /// Revit): Solken no tenía ninguna forma de persistir sus propios
    /// cambios más allá de la sesión local del usuario. Ver comentario en
    /// SyncWithCentralSettings.cs para el detalle del hallazgo.
    ///
    /// Importante: esta operación puede tardar bastante (varios minutos en
    /// modelos grandes con muchos worksets) -- el timeout de espera que usa
    /// el Command que invoca este handler debe ser generoso (ver
    /// SyncWithCentralCommand.cs), y por protocolo de Solken esta escritura
    /// SOLO debe dispararse cuando Carlos la pide explícitamente, nunca de
    /// forma rutinaria o automática.
    /// </summary>
    public class SyncWithCentralEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        private UIApplication uiApp;
        private Document doc => uiApp.ActiveUIDocument.Document;

        private readonly ManualResetEvent _resetEvent = new ManualResetEvent(false);

        public SyncWithCentralSettings Settings { get; private set; }
        public AIResult<SyncWithCentralResultData> Result { get; private set; }

        public void SetParameters(SyncWithCentralSettings settings)
        {
            Settings = settings;
            _resetEvent.Reset();
        }

        public void Execute(UIApplication uiapp)
        {
            uiApp = uiapp;
            try
            {
                var settings = Settings ?? new SyncWithCentralSettings();
                bool wasWorkshared = doc.IsWorkshared;

                if (wasWorkshared)
                {
                    var relinquish = new RelinquishOptions(settings.ReleaseAllWorksets);

                    var transOpts = new TransactWithCentralOptions();
                    var syncOpts = new SynchronizeWithCentralOptions
                    {
                        Comment = string.IsNullOrWhiteSpace(settings.Comment)
                            ? "Sincronizado vía Solken (MCP)"
                            : settings.Comment,
                        Compact = settings.CompactCentralModel
                    };
                    syncOpts.SetRelinquishOptions(relinquish);

                    doc.SynchronizeWithCentral(transOpts, syncOpts);
                }
                else
                {
                    doc.Save(new SaveOptions());
                }

                Result = new AIResult<SyncWithCentralResultData>
                {
                    Success = true,
                    Message = wasWorkshared
                        ? "Modelo sincronizado con el central correctamente."
                        : "Modelo guardado correctamente (modelo local, no compartido -- no había central con el que sincronizar).",
                    Response = new SyncWithCentralResultData
                    {
                        WasWorkshared = wasWorkshared,
                        CentralPath = wasWorkshared ? GetCentralPathSafe() : string.Empty,
                        SyncedAtUtc = DateTime.UtcNow.ToString("o")
                    }
                };
            }
            catch (Exception ex)
            {
                Result = new AIResult<SyncWithCentralResultData>
                {
                    Success = false,
                    Message = $"Error al sincronizar/guardar el modelo: {ex.Message}"
                };
            }
            finally
            {
                TaskCompleted = true;
                _resetEvent.Set();
            }
        }

        /// <summary>
        /// Intenta resolver la ruta visible del modelo central. No lanza --
        /// un central en BIM 360/ACC (ModelPath en la nube) o cualquier
        /// error de resolución simplemente deja el campo vacío, ya que es
        /// informativo y no debe hacer fallar una sincronización que sí
        /// ocurrió correctamente.
        /// </summary>
        private string GetCentralPathSafe()
        {
            try
            {
                ModelPath centralPath = doc.GetWorksharingCentralModelPath();
                if (centralPath == null)
                    return string.Empty;

                return ModelPathUtils.ConvertModelPathToUserVisiblePath(centralPath);
            }
            catch
            {
                return string.Empty;
            }
        }

        // Flag de diagnostico interno; satisface IWaitableExternalEventHandler.
        public bool TaskCompleted { get; private set; }
        public bool WaitForCompletion(int timeoutMilliseconds = 10000)
        {
            _resetEvent.Reset();
            return _resetEvent.WaitOne(timeoutMilliseconds);
        }

        public string GetName()
        {
            return "Sincronizar con el central";
        }
    }
}
