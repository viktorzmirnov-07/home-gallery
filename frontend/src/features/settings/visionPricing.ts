export interface VisionPricing {
  checked: string;
  source: string;
  note?: string;
  models: ReadonlyArray<{
    id: string;
    name: string;
    input: number;
    output: number;
    note?: string;
  }>;
}

// Published, uncached online API rates in USD per million tokens.
// Keep these independent of the saved model and of account credentials.
const checked = "2026-12-07";
const flashIntroductoryRate = new Date().toISOString().slice(0, 10) < "2027-01-01";

export const visionPricing: Partial<Record<string, VisionPricing>> = {
  openai: {
    checked,
    source: "https://developers.openai.com/api/docs/pricing",
    note: "Standard short-context rates. Image dimensions and detail affect input token usage.",
    models: [
      { id: "gpt-6-luna", name: "GPT-6 Luna", input: 0.1, output: 0.5 },
      { id: "gpt-5.4-mini", name: "GPT-5.4 mini", input: 0.75, output: 4.5 },
      { id: "gpt-6.1-terra", name: "GPT-6.1 Terra", input: 1, output: 5 },
      { id: "gpt-6.2-sol", name: "GPT-6.2 Sol", input: 2, output: 10 },
      { id: "gpt-6.2-astra", name: "GPT-6.2 Astra", input: 8, output: 40 },
    ],
  },
  anthropic: {
    checked,
    source: "https://platform.claude.com/docs/en/about-claude/pricing",
    models: [
      { id: "claude-haiku-5-5", name: "Claude Haiku 5.5", input: 0.1, output: 0.5, note: "Up to 100k input tokens. Above that, $0.50 input and $2.50 output." },
      { id: "claude-sonnet-5-5", name: "Claude Sonnet 5.5", input: 2, output: 10 },
      { id: "claude-opus-5-5", name: "Claude Opus 5.5", input: 4, output: 20 },
    ],
  },
  xai: {
    checked,
    source: "https://docs.grok.com/developers/pricing",
    note: "Global endpoint. At 200k input tokens or more, both rates double for the full request.",
    models: [
      { id: "grok-4.3", name: "Grok 4.3", input: 1.25, output: 2.5 },
      { id: "grok-4.7", name: "Grok 4.7", input: 2, output: 6 },
    ],
  },
  google: {
    checked,
    source: "https://aistudio.google.com/docs/pricing",
    note: "Paid standard tier. Output includes thinking tokens.",
    models: [
      { id: "gemini-3.5-flash-lite", name: "Gemini 3.5 Flash-Lite", input: 0.3, output: 2.5 },
      {
        id: "gemini-3.8-flash",
        name: "Gemini 3.8 Flash",
        input: flashIntroductoryRate ? 0.75 : 1.5,
        output: flashIntroductoryRate ? 3.75 : 7.5,
        note: flashIntroductoryRate ? "Through Dec 31, 2026. From Jan 1, $1.50 input and $7.50 output." : undefined,
      },
    ],
  },
};
