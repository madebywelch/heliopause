export type Env = {
  AI_GATEWAY_ID?: string;
  /** The one line that picks the model, in the variables of the Worker. */
  AI_MODEL?: string;
  AI?: {
    run(
      model: string,
      input: object,
      options: { gateway: { id: string; skipCache: boolean; collectLog: boolean } },
    ): Promise<unknown>;
  };
};

/** What a reply was billed for. Thinking counts as output. */
export type Tokens = { input: number; output: number };
/** Without tokens the reply did not say what it cost, which does not mean that it was free. */
export type Answer = { text?: string; tokens?: Tokens };

type Model = {
  request(system: string, question: string): object;
  read(reply: unknown): Answer;
};

export const defaultModel = "google/gemini-3.5-flash-lite";
export const maxTokens = 400;

// Output is all that is not input, so thinking is in it under whatever name it is reported.
function tokens(input: unknown, total: unknown): Tokens | undefined {
  if (!Number.isSafeInteger(input) || !Number.isSafeInteger(total)) return;
  const [i, t] = [input as number, total as number];
  if (i >= 0 && t >= i) return { input: i, output: t - i };
}

type GeminiReply = {
  candidates?: { content?: { parts?: { text?: string; thought?: boolean }[] } }[];
  usageMetadata?: { promptTokenCount?: number; totalTokenCount?: number };
} | null;

type ChatReply = {
  response?: string;
  choices?: { message?: { content?: string } }[];
  usage?: { prompt_tokens?: number; total_tokens?: number };
} | null;

const models = new Map<string, Model>([
  [
    // https://developers.cloudflare.com/ai/models/google/gemini-3.5-flash-lite/
    // Thinking levels: https://ai.google.dev/gemini-api/docs/thinking
    defaultModel,
    {
      request: (system, question) => ({
        contents: [{ role: "user", parts: [{ text: question }] }],
        systemInstruction: { parts: [{ text: system }] },
        generationConfig: {
          maxOutputTokens: maxTokens,
          responseMimeType: "application/json",
          thinkingConfig: { thinkingLevel: "MINIMAL" },
        },
      }),
      read(reply) {
        const { candidates, usageMetadata: used } = (reply as GeminiReply) ?? {};
        return {
          text: candidates?.[0]?.content?.parts
            ?.filter((part) => !part.thought)
            .map((part) => part.text ?? "")
            .join(""),
          tokens: tokens(used?.promptTokenCount, used?.totalTokenCount),
        };
      },
    },
  ],
  [
    // https://developers.cloudflare.com/workers-ai/models/gpt-oss-20b/
    "@cf/openai/gpt-oss-20b",
    {
      request: (system, question) => ({
        messages: [
          { role: "system", content: system },
          { role: "user", content: question },
        ],
        reasoning_effort: "low",
        max_tokens: maxTokens,
      }),
      read(reply) {
        const { response, choices, usage } = (reply as ChatReply) ?? {};
        return {
          text: response ?? choices?.[0]?.message?.content,
          tokens: tokens(usage?.prompt_tokens, usage?.total_tokens),
        };
      },
    },
  ],
]);

/** The chosen model, or nothing while answers are off. Never falls back to another model. */
export function chooseModel(env: Env) {
  const { AI: ai, AI_GATEWAY_ID: id, AI_MODEL: name = defaultModel } = env;
  const model = models.get(name);
  if (!ai || !id || !model) return;
  return async (system: string, question: string): Promise<Answer> =>
    model.read(
      await ai.run(name, model.request(system, question), {
        gateway: { id, collectLog: false, skipCache: true },
      }),
    );
}
