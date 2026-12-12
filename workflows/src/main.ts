// Starter Render Workflow: a durable research agent that needs no API keys.
// researchAgent is a Flow: each ctx.step is checkpointed, ctx.sleep pauses without holding compute,
// and ctx.invoke hands the analysis to a registered Task that runs on its own compute.
import { flow, task, StepError, type TaskContext } from "@renderinc/sdk/workflows";

type Doc = { source: string; note: string };

const retry = { maxRetries: 2, waitDurationMs: 500, backoffScaling: 2 };

// Fails on its first attempt in each process so the step retry is visible in the run history.
let searchAttempts = 0;
function searchDocs(topic: string): Doc[] {
  searchAttempts += 1;
  if (searchAttempts === 1) throw new Error("search index warming up (demo transient failure)");
  return [
    { source: "docs", note: `Core concepts for ${topic}` },
    { source: "benchmarks", note: `Latency and replay profile for ${topic}` },
    { source: "case-studies", note: `How teams run ${topic} in production` },
  ];
}

// Isolated compute: retried up to 2 times by the platform if it throws.
const analyzeSources = task(
  { name: "analyzeSources", retry },
  (ctx: TaskContext, topic: string, docs: Doc[]) => ({
    points: docs.map((d) => `[${d.source}] ${d.note} (${topic})`),
    analyzedBy: ctx.metadata.taskRunId,
  }),
);

function synthesize(topic: string, points: string[]) {
  const hasModelKey = Boolean(process.env.OPENAI_API_KEY || process.env.ANTHROPIC_API_KEY);
  // Replace with an LLM call once OPENAI_API_KEY or ANTHROPIC_API_KEY is configured.
  return {
    topic,
    mode: hasModelKey ? "model-ready" : "zero-key-demo",
    summary: `Brief for "${topic}":\n${points.map((p) => `- ${p}`).join("\n")}`,
  };
}

flow({ name: "researchAgent" }, async (ctx, topic: string) => {
  const docs = await ctx.step("searchDocs", searchDocs, [topic], { retry });

  // Durable sleep: the flow suspends here and resumes from its recorded steps.
  await ctx.sleep("10s");

  let points: string[];
  try {
    const analysis = await ctx.invoke(analyzeSources, [topic, docs]);
    points = analysis.points;
  } catch (error) {
    if (!(error instanceof StepError)) throw error;
    points = await ctx.step("fallbackAnalysis", () => [`Fallback notes for ${topic}`]);
  }

  return await ctx.step("synthesize", synthesize, [topic, points]);
});
