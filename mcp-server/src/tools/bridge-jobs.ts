import type { Tool } from "@modelcontextprotocol/sdk/types.js";

// Durable Unity-side jobs: a started operation that outlives the request that
// launched it and keeps its state in Library/, so a domain reload or a server
// restart does not lose it. Distinct from `unity_open_mcp_jobs`, which observes
// this server's own work; these three read and cancel jobs the BRIDGE holds.

const JOB_ID = {
  type: "string",
  description: "32-character job id returned when the job was created.",
  minLength: 1,
} as const;

const JOB_STATUS = {
  type: "string",
  enum: ["queued", "running", "completed", "failed", "cancelled"],
  description: "Only return jobs in this state.",
} as const;

export const bridgeJobGet: Tool = {
  name: "unity_open_mcp_job_get",
  description:
    "Read one durable Unity job (status, progress, message, payload, result) by " +
    "job_id. Reads only Library-held job state, so it answers while the job runs " +
    "and after a domain reload.",
  inputSchema: {
    type: "object",
    properties: { job_id: JOB_ID },
    required: ["job_id"],
    additionalProperties: false,
  },
};

export const bridgeJobList: Tool = {
  name: "unity_open_mcp_job_list",
  description:
    "List durable Unity jobs, newest first, optionally filtered by status. " +
    "Use it to recover the job_id of a job started before a reload.",
  inputSchema: {
    type: "object",
    properties: {
      status: JOB_STATUS,
      max_results: { type: "integer", minimum: 1, maximum: 200, default: 50 },
    },
    additionalProperties: false,
  },
};

export const bridgeJobCancel: Tool = {
  name: "unity_open_mcp_job_cancel",
  description:
    "Cancel a queued job, or ask a running one to stop at its next cooperative " +
    "check. Returns cancelled: false when the job already reached a terminal " +
    "state.",
  inputSchema: {
    type: "object",
    properties: { job_id: JOB_ID },
    required: ["job_id"],
    additionalProperties: false,
  },
};

export const bridgeJobTools: Tool[] = [
  bridgeJobGet,
  bridgeJobList,
  bridgeJobCancel,
];
