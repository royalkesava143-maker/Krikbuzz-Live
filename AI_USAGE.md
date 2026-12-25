# AI usage log

AI tools used: ChatGPT for code planning, draft implementations, troubleshooting, reviewing requirements, proposing tests and drafting documentation. The developer ran commands, inspected output, tested behavior and committed changes.

| Date (2026) | Assistance and verification |
|---|---|
| Dec 21 | ASP.NET project setup, database/auth, simulator, prediction and chat code; local build and functional checks. |
| Dec 22 | Gemini/Ollama integration, factual validation and commentary retry work; local commentary and Q&A checks. |
| Dec 23 | Responsive dashboard and frontend integration; local browser testing. |
| Dec 24 | Redis multi-instance coordination, PWA/push/voice features, xUnit suite and documentation. Local test report: 28/28 passed. |

The application uses AI for commentary, Q&A, moderation and summaries, not to calculate authoritative scores or prediction points. Those values come from stored deliveries and deterministic application logic. Developer should verify all generated changes and understand each choice. Public deployment and external load verification are not yet complete.

## 25 Dec 2026 - Cloud AI integration

Cloudflare Workers AI with IBM Granite was integrated for hosted
commentary. AI-assisted development included provider integration,
response parsing, validation rules and test commands.
Initial unrestricted responses contained invented facts.
Short prompts and outcome-specific validation were introduced.
The deployed sample produced 15/15 AI commentaries with zero
score mismatches. Long-running accuracy and quota remain unverified.
