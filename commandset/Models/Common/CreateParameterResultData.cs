using System.Collections.Generic;

namespace RevitMCPCommandSet.Models.Common
{
    public class CreateParameterResultData
    {
        public string ParameterName { get; set; }

        /// <summary>GUID del parámetro compartido (vacío si no se pudo resolver, pero la operación sí se completó).</summary>
        public string Guid { get; set; } = "";

        public bool IsInstance { get; set; }

        /// <summary>Categorías que sí se resolvieron y quedaron enlazadas en esta llamada.</summary>
        public List<string> BoundCategories { get; set; } = new List<string>();

        /// <summary>Nombres de categoría que se pidieron pero no se pudieron resolver (typo, o no existen en este proyecto) -- la operación continúa con las que sí son válidas.</summary>
        public List<string> InvalidCategories { get; set; } = new List<string>();

        /// <summary>true si el parámetro ya existía en el archivo de parámetros compartidos (se reutilizó la definición en vez de crear una nueva).</summary>
        public bool DefinitionAlreadyExisted { get; set; }

        /// <summary>true si el parámetro ya estaba enlazado a ALGUNA categoría antes de esta llamada (se usó ReInsert para añadir/actualizar el binding, no Insert).</summary>
        public bool BindingAlreadyExisted { get; set; }

        /// <summary>Ruta del archivo .txt de parámetros compartidos usado. Relevante en modelos workshared -- ver nota en CreateParameterSettings.cs.</summary>
        public string SharedParameterFilePath { get; set; } = "";
    }
}
