import test from "node:test";
import assert from "node:assert/strict";
import { ALL_PROMPTS, getBuiltinPrompt } from "./index.js";

test("built-in recipe prompts have unique names and render", () => {
  assert.equal(new Set(ALL_PROMPTS.map((prompt) => prompt.name)).size,
    ALL_PROMPTS.length);
  for (const prompt of ALL_PROMPTS) {
    const rendered = getBuiltinPrompt(prompt.name, {
      goal: "Create a prefab",
      effect: "Dissolve",
      scenario: "Player jumps",
    });
    assert.ok(rendered);
    assert.equal(rendered.role, "user");
    assert.ok(rendered.text.length > 100);
  }
});

test("unknown built-in prompt returns null", () => {
  assert.equal(getBuiltinPrompt("not-a-recipe", {}), null);
});
