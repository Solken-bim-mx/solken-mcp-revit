import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { withRevitConnection } from "../utils/ConnectionManager.js";

export function registerSyncWithCentralTool(server: McpServer) {
  server.tool(
    "sync_with_central",
    "Saves the active Revit document, or synchronizes it with the central model if it is a workshared model. For a local (non-workshared) model this is a plain Document.Save(). For a workshared model this runs SynchronizeWithCentral, which can take several minutes on large models with many worksets -- the call waits up to 3 minutes for it to finish. IMPORTANT: this is a surgical, cross-system write (it persists every pending local change, not just the ones from this MCP session) and must only be called when the user has explicitly asked for a save/sync right now -- never routinely or as a side-effect of some other task, and never while OPUS Desktop or another writer is mid-operation against the same shared resources.",
    {
      data: z
        .object({
          comment: z
            .string()
            .optional()
            .describe("Comment recorded in the central model's synchronization history. If omitted, a default comment is used."),
          compactCentralModel: z
            .boolean()
            .default(false)
            .describe("Whether to compact the central model during this synchronization (Compact Central Model). Slower -- use rarely, not on every sync."),
          releaseAllWorksets: z
            .boolean()
            .default(true)
            .describe("Whether to relinquish all worksets, views, families and checked-out elements held by this local session when synchronizing (equivalent to checking every 'Relinquish All' box in the Synchronize With Central dialog). Default true: an automated session should not keep holding ownership between calls."),
        })
        .optional()
        .describe("Optional settings for the save/synchronize operation. Omit entirely to use the defaults (default comment, no compaction, relinquish everything)."),
    },
    async (args, extra) => {
      const params = args;

      try {
        const response = await withRevitConnection(async (revitClient) => {
          return await revitClient.sendCommand(
            "sync_with_central",
            params
          );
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
              text: `Sync with central failed: ${error instanceof Error ? error.message : String(error)
                }`,
            },
          ],
        };
      }
    }
  );
}
