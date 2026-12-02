using System.Collections.Generic;

namespace RevitMCPCommandSet.Models.Structure
{
    /// <summary>
    /// Parámetros de entrada para get_schedule_data.
    /// </summary>
    public class ScheduleDataQuery
    {
        /// <summary>
        /// ElementId(s) de la(s) ViewSchedule a leer (obtenidos de
        /// get_project_views). Se puede pedir más de una tabla en la misma
        /// llamada.
        /// </summary>
        public List<int> ScheduleViewIds { get; set; } = new List<int>();

        /// <summary>
        /// Si es true (default), incluye la fila de encabezados (nombres de
        /// columna) como el primer elemento de "Headers". Si la tabla no
        /// tiene sección de encabezado separada, se omite sin error.
        /// </summary>
        public bool IncludeHeaders { get; set; } = true;

        /// <summary>
        /// Límite opcional de filas de cuerpo a devolver por tabla (para
        /// tablas muy largas). Null = todas las filas.
        /// </summary>
        public int? MaxRows { get; set; }
    }

    /// <summary>
    /// Resultado por cada tabla leída.
    /// </summary>
    public class ScheduleDataResult
    {
        public int ViewId { get; set; }
        public string ViewName { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }

        /// <summary>
        /// Nombres de columna, en orden, tal como el usuario los configuró en
        /// Revit. Se leen directo de ScheduleField.ColumnHeading (vía
        /// schedule.Definition), no de una celda de la tabla renderizada --
        /// la sección Header de TableData normalmente solo contiene el
        /// TÍTULO de la tabla (una celda fusionada en todo el ancho), no los
        /// nombres de columna, así que leerla como si fueran encabezados
        /// producía el título repetido en cada posición (bug encontrado y
        /// corregido 2026-11-06).
        /// </summary>
        public List<string> Headers { get; set; } = new List<string>();

        /// <summary>
        /// Filas del cuerpo de la tabla. Cada fila es un array de strings ya
        /// formateados tal como Revit los muestra (incluye totales/unidades
        /// cuando la tabla los formatea así) -- se lee con GetCellText, no
        /// con los valores crudos, para que coincida exactamente con lo que
        /// el usuario ve en pantalla.
        /// </summary>
        public List<List<string>> Rows { get; set; } = new List<List<string>>();

        /// <summary>
        /// Paralelo a "Rows": true si esa fila es un banner de total/pie de
        /// grupo (una sola celda de Revit fusionada en todo el ancho de la
        /// fila -- "a grand total row... or a footer row", según la
        /// documentación de la API) en vez de una fila de instancia real.
        /// Se detecta cuando la celda fusionada de la columna 0 cubre todas
        /// las columnas de la sección. Para esas filas, TODOS los valores en
        /// "Rows" salen idénticos (el mismo texto fusionado leído columna
        /// por columna) -- no es un error de lectura, es la fila de total
        /// real de Revit. Hallazgo y campo agregados 2026-11-06: antes estas
        /// filas se mezclaban sin distinción con las filas de instancia,
        /// repitiendo el mismo valor (p.ej. el conteo de elementos del
        /// grupo) en las 9 columnas, lo que podía confundirse con datos
        /// reales en un cruce automático.
        /// </summary>
        public List<bool> RowIsTotalBanner { get; set; } = new List<bool>();

        public int RowCount { get; set; }
    }
}
