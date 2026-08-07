import type { Prompt, Resource, Tool } from "@modelcontextprotocol/sdk/types.js";

export interface BridgeToolDefinition extends Tool {
  isMutating?: boolean;
  group?: string | null;
  lifecycle?: string;
}

export interface BridgeResourceDefinition {
  name: string;
  route: string;
  uri?: string;
  mimeType?: string;
  description?: string | null;
}

export interface BridgePromptDefinition extends Prompt {
  role?: "user" | "assistant";
}

export interface BridgePromptResult {
  description?: string | null;
  role?: "user" | "assistant";
  text: string;
}

export function parseToolDefinitions(value: unknown): BridgeToolDefinition[] {
  if (!Array.isArray(value)) return [];
  return value.filter(isToolDefinition);
}

export function parseResourceDefinitions(
  value: unknown,
): BridgeResourceDefinition[] {
  if (!Array.isArray(value)) return [];
  return value.filter(isResourceDefinition);
}

export function parsePromptDefinitions(value: unknown): BridgePromptDefinition[] {
  if (!Array.isArray(value)) return [];
  return value.filter(isPromptDefinition);
}

export function mergeBridgeTools(
  coreTools: readonly Tool[],
  bridgeTools: readonly BridgeToolDefinition[],
  isGroupVisible: (group: string) => boolean = () => true,
): Tool[] {
  const merged = [...coreTools];
  const names = new Set(coreTools.map((tool) => tool.name));
  for (const definition of bridgeTools) {
    if (names.has(definition.name)) continue;
    if (definition.group && !isGroupVisible(definition.group)) continue;
    merged.push(toTool(definition));
    names.add(definition.name);
  }
  return merged;
}

export function mergeBridgeResources(
  coreResources: readonly Resource[],
  bridgeResources: readonly BridgeResourceDefinition[],
): Resource[] {
  const merged = [...coreResources];
  const uris = new Set(coreResources.map((resource) => resource.uri));
  for (const definition of bridgeResources) {
    const uri = resourceUri(definition);
    if (uris.has(uri)) continue;
    merged.push({
      uri,
      name: definition.name,
      mimeType: definition.mimeType,
      description: definition.description ?? undefined,
    });
    uris.add(uri);
  }
  return merged;
}

export function findResourceRoute(
  uri: string,
  bridgeResources: readonly BridgeResourceDefinition[],
): string | null {
  return bridgeResources.find((definition) => resourceUri(definition) === uri)
    ?.route ?? null;
}

export function mergeBridgePrompts(
  bridgePrompts: readonly BridgePromptDefinition[],
  corePrompts: readonly Prompt[] = [],
): Prompt[] {
  const names = new Set(corePrompts.map((prompt) => prompt.name));
  const prompts: Prompt[] = [...corePrompts];
  for (const definition of bridgePrompts) {
    if (names.has(definition.name)) continue;
    prompts.push({
      name: definition.name,
      title: definition.title,
      description: definition.description,
      arguments: definition.arguments,
    });
    names.add(definition.name);
  }
  return prompts;
}

function resourceUri(definition: BridgeResourceDefinition): string {
  if (definition.uri) return definition.uri;
  if (definition.route.includes("://")) return definition.route;
  return `unity-open-mcp://bridge/${encodeURIComponent(definition.route)}`;
}

function toTool(definition: BridgeToolDefinition): Tool {
  return {
    name: definition.name,
    title: definition.title,
    description: definition.description,
    inputSchema: definition.inputSchema,
    annotations: definition.annotations,
  };
}

function isToolDefinition(value: unknown): value is BridgeToolDefinition {
  if (!isObject(value)) return false;
  if (typeof value.name !== "string" || !isObject(value.inputSchema)) return false;
  return value.inputSchema.type === "object";
}

function isResourceDefinition(value: unknown): value is BridgeResourceDefinition {
  if (!isObject(value)) return false;
  return typeof value.name === "string" && typeof value.route === "string";
}

function isPromptDefinition(value: unknown): value is BridgePromptDefinition {
  if (!isObject(value) || typeof value.name !== "string") return false;
  return value.arguments === undefined || Array.isArray(value.arguments);
}

function isObject(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === "object" && !Array.isArray(value);
}
