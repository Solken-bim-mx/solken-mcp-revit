using System.Collections.Generic;

namespace RevitMCPCommandSet.Models.Common
{
    /// <summary>
    /// Settings para delete_parameter: quita el binding de un parámetro de
    /// proyecto del esquema del documento activo (BindingMap /
    /// doc.ParameterBindings). Inverso de create_parameter.
    ///
    /// Agregado 2026-12-08 a pedido de Carlos, a raíz del hallazgo de los 4
    /// parámetros compartidos "de plantilla contratrabe" también enlazados a
    /// zapatas (misma categoría OST_Floors). IMPORTANTE: esto es una
    /// operación de ESQUEMA, no de datos de un elemento puntual -- afecta a
    /// TODAS las instancias/tipos de TODAS las categorías enlazadas a este
    /// parámetro, no solo a un eje/tramo/frente. Por protocolo de Solken,
    /// solo debe dispararse cuando el usuario lo pide explícitamente, nunca
    /// de forma rutinaria ni como solución por defecto a un valor mal
    /// capturado en ALGUNAS instancias -- para eso existen
    /// update_element_parameter / batch_update_element_parameters (vaciar el
    /// VALOR, no borrar el parámetro).
    ///
    /// Dos modos:
    ///   - Mode = "Full" (default): quita el binding por completo
    ///     (doc.ParameterBindings.Remove) -- el parámetro desaparece de TODAS
    ///     las categorías a las que estaba enlazado. Es la única forma real
    ///     de "borrar" un parámetro de proyecto vía la API de Revit.
    ///   - Mode = "NarrowCategories": re-enlaza (ReInsert) el mismo parámetro
    ///     solo a las categorías que NO estén en CategoriesToRemove, dejando
    ///     el resto intactas. Esto SOLO sirve cuando el parámetro está
    ///     enlazado a más de una categoría de Revit distinta (ej. Suelos +
    ///     Vigas) y se quiere dejar de verlo en una de ellas -- NO sirve para
    ///     distinguir entre dos "usos" de instancias dentro de LA MISMA
    ///     categoría (ej. zapatas vs. contratrabes, ambas OST_Floors): ahí el
    ///     binding es uno solo por categoría, y la única forma de diferenciar
    ///     es vaciar el VALOR en las instancias que no aplican, no tocar el
    ///     esquema.
    /// </summary>
    public class DeleteParameterSettings
    {
        /// <summary>Nombre EXACTO del parámetro, tal como aparece en Administrar → Parámetros del proyecto.</summary>
        public string ParameterName { get; set; }

        /// <summary>"Full" (default) o "NarrowCategories".</summary>
        public string Mode { get; set; } = "Full";

        /// <summary>Solo para Mode="NarrowCategories": BuiltInCategory a remover del binding (el resto se conserva), ej. ["OST_StructuralFraming"].</summary>
        public List<string> CategoriesToRemove { get; set; } = new List<string>();

        /// <summary>
        /// Confirmación explícita obligatoria -- debe venir en true. Operación
        /// de esquema del proyecto; no hay Undo vía API (solo el Undo de la
        /// UI de Revit, y solo si no se ha hecho sync/save todavía).
        /// </summary>
        public bool Confirm { get; set; } = false;

        public string Validate()
        {
            if (string.IsNullOrWhiteSpace(ParameterName))
                return "ParameterName es requerido.";

            string mode = (Mode ?? "Full").Trim();
            if (mode != "Full" && mode != "NarrowCategories")
                return "Mode debe ser 'Full' o 'NarrowCategories'.";

            if (mode == "NarrowCategories" && (CategoriesToRemove == null || CategoriesToRemove.Count == 0))
                return "Mode='NarrowCategories' requiere al menos una categoría en CategoriesToRemove.";

            if (!Confirm)
                return "Confirm debe ser true -- operación de esquema del proyecto, requiere confirmación explícita antes de llamarse.";

            return null;
        }
    }
}
