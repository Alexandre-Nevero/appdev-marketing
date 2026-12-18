# ADR-0001 — Local Tools and Review-First Approval

Date: 2026-11-16. Status: Proposed. Related decision: DEC-001.

Status note (2026-12-18): implemented in `src/RoughCut.Web`. DEC-004 later widened input support to normalize phone footage.

## Context

The selected workflow requires C#/MVC and prefers freely usable automation. Research identifies local transcription and rendering options but establishes neither editing usefulness nor semantic safety.

## Proposal and Alternatives

Use the architecture specified in [FRD §5](../frd.md#5-technical-contract-and-proposed-limits): local processing, durable work and exact human approval. A separately installed CLI reuses available tools; Whisper.net remains an alternative, not an extra mandatory dependency. Hosted APIs add fees/network dependencies, and an LLM cannot authorize deletion or certify meaning.

## Consequences and Reversal

Setup, native-process safety, model provenance and distribution licensing remain necessary. Narrow input support excludes some phone footage. Revisit integration after real-media tests, and framework choice if coursework requires something else. This proposal does not override the draft specifications or claim implementation evidence.
