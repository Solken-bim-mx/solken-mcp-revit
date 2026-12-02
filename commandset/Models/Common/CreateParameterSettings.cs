using System.Collections.Generic;

namespace RevitMCPCommandSet.Models.Common
{
    /// <summary>
    /// Settings para create_parameter: crea (o reutiliza, si ya existe) un
    /// parámetro compartido y lo enlaza (binding) a una o varias categorías
    /// del proyecto activo, como parámetro de instancia o de tipo.
    ///
    /// Agregado 2026-12-02 -- Carlos preguntó si Solken podía crear
    /// parámetros nuevos; hasta ese momento el MCP solo podía escribir
    /// VALORES de parámetros ya existentes (update_element_parameter). Esta
    /// es una operación de ESQUEMA del proyecto (afecta a todas las
    /// instancias/tipos de las categorías dadas, no un elemento puntual),
    /// por eso el comando expuesto a Solken (ver SyncWithCentralCommand.cs
    /// para el patrón equivalente del lado OPUS/MCP) va con
    /// requires_approval: true en tool-registry.js.
    ///
    /// Importante sobre el archivo de parámetros compartidos: Revit necesita
    /// un archivo .txt de parámetros compartidos (no es opcional ni algo
    /// que se pueda evitar vía API) para poder generar el GUID del
    /// parámetro antes de enlazarlo. Este comando crea/reutiliza uno propio
    /// junto al modelo activo (ver CreateParameterEventHandler.EnsureSharedParameterFile) --
    /// en un modelo workshared, TODOS los que abran el modelo y vayan a usar
    /// este parámetro deben poder leer ese mismo archivo (o uno con el
    /// mismo GUID para ese nombre), o Revit no podrá resolverlo igual en
    /// cada sesión. Documentar esto en la skill del proyecto si se usa en
    /// colaboración real.
    /// </summary>
    public class CreateParameterSettings
    {
        /// <summary>Nombre exacto del parámetro a crear (o reutilizar si ya existe con ese nombre en el grupo).</summary>
        public string ParameterName { get; set; }

        /// <summary>
        /// Tipo de dato. Soportados: Text, Integer, Number, Length, Area,
        /// Volume, YesNo, Url, MultilineText. Default: Text.
        /// </summary>
        public string DataType { get; set; } = "Text";

        /// <summary>true = parámetro de INSTANCIA, false = parámetro de TIPO. Default: true.</summary>
        public bool IsInstance { get; set; } = true;

        /// <summary>
        /// BuiltInCategory de Revit a las que se enlaza el parámetro, ej.
        /// ["OST_StructuralFoundation", "OST_StructuralFraming"]. Al menos
        /// una es requerida.
        /// </summary>
        public List<string> Categories { get; set; } = new List<string>();

        /// <summary>Grupo del archivo de parámetros compartidos donde vive la definición. Default: "SOLKEN".</summary>
        public string GroupName { get; set; } = "SOLKEN";

        /// <summary>
        /// Grupo de la interfaz donde aparece en Revit (pestaña de
        /// propiedades). Soportados: PG_DATA, PG_TEXT, PG_IDENTITY_DATA,
        /// PG_GENERAL, PG_CONSTRUCTION, PG_GEOMETRY, PG_PHASING. Default: PG_DATA.
        /// </summary>
        public string ParameterGroup { get; set; } = "PG_DATA";

        public string Validate()
        {
            if (string.IsNullOrWhiteSpace(ParameterName))
                return "ParameterName es requerido.";
            if (Categories == null || Categories.Count == 0)
                return "Categories debe tener al menos una categoría (ej. 'OST_StructuralFoundation').";
            return null;
        }
    }
}
