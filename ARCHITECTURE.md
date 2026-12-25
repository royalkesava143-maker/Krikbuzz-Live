# Architecture

```mermaid
flowchart TD
    Browser[Mobile web client / PWA] -->|REST, JWT| API[ASP.NET Core API]
    Browser <-->|WebSocket| Hub[MatchSocketHub]
    Simulator[MatchSimulator] --> Engine[MatchEngine]
    API --> Engine
    API --> DB[(PostgreSQL)]
    Engine -->|Advisory transaction lock + write| DB
    Engine --> Hub
    Hub <-->|Pub/Sub| Redis[(Redis)]
    API -->|Rate limit| Redis
    Workers[AI commentary and innings workers] --> DB
    Workers --> AI[AI services: Gemini / Cloudflare / Ollama]
    Workers --> Hub
    API --> AI
    Engine --> Push[Wicket push worker]
    Push --> Browser
```

## Data model
- Users: ID, name, unique email, password hash and role.
- Matches: ID, teams, batting team, innings, runs, wickets, legal balls, total overs and last sequence.
- Balls: match ID + unique sequence, innings/over, runs, extras, wicket/legal status, cumulative score and commentary/AI retry metadata.
- Predictions: user + match + innings + over unique; bucket, points and scored/cancelled status.
- ChatMessages: user, match, text and timestamp; indexed by match and time.
- InningsSummaries: match + innings unique, highlights and AI-generated status.
Relationships use foreign keys from balls, predictions, chat and summaries to their match; predictions and chat also reference users.

## Realtime and consistency
PostgreSQL is authoritative. The engine acquires a PostgreSQL advisory transaction lock, calculates a delivery, writes it and advances the sequence. A completed over is scored; unplayed future overs may be cancelled when an innings ends. The persisted ball event is published through Redis to API instances. A reconnecting WebSocket subscribes before reading the stored backlog, sends missed balls in order, filters duplicate live sequences and closes on a gap so a client can reconnect. One worker-enabled instance drives the demo; secondary instances can disable workers. Redis also executes an atomic sorted-set chat rate limiter (five accepted attempts per ten seconds per user).

## AI and privacy
Ball delivery is not blocked by commentary generation. Background workers enrich stored events. Q&A uses match data and moderation checks chat; sensitive personal information and blocked text are rejected. Provider outages may cause delayed commentary or a 503 for unavailable chat moderation/Q&A. Local Ollama availability depends on its runtime.

## Trade-offs and limitations
- Relational consistency and durable replay simplify correctness at the expense of database load.
- Redis Pub/Sub is transient, so PostgreSQL replay is essential after disconnects. Unbounded history can become expensive; production would paginate, archive and load-test.
- Per-match serialized writes simplify prediction/ball ordering but are a throughput bottleneck for many matches; shard by match and isolate workers at larger scale.
- Startup uses EnsureCreated plus targeted SQL schema changes; versioned migrations would be preferable for production.
- External AI latency/quota, browser push permissions and free-host uptime need monitoring. Public 50-client testing passed with 250/250 deliveries and maximum observed latency of 248.63 ms. Continuous uptime remains unverified.

## Cloud commentary

Cloudflare Workers AI generates short delivery descriptions.
An allowlist validates responses against the stored ball outcome.
Exact cumulative scores are appended from PostgreSQL data.
Rejected or unavailable responses are not marked as AI-generated.
Commentary generation remains separate from live ball delivery.

## Scaling to 100,000 fans

Use horizontally scaled WebSocket gateways, partitioned messaging,
match-based database sharding, cached score snapshots, CDN delivery,
bounded replay, backpressure and dedicated AI workers.
The current deployment has not been tested at this scale.
