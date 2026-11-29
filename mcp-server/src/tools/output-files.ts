import type { Tool } from "@modelcontextprotocol/sdk/types.js";
import { outputCapture } from "./output-capture.js";
import { outputDelete } from "./output-delete.js";
import { outputList } from "./output-list.js";
import { outputRead } from "./output-read.js";

export { outputCapture, outputDelete, outputList, outputRead };

export const OUTPUT_FILE_TOOLS: Tool[] = [
  outputCapture,
  outputList,
  outputRead,
  outputDelete,
];
