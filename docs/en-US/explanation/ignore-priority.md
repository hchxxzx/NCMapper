# Ignore Veto Priority

`[MapIgnore]` / `.Ignore()` is the highest-priority veto in mapping configuration: once matched, the annotated property takes no part in any mapping write for that direction — converters, masking, formatting, conditional guards, defaults, and constructor-parameter bindings all do not run, and no compile error is reported (the behaviour is a silent skip; diagnostics supply the signal).

This page covers the decision order, the two-layer exemption structure, and how it relates to the `[MapWhen]` guard family.

## Core Principle

**MapIgnore is the highest-priority veto**: no other mapping declaration can override it. On an ignored property, the mapping declarations never execute (both channels: attribute-side `[Convert]` / `[Mask]` / `[MapFormat]` / `[MapWhen]` / `[MapDefault]`, and the Fluent-side equivalents `.Convert()` / `.Mask()` / `.Format()` / `.MapWhen()` / `.Default()`, are all vetoed by `[MapIgnore]` / `.Ignore()`) — not "execute then get ignored", but never reached at all.

> **Channel boundary**: Attribute-level mapping-configuration annotations are consumed only for type pairs carrying a `[MapFrom]` anchor; Fluent-only pairs (no `[MapFrom]`) carry declarations via registry details — attribute-level annotations on the DTO (including `[MapIgnore]`) are not read.

Forms that violate this principle get an explicit diagnostic (`NCMAP056` / `NCMAP057`) rather than passing silently.

## Two-Layer Exemption Structure

Exemption works at two layers, and **the attribute-level veto is never exempted by the global layer**:

| Layer | Declared at | Scope | Can it exempt an attribute-level `[MapIgnore]`? |
|---|---|---|---|
| Global list | `[NCMapperOptions(GlobalIgnore=...)]` / `MapOptions` | Applies across types by property name | **Yes** — the global list is a "default ignore" and can be exempted by an explicit mapping declaration |
| Attribute level | `[MapIgnore]` on the property / Fluent `.Ignore()` | That property only | **No** — it is explicit intent; `OverrideIgnore` does not exempt it either (co-declaration reports `NCMAP022`) |

**How to read it**: global list ⊂ attribute-level veto. A global ignore is a convenient default; an attribute-level ignore says "I explicitly do not want this" — and that gives no declaration a back door.

## Decision Order

A target property passes three gates on its way to a written value. **A veto at any gate is never overturned by a later gate**:

1. **Property-traversal gate** — properties with a both-directions ignore (`[MapIgnore]` without arguments / `[MapIgnore(Direction.Both)]` / `.Ignore()`) are excluded here and **never enter the target-property candidate set**. This is the most thorough form of veto: the property leaves no trace in the generated mapper, not even a placeholder (`required` members are the exception, below).
2. **Direction-skip gate** — directional ignores (`Direction.ToDto` / `Direction.ToEntity`) stay in the candidate set and are evaluated per mapping direction at code-generation time: a hit on the current direction skips the whole entry (the guard is skipped with it).
3. **`required` placeholder exception** — C# 11 `required` members must appear in the object initializer, otherwise compilation fails with `CS9035`. So `required` + `[MapIgnore]` **emits a placeholder assignment** (`Prop = default(T)` or `null`), and that placeholder is the final value — it is the minimal action that satisfies the compiler contract, not a mapping write. When the placeholder becomes the final value, `NCMAP048` reports it.

**Constructor-parameter bindings are subject to the same rule**: when `.MapCtorParam` explicitly binds an ignored property, that parameter takes the default value instead of the source value — a three-level fallback: the constructor parameter's explicit default (if declared) > `null` for reference types > `default(T)` for value types; and reports `NCMAP056` (Warning). The record deep-copy constructor path behaves the same way — the constructor and non-constructor paths produce consistent results for the same `[MapIgnore]` property (both land on the default value), so behaviour does not diverge by path.

## MapWhen Family Is Structurally Isomorphic

`[MapWhen]` guards and `[MapIgnore]` are **two structurally isomorphic declaration kinds** (veto vs. condition) with the same decision rules:

- **A directional hit is reported**: when `[MapIgnore(ToDto)]` and `[MapWhen]` are co-declared and the current direction hits the ignore, the guard declaration is inert in that direction — `NCMAP057` (Info) reports that the guard will not execute. If the direction does not hit (the ignore is inert), nothing is reported and the guard works normally.
- **A both-directions ignore makes the guard unreachable**: with `[MapIgnore(Both)]` + `[MapWhen]`, the guard can never reach its execution point in any direction — `NCMAP057` is reported.
- **Condition stripping in the reverse direction**: under `[MapIgnore(ToDto)]` + `[MapWhen]`, the forward direction skips the whole entry (guard skipped with it), while the reverse direction assigns unconditionally (the conditional guard is stripped). See [Reverse Mapping Semantics §7.3](reverse-mapping-semantics.md) for the full direction matrix.

**Why `NCMAP057` exists**: ignore-beats-everything is intentional, but "annotated yet inert" must be visible — otherwise you would assume your `[Convert]` / `[MapWhen]` is doing something. `NCMAP057` is Info level: it informs without blocking.

## Known Exceptions

There are no known exceptions where Ignore fails to take effect. Historically the constructor-parameter path (`.MapCtorParam` bindings) and the record deep-copy path each bypassed the veto; both were fixed in the same batch and now behave consistently.

If a new bypass form is found, treat it as a defect (fix the behaviour) rather than preserving it through a documentation exemption.

## Related

- [Reverse Mapping Semantics](reverse-mapping-semantics.md) — direction combination table (§7.3)
- [Diagnostic Rules Overview](../diagnostics/rules.md) — `NCMAP022` / `NCMAP048` / `NCMAP056` / `NCMAP057`
