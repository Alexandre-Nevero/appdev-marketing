# ADR-0002 — Opt-in Cloud Hosting

Date: 2026-12-09. Status: Accepted. Related decision: DEC-002. Hosting target narrowed to Azure for Students (App Service + Azure SQL) by [ADR-0003](ADR-0003-course-required-stack.md); the Render Free target is withdrawn.

Status note (2026-12-18): the code has no dynamic platform proxy fallback. Forwarded headers are trusted only from loopback and `Network:KnownProxies`/`Network:KnownNetworks`; with neither set, the proxy is not trusted and the app logs a warning ([deploy](../deploy.md)). The FRD §5.3 and §5.1 overlay is reconciled into the FRD.

## Context

[FRD §5.3](../frd.md#53-access-native-processes-and-private-media) specifies owner-local operation on loopback only, with no public deployment. [FRD §5.1](../frd.md#51-minimal-architecture-and-free-dependencies) requires dependency source, build flags, version, and license to be inventoried, and warns that FFmpeg's effective license depends on the actual build. Free hosting on Render (Docker) and Azure for Students (App Service Linux F1) requires loopback and migration settings that differ from the owner-local defaults. See [deploy](../deploy.md).

## Proposal and Alternatives

Allow an explicit opt-in cloud hosting mode, while preserving owner-local loopback operation as the default.

- Owner-local default (unchanged): `Network:LoopbackOnly=true`, `Storage:AutoMigrate=false`. Loopback-only access remains the default for local runs.
- Opt-in cloud mode (only when explicitly configured): `Network:LoopbackOnly=false`, `Storage:AutoMigrate=true`, with the `/healthz` health check. Optional `Owner:SeedUsername`/`Owner:SeedPassword` seed the owner at startup. Targets are Render Free (Docker) and Azure for Students App Service Linux F1.

This decision scopes its override of FRD §5.3 ("Owner-local operation on loopback only; no public deployment") strictly to deployments that explicitly opt in via configuration (`Network:LoopbackOnly=false`). It does not change the FRD default, and it does not permit public deployment by default. The scoped override is recorded as an active decision overlay in [index §0.5](../index.md#05-active-decision-overlays) pending reconciliation into FRD §5.3.

Forwarded-header trust behind a reverse proxy is a trade-off. `Network:ForwardLimit=1` by default trusts only one proxy hop. Operators may set `Network:KnownProxies` and/or `Network:KnownNetworks` to allowlist trusted proxies and networks. When allowlists are unset, a dynamic platform proxy fallback applies trusted platform proxies, which is convenient on Render and Azure but requires the operator to understand that forwarded headers are trusted from platform infrastructure. Prefer explicit allowlists where the proxy addresses are known.

Container FFmpeg dependency and license inventory (resolving FRD §5.1 for the container image): the `Dockerfile` installs the Debian container `ffmpeg` package via `apt-get` from the official Debian repositories (FFmpeg >= 6.0, including both `ffmpeg` and `ffprobe`). The effective license is GPLv2+/GPLv3+ depending on the Debian build flags; it is not assumed LGPL-only. The container image is built and deployed by the owner rather than redistributed as a standalone binary bundle. Evidence and primary sources remain in the [research record](../../research/2026-11-16-rough-cut-local-automation.md).

Alternatives considered: keeping FRD §5.3 absolute with loopback-only operation and no cloud hosting; requiring a hand-built or vendored FFmpeg binary; assuming an LGPL-only FFmpeg build. Each was rejected in favour of an explicit, scoped opt-in and a package-manager-sourced FFmpeg whose license is recorded as above.

## Consequences and Reversal

Cloud mode exposes the signed-in, owner-only application to a platform hostname: operators must set a unique seed password, understand ephemeral container disk, and accept reverse-proxy forwarded-header trust (mitigated by `ForwardLimit` and the `KnownProxies`/`KnownNetworks` allowlists). Owner-local operation is unaffected unless the operator explicitly opts in. The Debian FFmpeg package must be kept patched through the base image, and its GPLv2+/GPLv3+ terms apply to the container image as built from Debian packages.

Reversal: remove the Accepted overlay by reconciling FRD §5.3 and §5.1, set `Network:LoopbackOnly=true` and `Storage:AutoMigrate=false`, and supersede this ADR with a new Accepted record rather than rewriting it. This decision does not alter review-first approval, media privacy, or any BR rule.
