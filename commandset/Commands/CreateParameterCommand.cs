using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPSDK.API.Base;
using RevitMCPCommandSet.Models.Common;
using RevitMCPCommandSet.Services;
using System;

namespace RevitMCPCommandSet.Commands
{
    /// <summary>
    /// Comando create_parameter: crea (o reutiliza) un parámetro compartido
    /// y lo enlaza a una o varias categorías del proyecto activo, como
    /// parámetro de instancia o de tipo. Ver CreateParameterSettings.cs y
    /// CreateParameterEventHandler.cs para el detalle completo.
    ///
    /// Timeout de 20000 ms -- operación de esquema (ParameterBindings), no
    /// debería tardar más que una escritura normal de parámetro.
    /// </summary>
    public class CreateParameterCommand : ExternalEventCommandBase
    {
        private CreateParameterEventHandler _handler => (CreateParameterEventHandler)Handler;
        public override string CommandName => "create_parameter";

        public CreateParameterCommand(UIApplication uiApp)
            : base(new CreateParameterEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                CreateParameterSettings settings = parameters != null && parameters["data"] != null
                    ? parameters["data"].ToObject<CreateParameterSettings>()
                    : new CreateParameterSettings();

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
                    throw new TimeoutException(RevitMCPCommandSet.Services.ModalDialogAwareness.DescribeIfBlocking(__raisedAtUtc) ?? "La creación del parámetro excedió el tiempo de espera (20 s).");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"Error al crear/enlazar el parámetro: {ex.Message}");
            }
        }
    }
}
