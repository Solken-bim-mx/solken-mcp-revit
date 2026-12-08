import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { withRevitConnection } from "../utils/ConnectionManager.js";

// Inverso de create_parameter: quita el binding de un parámetro de proyecto
// del esquema del documento activo. Agregado 2026-12-08 a pedido de Carlos.
//
// IMPORTANTE: esto es una operación de ESQUEMA (afecta a TODAS las
// instancias/tipos de TODAS las categorías enlazadas a este parámetro), no a
// un elemento puntual. Para "este campo no debería tener valor en estas
// instancias" la herramienta correcta sigue siendo update_element_parameter /
// batch_update_element_parameters (vaciar el valor), NO esta -- borrar el
// parámetro aquí lo quita de TODA la categoría, no solo de las instancias
// problemáticas.
export function registerDeleteParameterTool(server: McpServer) {
  server.tool(
    "delete_parameter",
    "Removes a project parameter's binding from the active document's schema (the inverse of create_parameter). " +
      "This is a SCHEMA-level write -- it affects every instance/type of every category the parameter is currently bound to, not a single element. " +
      "Only call this when the user has explicitly asked to remove a parameter from the project, never as a way to fix a wrong VALUE on some instances " +
      "(for that, use update_element_parameter / batch_update_element_parameters to blank or correct the value instead -- deleting the binding here removes the field from the WHOLE category, including instances where it's valid). " +
      "mode='Full' (default) removes the binding entirely -- the parameter disappears from every category it was bound to; this is irreversible via the API (only Revit's own UI Undo can reverse it, and only before a save/sync). " +
      "mode='NarrowCategories' re-binds the same parameter to fewer categories (removing only the ones listed in categoriesToRemove), leaving the rest untouched -- this only helps when the parameter spans more than one distinct Revit category; it CANNOT separate two different uses of the SAME category (e.g. zapata vs. contratrabe instances, both OST_Floors), since the binding there is one single thing per category. " +
      "Requires confirm=true.",
    {
      data: z.object({
        parameterName: z
          .string()
          .describe("Exact parameter name, as it appears in Manage -> Project Parameters."),
        mode: z
          .enum(["Full", "NarrowCategories"])
          .default("Full")
          .describe("'Full' removes the binding entirely. 'NarrowCategories' keeps the binding but drops only the categories listed in categoriesToRemove."),
        categoriesToRemove: z
          .array(z.string())
          .default([])
          .describe(
            "Only used when mode='NarrowCategories': Revit BuiltInCategory names to drop from the binding, e.g. ['OST_StructuralFraming']. Required (non-empty) in that mode; ignored in mode='Full'."
          ),
        confirm: z
          .boolean()
          .default(false)
          .describe("Must be true. Explicit safety gate -- this is a schema-level, effectively irreversible write."),
      }),
    },
    async (args, extra) => {
      const params = args;

      try {
        const response = await withRevitConnection(async (revitClient) => {
          return await revitClient.sendCommand("delete_parameter", params);
        });

        return {
          content: [
            {
              type: "text",
              text: JSON.stringify(response, null, 2),
            },
          ],
        };
      } catch (error) {
        return {
          content: [
            {
              type: "text",
              text: `Delete parameter failed: ${
                error instanceof Error ? error.message : String(error)
              }`,
            },
          ],
        };
      }
    }
  );
}
