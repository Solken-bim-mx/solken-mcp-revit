using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPCommandSet.Models.Common;
using RevitMCPSDK.API.Interfaces;
using System;
using System.Collections.Generic;
using System.Threading;

namespace RevitMCPCommandSet.Services
{
    /// <summary>
    /// Handler para delete_parameter: quita el binding (enlace) de un
    /// parámetro de proyecto del esquema del documento activo -- el inverso
    /// de create_parameter. Ver DeleteParameterSettings.cs para el detalle
    /// completo de los dos modos (Full / NarrowCategories) y sus límites.
    ///
    /// Agregado 2026-12-08 a pedido de Carlos, a raíz del hallazgo de los 4
    /// parámetros compartidos "de plantilla contratrabe" enlazados también a
    /// zapatas (misma categoría OST_Floors). Para ESE caso puntual la
    /// herramienta correcta sigue siendo vaciar el VALOR en las instancias de
    /// zapata (update_element_parameter / batch_update_element_parameters),
    /// no borrar el parámetro del esquema -- borrar el binding aquí quitaría
    /// el campo de TODAS las instancias de OST_Floors, zapatas Y contratrabes
    /// por igual. Esta herramienta queda disponible para cuando sí se
    /// necesite remover un parámetro de verdad (ej. uno mal creado por
    /// error, o que ya no aplica a ninguna instancia del proyecto).
    ///
    /// No depende del archivo de parámetros compartidos para resolver la
    /// Definition (a diferencia de create_parameter) -- la busca directamente
    /// en doc.ParameterBindings por nombre exacto, lo cual es robusto sin
    /// importar qué archivo .txt la haya originado (incluso si se creó desde
    /// otra máquina con un archivo distinto, o manualmente desde la UI).
    /// </summary>
    public class DeleteParameterEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        private readonly ManualResetEvent _resetEvent = new ManualResetEvent(false);

        public DeleteParameterSettings Settings { get; private set; }
        public AIResult<DeleteParameterResultData> Result { get; private set; }

        public void SetParameters(DeleteParameterSettings settings)
        {
            Settings = settings;
            _resetEvent.Reset();
        }

        public void Execute(UIApplication uiApp)
        {
            try
            {
                var settings = Settings;
                string validationError = settings?.Validate();
                if (validationError != null)
                    throw new ArgumentException(validationError);

                Document doc = uiApp.ActiveUIDocument.Document;
                string mode = (settings.Mode ?? "Full").Trim();

                Definition definition = null;
                Binding binding = null;

                DefinitionBindingMapIterator iter = doc.ParameterBindings.ForwardIterator();
                iter.Reset();
                while (iter.MoveNext())
                {
                    if (string.Equals(iter.Key.Name, settings.ParameterName, StringComparison.Ordinal))
                    {
                        definition = iter.Key;
                        binding = iter.Current as Binding;
                        break;
                    }
                }

                if (definition == null || binding == null)
                {
                    Result = new AIResult<DeleteParameterResultData>
                    {
                        Success = false,
                        Message = $"PARAMETRO_NO_ENCONTRADO: no hay ningún parámetro de proyecto actualmente enlazado con el nombre exacto \"{settings.ParameterName}\" (revisa Administrar → Parámetros del proyecto para el nombre exacto, incluyendo mayúsculas/plural)."
                    };
                    return;
                }

                var elementBinding = binding as ElementBinding;
                var previousCategories = new List<string>();
                if (elementBinding != null)
                {
                    foreach (Category cat in elementBinding.Categories)
                        previousCategories.Add(cat.Name);
                }

                var remainingCategories = new List<string>();

                using (Transaction t = new Transaction(doc, "SOLKEN: eliminar parámetro " + settings.ParameterName))
                {
                    t.Start();

                    if (mode == "Full")
                    {
                        bool removed = doc.ParameterBindings.Remove(definition);
                        if (!removed)
                        {
                            t.RollBack();
                            throw new InvalidOperationException("Revit rechazó la operación (ParameterBindings.Remove devolvió false).");
                        }
                    }
                    else // NarrowCategories
                    {
                        if (elementBinding == null)
                            throw new InvalidOperationException("El binding encontrado no es un ElementBinding (ni instancia ni tipo) -- no se puede re-acotar por categoría.");

                        var toRemove = new HashSet<ElementId>();
                        var notResolved = new List<string>();
                        foreach (string catName in settings.CategoriesToRemove)
                        {
                            BuiltInCategory bic;
                            Category cat = null;
                            if (Enum.TryParse(catName, out bic))
                            {
                                try { cat = doc.Settings.Categories.get_Item(bic); } catch { cat = null; }
                            }
                            if (cat != null) toRemove.Add(cat.Id);
                            else notResolved.Add(catName);
                        }

                        if (notResolved.Count > 0)
                        {
                            t.RollBack();
                            throw new ArgumentException("Categorías no resueltas en CategoriesToRemove: " + string.Join(", ", notResolved));
                        }

                        Application app = uiApp.Application;
                        CategorySet newSet = app.Create.NewCategorySet();
                        foreach (Category cat in elementBinding.Categories)
                        {
                            if (toRemove.Contains(cat.Id))
                                continue;
                            newSet.Insert(cat);
                            remainingCategories.Add(cat.Name);
                        }

                        if (newSet.IsEmpty)
                        {
                            t.RollBack();
                            throw new InvalidOperationException(
                                "CategoriesToRemove deja el binding sin ninguna categoría -- usa Mode=\"Full\" para eliminar el parámetro por completo en vez de dejarlo enlazado a cero categorías.");
                        }

                        ElementBinding newBinding = elementBinding is InstanceBinding
                            ? (ElementBinding)app.Create.NewInstanceBinding(newSet)
                            : (ElementBinding)app.Create.NewTypeBinding(newSet);

                        // Nota: no hay forma directa en la API de leer a qué
                        // ForgeTypeId (grupo de interfaz, ej. PG_DATA) estaba
                        // enlazado el binding existente -- se reinserta en
                        // PG_DATA. Si el parámetro vivía en otra pestaña de
                        // Propiedades (ej. PG_IDENTITY_DATA), reaparecerá en
                        // "Datos" tras esta operación; hay que reubicarlo
                        // manualmente en Administrar → Parámetros del proyecto
                        // si eso importa.
                        bool reinserted = doc.ParameterBindings.ReInsert(definition, newBinding, GroupTypeId.Data);
                        if (!reinserted)
                        {
                            t.RollBack();
                            throw new InvalidOperationException("Revit rechazó el re-enlazado acotado (ParameterBindings.ReInsert devolvió false).");
                        }
                    }

                    t.Commit();
                }

                Result = new AIResult<DeleteParameterResultData>
                {
                    Success = true,
                    Message = mode == "Full"
                        ? $"Parámetro \"{settings.ParameterName}\" eliminado del esquema del proyecto -- ya no aparece en ninguna de estas categorías: {string.Join(", ", previousCategories)}."
                        : $"Parámetro \"{settings.ParameterName}\" re-acotado -- ahora solo enlazado a: {string.Join(", ", remainingCategories)} (antes: {string.Join(", ", previousCategories)}).",
                    Response = new DeleteParameterResultData
                    {
                        ParameterName = settings.ParameterName,
                        Mode = mode,
                        PreviousCategories = previousCategories,
                        RemainingCategories = remainingCategories,
                        WasBound = true
                    }
                };
            }
            catch (Exception ex)
            {
                Result = new AIResult<DeleteParameterResultData>
                {
                    Success = false,
                    Message = $"Error al eliminar el parámetro: {ex.Message}"
                };
            }
            finally
            {
                TaskCompleted = true;
                _resetEvent.Set();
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
            return "Eliminar parámetro";
        }
    }
}
