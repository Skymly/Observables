# Contributing to Observables

Thank you for your interest in Observables. This document covers contribution workflow, releases, and maintainer publishing. User guides live in [Observables.Docs](https://github.com/Skymly/Observables.Docs); runnable apps in [Observables.Samples](https://github.com/Skymly/Observables.Samples).

## Contributing

### Environment

Full Nuke `Ci` requires **.NET 8, .NET 9, and .NET 10 SDKs** plus matching runtimes/testhosts.

- `global.json` pins Nuke `build/` to the **.NET 10 SDK** (`rollForward` is same-major `latestFeature` only).
- Runtime E2E projects target `net8.0;net9.0;net10.0`. The **net9 testhost is an explicit requirement**; installing only SDK 8 + 10 is not enough.
- Cross-major roll-forward (`DOTNET_ROLL_FORWARD=Major` onto another runtime) is **not** a substitute for native net9 test execution.

Library consumers do not need this matrix. This is a contributor environment contract, not a library install failure.

### Before you open a PR

1. Build and test locally (same as CI):

   ```powershell
   dotnet run --project build/_build.csproj -- --target Ci --configuration Release
   ```

2. If you change user-facing behavior, sync documentation in all three places:
   - This repository (`README.md`, `docs/` per [docs/DOCUMENTATION.md](docs/DOCUMENTATION.md))
   - [Observables.Docs](https://github.com/Skymly/Observables.Docs) (English `docs/` and 简体中文 `docs/zh/` together)
   - [Observables.Samples](https://github.com/Skymly/Observables.Samples) when a new domain or sample is involved

3. Follow existing naming and project layout (see [AGENTS.md](./AGENTS.md) for the authoritative structure, diagnostic ID ranges, and engineering standards).

### Documentation workflow

See [docs/DOCUMENTATION.md](docs/DOCUMENTATION.md) for conventions.

| Change | Docs to update |
|--------|----------------|
| New domain / breaking API | ADR + Design Doc + Observables.Docs |
| New diagnostic ID | Design Doc + `AnalyzerReleases.Unshipped.md` + Observables.Docs |
| Non-breaking API (single domain) | Design Doc + Docs if user-visible |
| Bug fix | Docs if user-visible |

| Directory | Purpose |
|-----------|---------|
| [docs/adr/](docs/adr/README.md) | Architecture decisions (immutable) |
| [docs/design/](docs/design/README.md) | Implementation details per domain |

Release notes: update the version table in this file and the baseline / phase status in [docs/ROADMAP.md](docs/ROADMAP.md) — there is no root `CHANGELOG.md` (see ROADMAP C3).

### PR conventions

- **Titles and descriptions**: English.
- **Scope**: Prefer one solution-folder module per PR (Shared, Events, RestAPI, SignalR, Mqtt, WebSocket, Grpc, Sse, Nats, Postgres, Redis, or Solution Items for root props / `eng/` / `build/` / `.github/`).
- **Commits**: English; do not mention AI or agent tools in commit messages.
- **Do not** change `eng/Observables.Package.props` version or create tags unless the task explicitly requests a release.

### AI agents

Maintainer and agent-oriented rules (version guards, module boundaries, Nuke targets) are in [AGENTS.md](./AGENTS.md). Agents should treat that file as authoritative for implementation details.

## Releases and versioning

**Compatibility (0.2.2):** nuget.org `0.2.2` Reactive packages may ship domain DLLs that reference R3 without declaring it (verified on Mqtt.Reactive). Do **not** overwrite 0.2.2. **0.3.0** is backend-neutral.

Stable packages are published to [nuget.org](https://www.nuget.org/profiles/Skym) and [GitHub Packages](https://github.com/orgs/Skymly/packages). Install the latest stable version from NuGet; see package readmes for backend-specific dependencies (R3 or System.Reactive).

### Release history (stable)

| Version | Summary |
|---------|---------|
| **0.1.0** | First stable release — eight feature domains, 16 packages (`.R3` + `.Reactive` per domain), public API baseline. |
| **0.1.1** | Stable follow-up — localized **zh-Hans** IntelliSense for Reactive packages. |
| **0.1.2** | Maintenance release — Events incremental generator caching, diagnostic descriptor consolidation, ADR-001 primitives backend decision. |
| **0.1.3** | CI hardening — NuGet consumer smoke job in CI; RestAPI reactive constant unified; E2E port allocation fixed; symbol packages enabled; RestAPI.Reactive project reference aligned; Events Reactive generator constant prefixed. |
| **0.1.4** | Symbol package fix — PDB files included in snupkg (DebugType portable + pack PDBs to lib/ and analyzers/). |
| **0.1.5** | Maintenance release — RestAPI OBS3004 fix (path + [Body]/[Query] parameters no longer falsely rejected); incremental generator cache hit tests across all 8 domains (45 tests). |
| **0.1.6-preview1** | Preview release — NuGet package icon added (hexagon purple→magenta gradient + Rx shape, `PackageIcon` wired into all 16 packages). |
| **0.1.6** | Stable release — package icon; C# keyword identifier escaping in six domain source generators; source generator fail-safe with per-domain internal error diagnostics (OBS2005–OBS9008). |
| **0.1.7** | Stable release — ninth domain **Postgres** (LISTEN/NOTIFY): `Observables.Postgres.R3` / `.Reactive` (+2 → **18** packages); OBS10xxx; PackVerify / nuget-smoke / Public API baselines. |
| **0.1.8** | Tag only — Redis release prep on `main`; Publish skipped (`cursor[bot]` not allowlisted). Superseded by **0.1.9**. |
| **0.1.9** | Stable release — tenth domain **Redis** Pub/Sub: `Observables.Redis.R3` / `.Reactive` (+2 → **20** packages); OBS11xxx; PackVerify / nuget-smoke / Public API baselines. |
| **0.2.0** | Stable maintenance — Shared proxy domain catalog (Analyzers/CodeFixes); `ProxyRegistrationEmitter` + `IoProxyGeneratorPipeline` for ForAttribute IO domains; still **20** packages. |
| **0.2.1** | Patch — RestAPI `IApiResponse` lifetime; IO Reactive subscribe/cancel/dispose races; MQTT hash match; Shared protocol-bridge deepening; still **20** packages. |
| **0.2.2** | Patch — RestAPI HTTP `Send(spec)` bridge and HttpClient ownership; IO cancellation-token names and literal escaping; OBS0002 open-generic proxies; OBS7009 gRPC marshaller types; Events generic/AttachedRouted fixes; still **20** packages. |
| **0.3.0** | Minor — backend-neutral domain runtimes (ADR-003); R3 bridges live in `Observables.<Feature>.R3`; PackVerify rejects undeclared R3 refs; named connections; OBS2006/OBS3008/OBS4009/OBS7010; still **20** packages. |
| **0.3.1** | Patch — OBS9002/OBS10002/OBS11002 name consumer package ids (`Observables.<Feature>.R3` / `.Reactive`); RestAPI sync proxies no longer deadlock on single-thread SynchronizationContext; setters and ref/out/in parameters report each domain's existing OBS*004 instead of silent CS0535; still **20** packages. |
| **0.4.0** | Minor — RestAPI `RestApiCallScope` snapshots per-invocation `HttpRequestMessage` options at proxy entry (precedence: `RestApiSettings.HttpRequestMessageOptions` → entry snapshot → `[Property]`); dependency bumps past October 2026 NuGet advisories (SignalR.Client 8.0.32, System.Text.Json 8.0.6, Cryptography.Xml 10.0.13); still **20** packages. |
| **0.4.1** | Patch — engineering-debt ledger: Events generator accessibility/nameability gating, generic receiver constraints, attached-routed type parameters, and OBS2006 on multi-parent conflicting events; RestAPI dead-code removal, flags-enum formatter crash fix, and duplicate `[Headers]` dedup; `RestApiCallScope` clears null options on netstandard2.0 and unlinks out-of-order disposes; OBS0001 detects conflicts across three backend slots via package-declared `Observables<Feature>Backend_*` keys plus marker/symbol fallback (ADR-005); still **20** packages. |
| **0.5.1** | MQTT transport abstraction, separate MQTTnet 4 and 5 adapters, and a standalone MQTT runtime bring the total to **23** packages. Adds source-generated JSON for RestAPI, MQTT, and Redis and updates R3 to 1.3.1. MQTT applications upgrading from 0.4.x select an adapter and wrap their client before binding a proxy. [MQTT migration](docs/design/mqtt.md#33-传输接口与-mqttnet-适配) |
| **0.6.0** | SSE subscriptions can reconnect, resume with the last event ID, honor server retry hints, share a connection, and send custom request headers. Existing callers keep independent streams. |
| **1.0.0** | Freezes the 0.6.0 runtime and proxy contracts across ten domains and 23 packages. The MQTTnet 4 adapter enters maintenance for security and correctness fixes. |

The `v0.5.0` tag exists, but its original publish failed before packages reached nuget.org; `0.5.1` is the first published revision of the 0.5.x feature set.

Preview builds (`0.1.0-preview*`, `0.1.1-preview*`) were published to NuGet with tags only (no GitHub Release). Details and milestone planning: [docs/ROADMAP.md](docs/ROADMAP.md).

### Package set

Version `1.0.0` includes 23 packages across ten domains. Each domain has an R3 and a Reactive package.

| Package ID | Domain |
|------------|--------|
| `Observables.Events.R3` / `.Reactive` | .NET events (classic + optional routed) |
| `Observables.RestAPI.R3` / `.Reactive` | Declarative HTTP client |
| `Observables.SignalR.R3` / `.Reactive` | SignalR hub proxy |
| `Observables.Mqtt.R3` / `.Reactive` | MQTT topic proxy |
| `Observables.Mqtt` | Backend-neutral MQTT runtime |
| `Observables.Mqtt.MQTTnet4` / `Observables.Mqtt.MQTTnet5` | MQTT transport adapters |
| `Observables.WebSocket.R3` / `.Reactive` | WebSocket client proxy |
| `Observables.Grpc.R3` / `.Reactive` | gRPC `CallInvoker` proxy |
| `Observables.Sse.R3` / `.Reactive` | Server-Sent Events (`text/event-stream`) |
| `Observables.Nats.R3` / `.Reactive` | Core NATS subject proxy |
| `Observables.Postgres.R3` / `.Reactive` | PostgreSQL LISTEN/NOTIFY channel proxy |
| `Observables.Redis.R3` / `.Reactive` | Classic Redis Pub/Sub channel proxy |

Version source of truth: `eng/Observables.Package.props` (`PackageVersion` / `Version`).

### Compatibility from 1.0.0

Observables follows [Semantic Versioning](https://semver.org/) starting with 1.0.0. The 1.x compatibility surface covers public APIs in the NuGet runtime assemblies, documented proxy contracts for supported interfaces, package IDs, and the meaning of published diagnostic IDs.

Minor releases may add compatible APIs, proxy shapes, packages, and diagnostics. Patch releases may correct behavior to match the documented contract. Removing or renaming a public API, invalidating a supported proxy shape, relocating a package under a different ID, or reassigning a published diagnostic ID requires a new major version.

The MQTTnet 4 adapter is in maintenance mode starting with 1.0.0. It receives security and correctness fixes. Future MQTT 5-specific features belong in the MQTTnet 5 adapter. [MQTT transport policy](docs/adr/ADR-004-mqtt-transport-adapters.md)

## Maintainer publishing

Publishing is **tag-triggered** (aligned with [MvvmAIO.Markup](https://github.com/MvvmAIO/MvvmAIO.Markup)): CI does **not** publish on PR or ordinary `main` pushes.

| Release type | Git tag (`v*`) | NuGet | GitHub Release |
|--------------|----------------|-------|----------------|
| Preview (e.g. `0.1.0-preview1`) | Yes | Yes | No |
| Stable (no `-preview` suffix) | Yes | Yes | Yes (maintainer-approved) |

### Steps

1. On `main`, set `eng/Observables.Package.props` **`PackageVersion`** to match the intended tag (`v` + version, e.g. `v0.1.1`).
2. Ensure nuget.org Trusted Publishing is configured for repository owner `Skymly`, repository `Observables`, workflow `release.yml`, and policy creator user `Skym`. GitHub Packages uses the workflow token with `packages:write`; no long-lived `NUGET_API_KEY` repository secret is required.
3. Push an annotated tag:

   ```powershell
   git tag -a v0.1.1 -m "0.1.1"
   git push origin v0.1.1
   ```

4. [`.github/workflows/release.yml`](.github/workflows/release.yml) runs Nuke **`PreparePublish`** on `push` of `v*` tags (test, pack, and `PackVerify`), exchanges a GitHub OIDC token through NuGet Trusted Publishing, then runs **`PushPackages`** for nuget.org + GitHub Packages. Authorized when `github.actor` **or** `github.triggering_actor` is a maintainer (`Skymly` / `wys0610`) — covers maintainer-driven agent tag pushes; unauthorized runs **fail** (not silent skip). Does **not** create a GitHub Release automatically.
5. For stable releases, create a GitHub Release separately if desired. Emergency republish: `workflow_dispatch` with manual `version` (same authorization).

### Local pack and verify

```powershell
dotnet run --project build/_build.csproj -- --target PackVerify --configuration Release
```

Optional manual publish (normally CI handles this):

```powershell
$env:VERSION = '0.1.1'
$env:NUGET_API_KEY = '...'
$env:GITHUB_TOKEN = '...'
dotnet run --project build/_build.csproj -- --target Publish --configuration Release
```

### GitHub Packages feed

Consumers installing from GitHub Packages add a `nuget.config` source:

```xml
<packageSources>
  <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  <add key="github" value="https://nuget.pkg.github.com/Skymly/index.json" />
</packageSources>
<packageSourceCredentials>
  <github>
    <add key="Username" value="YOUR_GITHUB_USERNAME" />
    <add key="ClearTextPassword" value="YOUR_GITHUB_PAT_WITH_PACKAGES_READ" />
  </github>
</packageSourceCredentials>
```

## License

By contributing, you agree that your contributions will be licensed under the same license as the project (MIT — see [LICENSE](LICENSE)).
