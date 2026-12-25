# Krikbuzz Live

A mobile-first, real-time cricket match centre with AI for the India AI Open Full Stack Developer Build assessment. The demo match loops through innings; the simulator attempts a delivery every two seconds.

## Stack
ASP.NET Core / .NET 10, EF Core with PostgreSQL, Redis, native WebSockets, vanilla HTML/CSS/JS, Gemini, Cloudflare Workers AI and local Ollama integration, Web Push and PWA.

## Local setup
1. Install .NET 10 SDK or a compatible newer SDK, PostgreSQL and Redis.
2. Start PostgreSQL and Redis. Create an empty PostgreSQL database and a restricted application database user.
3. Configure values from .env.example using environment variables or .NET user-secrets. The example is a reference, not a file ASP.NET Core loads automatically. Never commit real secrets.
4. Required settings include ConnectionStrings__DefaultConnection, Redis__ConnectionString and Jwt__Key (a suitably long, randomly generated signing key). AI settings are required for provider-backed features. Admin and push settings enable their respective features.
5. From the repository root:

```powershell
dotnet restore Krikbuzz-Live.slnx
dotnet test Krikbuzz-Live.slnx
dotnet run --project Krikbuzz.Api
```

Open the address printed by ASP.NET Core. The application initializes its database schema and demo match on startup. The simulator and AI workers are enabled by default; for a secondary API instance set Workers__Enabled=false.

### Test access
Anonymous visitors can see the live score, delivery history and leaderboard. Use the signup form to create a fan account for predictions, chat and Ask the Match. A fresh disposable fan is created automatically by the contract script. Admin access is optional and must be configured privately (Admin__Email and Admin__Password; minimum 12 characters). Do not publish an admin password. A dedicated public reviewer fan account has been provisioned and verified.

### Tests
```powershell
dotnet test Krikbuzz-Live.slnx
powershell -NoProfile -File scripts/Test-Contracts.ps1 -BaseUrl http://127.0.0.1:5088
```
Use the actual running API base URL. The contract script creates a disposable fan in the target database, so use a local/test deployment. Optional provider-backed chat and Q&A checks require -IncludeAI and may consume provider quota. The xUnit suite contains 28 cases covering prediction scoring, bucket boundaries, scorecard/run-rate, extras serialization and an isolated HTTP health endpoint. All 28 automated tests passed on 25 Dec 2026.

## Required API contract
| Method | Path | Auth |
|---|---|---|
| GET | /api/health | Public |
| POST | /api/auth/signup | Public |
| POST | /api/auth/login | Public |
| GET | /api/matches | Public |
| GET | /api/matches/{id}/balls?since={seq} | Public |
| WS | /ws?matchId={id}&since={seq} | Public |
| POST | /api/matches/{id}/predictions | Fan |
| GET | /api/matches/{id}/leaderboard | Public |
| POST | /api/matches/{id}/chat | Fan |
| POST | /api/matches/{id}/ask | Authenticated |
| POST | /api/matches/{id}/simulate | Admin |

Default match ID: demo. Signup accepts email, password, name. Login accepts email and password. Auth responses contain token and user. Predictions accept innings, over, bucket (0-5, 6-10, 11+). Chat accepts text; Ask accepts question and returns answer. The ball history response contains balls. WebSocket ball events include type and seq.

## Feature status
- Implemented: authentication and server-side roles, simulator, stored score and delivery feed, reconnect/replay, predictions and leaderboard, chat and rate-limit/moderation, AI commentary and grounded Q&A, responsive UI.
- Implemented: Redis fan-out, AI innings summaries, wicket push notifications, offline PWA, voice input/output.
- Local tests exist; external AI availability, browser permissions, full accessibility, multi-client public latency and public uptime are not guaranteed by the unit test run.
- Live URL: https://krikbuzz-live.flyasp.net (HTTPS and InPrivate access verified).

See ARCHITECTURE.md and AI_USAGE.md.

Local API contract verification (24 Dec 2026): 22/22 passed. Provider-backed chat and Q&A were skipped in this run. WebSocket ordered replay passed.

## Cloud deployment verification - 25 Dec 2026

- Hosting: MonsterASP.NET with HTTPS.
- Distributed cache and messaging: Aiven Valkey.
- Cloud commentary: IBM Granite via Cloudflare Workers AI.
- Gemini: match Q&A, moderation and innings summaries.
- Automated tests: 28/28 passed.
- Public WebSocket clients: 50/50 connected.
- Live deliveries: 250/250 received.
- Maximum observed delivery latency: 248.63 ms.
- Cloud AI commentary: 15/15 deliveries enriched.
- Commentary score inconsistencies: 0 in the tested sample.
- Public scoreboard verified in an InPrivate browser.

These are observed test results, not continuous uptime guarantees.
Long-running provider quotas and free hosting limits remain risks.

## Reviewer demo access

Live URL: https://krikbuzz-live.flyasp.net

- Email: reviewer-5f8f1be9@example.com
- Password: DemoFan@3b180898cf53
- Role: Fan

Signup and login verified on 25 Dec 2026.
Reviewers may also create their own fan accounts.
This is a shared public demo account, not an administrator account.
Do not enter personal or sensitive information.
