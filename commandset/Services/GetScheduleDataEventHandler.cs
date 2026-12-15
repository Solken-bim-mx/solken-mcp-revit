using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPSDK.API.Interfaces;
using RevitMCPCommandSet.Models.Common;
using RevitMCPCommandSet.Models.Structure;
using System;
using System.Collections.Generic;
using System.Threading;

namespace RevitMCPCommandSet.Services
{
    /// <summary>
    /// Handler para get_schedule_data: extrae encabezados y filas del cuerpo
    /// de una o varias ViewSchedule (tablas de planificación y cantidades)
    /// vía ViewSchedule.GetTableData(), sin necesitar que la tabla esté
    /// activa en pantalla ni que el usuario cambie de vista.
    ///
    /// LIMITACIÓN CONOCIDA, RESUELTA 2026-11-06: en filas de instancia
    /// individual (no fusionadas), las columnas de parámetro COMPARTIDO
    /// (Clave OPUS, Avance, Estado, Frente, Intersección, Resistencia,
    /// Nivel) devolvían "" pese a que Revit sí muestra su texto en pantalla.
    /// Causa raíz real, confirmada contra la documentación oficial de la API
    /// (revitapidocs.com): TableSectionData.GetCellText(row, col) SOLO
    /// devuelve texto si el tipo de celda es CellType.Text,
    /// CellType.ParameterText o CellType.CustomField -- para cualquier otro
    /// tipo, la API devuelve "" por diseño, no por un problema de caché.
    /// Las dos hipótesis descartadas en la investigación previa (caché sin
    /// refrescar, tabla no activa) nunca iban a arreglar esto porque el
    /// problema no era de refresco ni de visibilidad.
    ///
    /// El propio método trae la solución documentada en sus "Remarks":
    /// "For standard view schedules, to read the formatted text of the cell
    /// regardless of cell type, use GetCellText(SectionType, Int32, Int32)."
    /// Ese es un método de TableView (clase base de ViewSchedule), no de
    /// TableSectionData -- se invoca como schedule.GetCellText(sectionType,
    /// row, col) y sí resuelve el texto sin importar el CellType real.
    ///
    /// DOS HALLAZGOS ADICIONALES, RESUELTOS 2026-11-06, visibles recién
    /// ahora que el fix de arriba deja leer datos reales de instancia:
    ///
    /// 1) Encabezados incorrectos: la sección Header de TableData normalmente
    ///    solo contiene el TÍTULO de la tabla (una celda fusionada en todo
    ///    el ancho) -- leerla como si fueran nombres de columna repetía el
    ///    título en cada posición. Los nombres de columna reales viven en
    ///    ScheduleField.ColumnHeading, vía schedule.Definition -- se leen de
    ///    ahí directamente, sin pasar por ninguna celda de tabla.
    ///
    /// 2) Filas de total/pie de grupo mezcladas con filas de instancia:
    ///    primer intento (descartado tras prueba real) -- se asumió que Revit
    ///    representa una fila de total como una sola celda fusionada en todo
    ///    el ancho; GetMergedCell(fila, 0) nunca marcó esas filas como
    ///    fusionadas, así que esa hipótesis era incorrecta. Prueba en vivo
    ///    contra la tabla real mostró el patrón correcto: en la fila de total
    ///    de un grupo, TODAS las columnas de texto quedan en el mismo valor
    ///    (el conteo de elementos del grupo, p.ej. "2"), mientras la columna
    ///    numérica (Volumen) sí trae la suma real del grupo -- son celdas
    ///    independientes, no una sola celda fusionada. Se detecta por
    ///    heurística: si todas las columnas de texto (todas menos la
    ///    última, que se asume numérica/cantidad) comparten el mismo valor
    ///    no vacío, se marca RowIsTotalBanner=true. No es infalible (una
    ///    fila de instancia real con columnas de texto coincidentes por
    ///    casualidad podría marcarse igual), pero es el criterio disponible
    ///    sin exponer la estructura de agrupación completa del esquema.
    ///
    /// Complementa get_project_views: esa herramienta enumera QUÉ tablas
    /// existen; esta lee su CONTENIDO real (filas de cantidades).
    /// </summary>
    public class GetScheduleDataEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        private UIApplication uiApp;
        private Document doc => uiApp.ActiveUIDocument.Document;

        private readonly ManualResetEvent _resetEvent = new ManualResetEvent(false);

        public ScheduleDataQuery Query { get; private set; }
        public AIResult<List<ScheduleDataResult>> Result { get; private set; }

        public void SetParameters(ScheduleDataQuery query)
        {
            Query = query;
            _resetEvent.Reset();
        }

        public void Execute(UIApplication uiapp)
        {
            uiApp = uiapp;
            try
            {
                var query = Query ?? new ScheduleDataQuery();
                var results = new List<ScheduleDataResult>();

                if (query.ScheduleViewIds == null || query.ScheduleViewIds.Count == 0)
                {
                    throw new ArgumentException("Debe indicar al menos un scheduleViewId a leer.");
                }

                foreach (int idInt in query.ScheduleViewIds)
                {
                    var itemResult = new ScheduleDataResult { ViewId = idInt };

                    try
                    {
                        ElementId viewId = new ElementId(idInt);
                        Element el = doc.GetElement(viewId);
                        ViewSchedule schedule = el as ViewSchedule;

                        if (schedule == null)
                        {
                            itemResult.Success = false;
                            itemResult.ErrorMessage = "El elemento no existe o no es una ViewSchedule.";
                            results.Add(itemResult);
                            continue;
                        }

                        itemResult.ViewName = schedule.Name;

                        try
                        {
                            schedule.RefreshData();
                        }
                        catch
                        {
                            // Si el refresh falla (p.ej. API más vieja sin este
                            // método, o la tabla no lo necesita), seguimos con
                            // los datos ya cacheados -- no es un error fatal.
                        }

                        TableData tableData = schedule.GetTableData();

                        // Encabezados: se leen de ScheduleField.ColumnHeading
                        // (schedule.Definition), NO de la sección Header de
                        // la tabla renderizada -- esa sección normalmente solo
                        // trae el título (ver comentario de la clase, hallazgo
                        // 2026-11-06). Se respeta el orden de columnas visible
                        // (se saltan los campos ocultos, que no generan
                        // columna en el cuerpo).
                        if (query.IncludeHeaders)
                        {
                            try
                            {
                                ScheduleDefinition definition = schedule.Definition;
                                IList<ScheduleFieldId> fieldOrder = definition.GetFieldOrder();
                                foreach (ScheduleFieldId fieldId in fieldOrder)
                                {
                                    ScheduleField field = definition.GetField(fieldId);
                                    if (field == null || field.IsHidden) continue;

                                    string heading = field.ColumnHeading;
                                    itemResult.Headers.Add(
                                        string.IsNullOrEmpty(heading) ? field.GetName() : heading);
                                }
                            }
                            catch
                            {
                                // Sin definición de campos accesible -- se omite,
                                // no es un error de la consulta.
                            }
                        }

                        TableSectionData bodySection =
                            tableData.GetSectionData(SectionType.Body);

                        if (bodySection != null)
                        {
                            int rowLimit = query.MaxRows.HasValue
                                ? Math.Min(query.MaxRows.Value, bodySection.NumberOfRows)
                                : bodySection.NumberOfRows;

                            // Bug de celdas fusionadas (arreglado 2026-11-02) +
                            // bug de CellType en filas de instancia individual
                            // (arreglado 2026-11-06, ver comentario de la clase)
                            // -- ambos resueltos en GetEffectiveCellText.
                            for (int r = 0; r < rowLimit; r++)
                            {
                                var row = new List<string>();
                                for (int c = 0; c < bodySection.NumberOfColumns; c++)
                                {
                                    row.Add(GetEffectiveCellText(
                                        schedule, bodySection, SectionType.Body, r, c));
                                }

                                // Fila que duplica literalmente los encabezados
                                // (observado en vivo 2026-11-06: algunas tablas
                                // repiten los nombres de columna como primera
                                // fila del cuerpo, además de los encabezados ya
                                // leídos arriba vía ScheduleField.ColumnHeading)
                                // -- se omite para no duplicarla como si fuera
                                // una fila de instancia.
                                if (query.IncludeHeaders && itemResult.Headers.Count > 0 &&
                                    RowEqualsHeaders(row, itemResult.Headers))
                                {
                                    continue;
                                }

                                itemResult.Rows.Add(row);
                                itemResult.RowIsTotalBanner.Add(LooksLikeTotalRow(row));
                            }
                        }

                        itemResult.RowCount = itemResult.Rows.Count;
                        itemResult.Success = true;
                    }
                    catch (Exception exItem)
                    {
                        itemResult.Success = false;
                        itemResult.ErrorMessage = exItem.Message;
                    }

                    results.Add(itemResult);
                }

                Result = new AIResult<List<ScheduleDataResult>>
                {
                    Success = true,
                    Message = $"Se leyeron {results.Count} tabla(s), " +
                              $"{results.FindAll(r => r.Success).Count} exitosamente.",
                    Response = results
                };
            }
            catch (Exception ex)
            {
                Result = new AIResult<List<ScheduleDataResult>>
                {
                    Success = false,
                    Message = $"Error al leer datos de tablas: {ex.Message}"
                };
            }
            finally
            {
                TaskCompleted = true;
                _resetEvent.Set();
            }
        }

        /// <summary>
        /// Lee el texto real de una celda, resolviendo dos problemas a la vez:
        ///
        /// 1) Celdas fusionadas (filas de grupo/banner): se redirige a la
        ///    celda superior-izquierda del grupo vía
        ///    TableSectionData.GetMergedCell(row, col) -- para una celda no
        ///    fusionada, la región es ella misma, así que esta redirección es
        ///    correcta en ambos casos sin necesitar una rama aparte.
        ///
        /// 2) Celdas de instancia individual con CellType distinto de Text/
        ///    ParameterText/CustomField (el caso que antes devolvía "" para
        ///    columnas de parámetro compartido): en vez de
        ///    TableSectionData.GetCellText(row, col) -- limitado a esos 3
        ///    tipos por diseño de la API -- se usa
        ///    ViewSchedule.GetCellText(SectionType, row, col), documentado
        ///    por Autodesk como la forma correcta de leer "el texto formateado
        ///    de la celda sin importar su tipo" en una vista de planificación
        ///    estándar.
        /// </summary>
        private static string GetEffectiveCellText(
            ViewSchedule schedule, TableSectionData section, SectionType sectionType,
            int row, int col)
        {
            int effectiveRow = row;
            int effectiveCol = col;

            try
            {
                TableMergedCell merged = section.GetMergedCell(row, col);
                effectiveRow = merged.Top;
                effectiveCol = merged.Left;
            }
            catch
            {
                // Si la API de fusión falla por algún motivo, seguimos con
                // la celda original -- no perder la lectura entera por esto.
            }

            try
            {
                return schedule.GetCellText(sectionType, effectiveRow, effectiveCol);
            }
            catch
            {
                // Último recurso: el método anterior, por si GetCellText de
                // ViewSchedule no aplica a este tipo de sección en particular.
                return section.GetCellText(effectiveRow, effectiveCol);
            }
        }

        /// <summary>
        /// True si "row" tiene el mismo texto, columna por columna, que
        /// "headers" -- usado para descartar una fila del cuerpo que resultó
        /// ser una repetición de los encabezados (ver comentario de la clase,
        /// hallazgo 2026-11-06).
        /// </summary>
        private static bool RowEqualsHeaders(List<string> row, List<string> headers)
        {
            if (row.Count != headers.Count) return false;
            for (int i = 0; i < row.Count; i++)
            {
                if (!string.Equals(row[i], headers[i], StringComparison.Ordinal))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Heurística para detectar una fila de total/pie de grupo (ver
        /// comentario de la clase, hallazgo 2026-11-06): se asume que la
        /// última columna es numérica/cantidad (p.ej. Volumen) y se excluye;
        /// si todas las columnas restantes comparten el mismo valor no vacío,
        /// es señal de una fila de total, no de instancia real.
        /// </summary>
        private static bool LooksLikeTotalRow(List<string> row)
        {
            if (row.Count < 2) return false;

            string firstValue = null;
            for (int i = 0; i < row.Count - 1; i++)
            {
                string value = row[i];
                if (string.IsNullOrEmpty(value)) return false;

                if (firstValue == null)
                {
                    firstValue = value;
                }
                else if (!string.Equals(value, firstValue, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return firstValue != null;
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
            return "Leer datos de tabla de planificación";
        }
    }
}
