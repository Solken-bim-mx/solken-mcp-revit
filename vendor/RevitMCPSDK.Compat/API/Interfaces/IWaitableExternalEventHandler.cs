using Autodesk.Revit.UI;

namespace RevitMCPSDK.API.Interfaces
{
    /// <summary>
    /// Extiende IExternalEventHandler de Revit para poder esperar (de forma
    /// sincrona, con timeout) a que el ExternalEvent termine de ejecutarse en
    /// el hilo de Revit antes de devolver el resultado al llamador MCP.
    /// </summary>
    public interface IWaitableExternalEventHandler : IExternalEventHandler
    {
        // Solo lectura: ningun llamador externo necesita ESCRIBIR este flag,
        // solo leerlo (y ni eso -- hoy nada fuera del propio handler lo
        // consulta). Declararlo con setter publico obligaba a los ~31
        // handlers de commandset/Services a exponer un setter publico
        // tambien, cuando la mayoria ya lo expone como `private set`
        // (valido para satisfacer un miembro de interfaz get-only) o de
        // plano no lo declaraba -- causa real de los 31 errores de
        // compilacion documentados en README.md bajo R27.
        bool TaskCompleted { get; }

        bool WaitForCompletion(int timeoutMilliseconds = 10000);
    }
}
