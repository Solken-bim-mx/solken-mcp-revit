import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { withRevitConnection } from "../utils/ConnectionManager.js";

export function registerCreateParameterTool(server: McpServer) {
  server.tool(
    "create_parameter",
    "Creates (or reuses, if it already exists) a shared parameter and binds it to one or more categories of the active project, as an instance or type parameter. This is a SCHEMA-level write (affects every instance/type of the given categories going forward, not a single element) -- only call this when the user has explicitly asked for a new parameter, never routinely or as a side-effect of another task. Supported data types: Text, MultilineText, Url, Integer, Number, Length, Area, Volume, YesNo. IMPORTANT for workshared models: this uses a shared-parameter .txt file kept next to the active model (or in AppData if the model has no resolvable path yet) -- in a collaborative project, every user who needs to see/use this parameter the same way must have access to that same file (so the parameter GUID matches); this tool does not solve file distribution across machines.",
    {
      data: z.object({
        parameterName: z
          .string()
          .describe("Exact name of the parameter to create (or reuse, if a definition with this name already exists in the given group)."),
        dataType: z
          .enum([
            "Text",
            "MultilineText",
            "Url",
            "Integer",
            "Number",
            "Length",
            "Area",
            "Volume",
            "YesNo",
          ])
          .default("Text")
          .describe("Parameter data type. Default: Text."),
        isInstance: z
          .boolean()
          .default(true)
          .describe("true = instance parameter, false = type parameter. Default: true."),
        categories: z
          .array(z.string())
          .min(1)
          .describe(
            "Revit BuiltInCategory names to bind the parameter to, e.g. ['OST_StructuralFoundation', 'OST_StructuralFraming']. At least one is required; any name that doesn't resolve is reported back in invalidCategories instead of failing the whole call, as long as at least one category is valid."
          ),
        groupName: z
          .string()
          .default("SOLKEN")
          .describe("Group name inside the shared parameter file where the definition lives. Default: 'SOLKEN'."),
        parameterGroup: z
          .enum([
            "PG_DATA",
            "PG_TEXT",
            "PG_IDENTITY_DATA",
            "PG_GENERAL",
            "PG_CONSTRUCTION",
            "PG_GEOMETRY",
            "PG_PHASING",
          ])
          .default("PG_DATA")
          .describe("UI group (properties panel tab) the parameter appears under in Revit. Default: PG_DATA."),
      }),
    },
    async (args, extra) => {
      const params = args;

      try {
        const response = await withRevitConnection(async (revitClient) => {
          return await revitClient.sendCommand("create_parameter", params);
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
              text: `Create parameter failed: ${
                error instanceof Error ? error.message : String(error)
              }`,
            },
          ],
        };
      }
    }
  );
}
