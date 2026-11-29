import type { Prompt } from "@modelcontextprotocol/sdk/types.js";
import type { BridgePromptResult } from "../bridge-catalog.js";

export const safeChangePrompt: Prompt = {
  name: "unity-safe-change",
  title: "Make a gated Unity change",
  description:
    "Plan, apply, validate, and visually verify one scoped Unity change.",
  arguments: [
    { name: "goal", description: "Concrete change to make.", required: true },
    { name: "scope", description: "Assets/scenes expected to change." },
  ],
};

export const diagnoseProjectPrompt: Prompt = {
  name: "unity-diagnose-project",
  title: "Diagnose a Unity project",
  description:
    "Diagnose installation, compilation, package, bridge, and project-health issues.",
  arguments: [
    { name: "symptom", description: "Observed failure or error text." },
  ],
};

export const buildShaderVfxPrompt: Prompt = {
  name: "unity-build-shader-vfx",
  title: "Build and verify a Shader/VFX graph",
  description:
    "Create or edit a graph, compile it, inspect structure, and capture the visual result.",
  arguments: [
    { name: "effect", description: "Visual effect to create.", required: true },
    { name: "pipeline", description: "URP, HDRP, or project default." },
  ],
};

export const testGameplayInputPrompt: Prompt = {
  name: "unity-test-gameplay-input",
  title: "Test gameplay through the Input System",
  description:
    "Enter Play Mode, record deterministic input, replay it, inspect logs, and capture evidence.",
  arguments: [
    { name: "scenario", description: "Gameplay behavior to exercise.", required: true },
  ],
};

export const ALL_PROMPTS: Prompt[] = [
  safeChangePrompt,
  diagnoseProjectPrompt,
  buildShaderVfxPrompt,
  testGameplayInputPrompt,
];

type PromptArgs = Record<string, string | undefined>;

export function getBuiltinPrompt(
  name: string,
  args: PromptArgs,
): BridgePromptResult | null {
  switch (name) {
    case safeChangePrompt.name:
      return renderSafeChange(args);
    case diagnoseProjectPrompt.name:
      return renderDiagnosis(args);
    case buildShaderVfxPrompt.name:
      return renderShaderVfx(args);
    case testGameplayInputPrompt.name:
      return renderGameplayInput(args);
    default:
      return null;
  }
}

function renderSafeChange(args: PromptArgs): BridgePromptResult {
  return recipe(safeChangePrompt,
    `Goal: ${required(args.goal, "goal")}\n` +
    `Expected scope: ${args.scope ?? "discover and state it before mutation"}\n\n` +
    "1. Call doctor and capabilities; inspect the current scene/assets with typed reads.\n" +
    "2. State exact paths_hint and prefer a typed mutation or batch_execute.\n" +
    "3. Keep gate=enforce. Read mutation output, logs, gate.delta, and agentNextSteps.\n" +
    "4. Run the narrowest verify/read-back check and compile-error check.\n" +
    "5. Capture Scene/Game evidence when the change is visual. Do not repeat a " +
    "compile-reload mutation after an empty response; verify post-state first.");
}

function renderDiagnosis(args: PromptArgs): BridgePromptResult {
  return recipe(diagnoseProjectPrompt,
    `Symptom: ${args.symptom ?? "unspecified; collect evidence before changing anything"}\n\n` +
    "1. Call unity_open_mcp_doctor and read unity-open-mcp://diagnostics/doctor.\n" +
    "2. If the bridge is dead/offline, call read_compile_errors before restarting.\n" +
    "3. Check private bridge/verify/server versions and remove official-ID conflicts.\n" +
    "4. Inspect inline logs, then the global console only if needed.\n" +
    "5. Reproduce with the smallest typed read/test. Explain root cause before proposing a fix.\n" +
    "6. If a fix is authorized, apply it with a scoped gate and verify the symptom is gone.");
}

function renderShaderVfx(args: PromptArgs): BridgePromptResult {
  return recipe(buildShaderVfxPrompt,
    `Effect: ${required(args.effect, "effect")}\n` +
    `Pipeline: ${args.pipeline ?? "detect from project settings"}\n\n` +
    "1. Activate shadergraph/vfx groups and inspect installed package versions.\n" +
    "2. Open or create the graph; list compatible nodes/slots before wiring.\n" +
    "3. Add nodes, set fields/properties, connect slots, save, and compile.\n" +
    "4. Read the graph back and assert nodes, edges, exposed properties, and compile state.\n" +
    "5. Instantiate a minimal preview scene, capture Game/Scene view evidence, and inspect logs.\n" +
    "6. Keep Shader Graph and VFX package-dependent paths separate; do not guess slot names.");
}

function renderGameplayInput(args: PromptArgs): BridgePromptResult {
  return recipe(testGameplayInputPrompt,
    `Scenario: ${required(args.scenario, "scenario")}\n\n` +
    "1. Inspect the InputActionAsset and confirm control paths.\n" +
    "2. Enter Play Mode through editor_set_state and poll runtime_status.\n" +
    "3. Start a bounded recording, play a deterministic input sequence, and capture screenshots/logs.\n" +
    "4. Stop recording, list the trace, replay it, and compare observable state/evidence.\n" +
    "5. Stop replay and exit Play Mode even when an assertion fails. Report the trace ID for reproduction.");
}

function recipe(prompt: Prompt, text: string): BridgePromptResult {
  return {
    description: prompt.description,
    role: "user",
    text,
  };
}

function required(value: string | undefined, name: string): string {
  return value?.trim() || `<${name} is required>`;
}
