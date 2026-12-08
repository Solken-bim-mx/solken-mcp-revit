using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPSDK.API.Base;
using RevitMCPCommandSet.Models.Common;
using RevitMCPCommandSet.Services;
using System;

namespace RevitMCPCommandSet.Commands
{
    /// <summary>
    /// Comando delete_parameter: quita el binding de un parámetro de proyecto
    /// del esquema del documento activo (inverso de create_parameter). Ver
    /// DeleteParameterSettings.cs y DeleteParameterEventHandler.cs para el
    /// detalle completo, incluyendo por qué NO es la herramienta correcta
    /// para "este campo no debería tener valor en estas instancias" -- para
    /// eso está update_element_parameter / batch_update_element_parameters.
    ///
    /// Timeout de 20000 ms, igual que create_parameter -- operación de
    /// esquema (ParameterBindings).
    /// </summary>
    public class DeleteParameterCommand : ExternalEventCommandBase
    {
        private DeleteParameterEventHandler _handler => (DeleteParameterEventHandler)Handler;
        public override string CommandName => "delete_parameter";

        public DeleteParameterCommand(UIApplication uiApp)
            : base(new DeleteParameterEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                DeleteParameterSettings settings = parameters != null && parameters["data"] != null
                    ? parameters["data"].ToObject<DeleteParameterSettings>()
                    : new DeleteParameterSettings();

                string validationError = settings.Validate();
                if (validationError != null)
                    throw new ArgumentException(validationError);

                _handler.SetParameters(settings);
                DateTime __raisedAtUtc = DateTime.UtcNow;
                if (RaiseAndWaitForCompletion(20000))
                {
                    return _handler.Result;
                }
                else
                {
                    throw new TimeoutException(RevitMCPCommandSet.Services.ModalDialogAwareness.DescribeIfBlocking(__raisedAtUtc) ?? "La eliminación del parámetro excedió el tiempo de espera (20 s).");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Error al eliminar el parámetro: {ex.Message}");
            }
        }
    }
}
