using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMCPSDK.API.Interfaces;
using RevitMCPCommandSet.Models.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace RevitMCPCommandSet.Services
{
    /// <summary>
    /// Handler para create_parameter: crea (o reutiliza) un parámetro
    /// compartido y lo enlaza a una o varias categorías del proyecto activo,
    /// como parámetro de instancia o de tipo.
    ///
    /// Agregado 2026-12-02 -- ver comentario en CreateParameterSettings.cs
    /// para el contexto completo (por qué existe, y el caveat del archivo
    /// de parámetros compartidos en modelos workshared).
    ///
    /// Esto es una operación de ESQUEMA del proyecto (ParameterBindings),
    /// no de datos de un elemento -- por protocolo de Solken solo debe
    /// dispararse cuando Carlos (o el usuario de turno) lo pide
    /// explícitamente, nunca de forma rutinaria.
    /// </summary>
    public class CreateParameterEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        private UIApplication uiApp;
        private Document doc => uiApp.ActiveUIDocument.Document;

        private readonly ManualResetEvent _resetEvent = new ManualResetEvent(false);

        public CreateParameterSettings Settings { get; private set; }
        public AIResult<CreateParameterResultData> Result { get; private set; }

        public void SetParameters(CreateParameterSettings settings)
        {
            Settings = settings;
            _resetEvent.Reset();
        }

        public void Execute(UIApplication uiapp)
        {
            uiApp = uiapp;
            try
            {
                var settings = Settings;
                string validationError = settings?.Validate();
                if (validationError != null)
                    throw new ArgumentException(validationError);

                Application app = uiApp.Application;

                string sharedParamsPath = EnsureSharedParameterFile(doc);
                // SharedParametersFilename es una propiedad global de la
                // Application -- se fija cada vez por si el usuario tenía
                // configurado otro archivo distinto (no se toca de forma
                // permanente, solo durante esta llamada).
                string previousSharedParamsFile = SafeGetSharedParametersFilename(app);
                app.SharedParametersFilename = sharedParamsPath;

                DefinitionFile defFile = app.OpenSharedParameterFile();
                if (defFile == null)
                    throw new InvalidOperationException($"No se pudo abrir/crear el archivo de parámetros compartidos en \"{sharedParamsPath}\".");

                DefinitionGroup group = defFile.Groups.get_Item(settings.GroupName)
                    ?? defFile.Groups.Create(settings.GroupName);

                Definition definition = group.Definitions.get_Item(settings.ParameterName);
                bool definitionExisted = definition != null;
                ForgeTypeId specTypeId = MapDataType(settings.DataType);

                if (definition == null)
                {
                    var options = new ExternalDefinitionCreationOptions(settings.ParameterName, specTypeId);
                    definition = group.Definitions.Create(options);
                }

                var boundCategories = new List<string>();
                var invalidCategories = new List<string>();
                CategorySet categorySet = app.Create.NewCategorySet();

                foreach (string catName in settings.Categories)
                {
                    BuiltInCategory bic;
                    Category cat = null;
                    if (Enum.TryParse(catName, out bic))
                    {
                        try { cat = doc.Settings.Categories.get_Item(bic); } catch { cat = null; }
                    }

                    if (cat == null)
                    {
                        invalidCategories.Add(catName);
                        continue;
                    }

                    categorySet.Insert(cat);
                    boundCategories.Add(catName);
                }

                if (categorySet.IsEmpty)
                    throw new InvalidOperationException(
                        "Ninguna de las categorías dadas pudo resolverse en este proyecto: " +
                        string.Join(", ", invalidCategories) +
                        ". Deben ser nombres exactos de BuiltInCategory (ej. 'OST_StructuralFoundation').");

                ForgeTypeId parameterGroupId = MapParameterGroup(settings.ParameterGroup);

                bool bindingExisted;
                using (Transaction t = new Transaction(doc, "SOLKEN: crear/enlazar parámetro " + settings.ParameterName))
                {
                    t.Start();

                    Binding existingBinding = doc.ParameterBindings.get_Item(definition) as Binding;
                    bindingExisted = existingBinding != null;

                    ElementBinding binding = settings.IsInstance
                        ? (ElementBinding)app.Create.NewInstanceBinding(categorySet)
                        : (ElementBinding)app.Create.NewTypeBinding(categorySet);

                    bool inserted = bindingExisted
                        ? doc.ParameterBindings.ReInsert(definition, binding, parameterGroupId)
                        : doc.ParameterBindings.Insert(definition, binding, parameterGroupId);

                    if (!inserted)
                    {
                        t.RollBack();
                        throw new InvalidOperationException(
                            "Revit rechazó el binding del parámetro (ParameterBindings." +
                            (bindingExisted ? "ReInsert" : "Insert") +
                            " devolvió false) -- revisa que el tipo de dato y las categorías sean compatibles entre sí.");
                    }

                    t.Commit();
                }

                // Restaura la configuración previa del archivo de parámetros
                // compartidos del usuario, si tenía una distinta.
                if (!string.IsNullOrEmpty(previousSharedParamsFile) && previousSharedParamsFile != sharedParamsPath)
                {
                    try { app.SharedParametersFilename = previousSharedParamsFile; } catch { /* no crítico */ }
                }

                string guid = "";
                var extDef = definition as ExternalDefinition;
                if (extDef != null) guid = extDef.GUID.ToString();

                Result = new AIResult<CreateParameterResultData>
                {
                    Success = true,
                    Message = definitionExisted
                        ? $"Parámetro \"{settings.ParameterName}\" ya existía en el archivo compartido -- se (re)enlazó a {boundCategories.Count} categoría(s)."
                        : $"Parámetro \"{settings.ParameterName}\" creado y enlazado a {boundCategories.Count} categoría(s).",
                    Response = new CreateParameterResultData
                    {
                        ParameterName = settings.ParameterName,
                        Guid = guid,
                        IsInstance = settings.IsInstance,
                        BoundCategories = boundCategories,
                        InvalidCategories = invalidCategories,
                        DefinitionAlreadyExisted = definitionExisted,
                        BindingAlreadyExisted = bindingExisted,
                        SharedParameterFilePath = sharedParamsPath
                    }
                };
            }
            catch (Exception ex)
            {
                Result = new AIResult<CreateParameterResultData>
                {
                    Success = false,
                    Message = $"Error al crear/enlazar el parámetro: {ex.Message}"
                };
            }
            finally
            {
                TaskCompleted = true;
                _resetEvent.Set();
            }
        }

        /// <summary>
        /// Resuelve (y crea si hace falta) el archivo .txt de parámetros
        /// compartidos propio de Solken, junto al modelo activo cuando se
        /// puede resolver su ruta en disco, o en AppData si no (modelo aún
        /// no guardado, o en la nube sin ruta local resoluble).
        ///
        /// IMPORTANTE para modelos workshared: este archivo determina el
        /// GUID del parámetro. Si otro usuario del mismo proyecto ejecuta
        /// esto desde una máquina distinta sin acceso a este mismo archivo
        /// (u otro con el mismo GUID para el mismo nombre), Revit creará una
        /// definición distinta aunque el nombre visible sea igual -- deben
        /// compartir este .txt (ej. en una carpeta de red común) si el
        /// proyecto es colaborativo. No resuelto automáticamente por este
        /// comando; documentar en la skill si aplica.
        /// </summary>
        private static string EnsureSharedParameterFile(Document doc)
        {
            string dir;
            try
            {
                string docPath = doc.PathName;
                dir = !string.IsNullOrEmpty(docPath) ? Path.GetDirectoryName(docPath) : null;
            }
            catch
            {
                dir = null;
            }

            if (string.IsNullOrEmpty(dir))
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SolkenMcpRevit");

            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "SolkenSharedParameters.txt");

            if (!File.Exists(path))
            {
                File.WriteAllText(path,
                    "# This is a Revit shared parameter file.\r\n" +
                    "# Do not edit manually.\r\n" +
                    "*META\tVERSION\tMINVERSION\r\n" +
                    "META\t2\t1\r\n" +
                    "*GROUP\tID\tNAME\r\n" +
                    "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\r\n");
            }

            return path;
        }

        private static string SafeGetSharedParametersFilename(Application app)
        {
            try { return app.SharedParametersFilename; } catch { return null; }
        }

        private static ForgeTypeId MapDataType(string dataType)
        {
            switch ((dataType ?? "Text").Trim().ToLowerInvariant())
            {
                case "text": return SpecTypeId.String.Text;
                case "multilinetext": return SpecTypeId.String.MultilineText;
                case "url": return SpecTypeId.String.Url;
                case "integer": return SpecTypeId.Int.Integer;
                case "number": return SpecTypeId.Number;
                case "length": return SpecTypeId.Length;
                case "area": return SpecTypeId.Area;
                case "volume": return SpecTypeId.Volume;
                case "yesno": return SpecTypeId.Boolean.YesNo;
                default:
                    throw new ArgumentException(
                        $"DataType \"{dataType}\" no soportado. Usa: Text, MultilineText, Url, Integer, Number, Length, Area, Volume, YesNo.");
            }
        }

        private static ForgeTypeId MapParameterGroup(string group)
        {
            switch ((group ?? "PG_DATA").Trim().ToUpperInvariant())
            {
                case "PG_DATA": return GroupTypeId.Data;
                case "PG_TEXT": return GroupTypeId.Text;
                case "PG_IDENTITY_DATA": return GroupTypeId.IdentityData;
                case "PG_GENERAL": return GroupTypeId.General;
                case "PG_CONSTRUCTION": return GroupTypeId.Construction;
                case "PG_GEOMETRY": return GroupTypeId.Geometry;
                case "PG_PHASING": return GroupTypeId.Phasing;
                default: return GroupTypeId.Data;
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
            return "Crear parámetro";
        }
    }
}
