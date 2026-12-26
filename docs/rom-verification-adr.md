# ADR, No-Intro ROM verification architecture contract

## Status

Implemented as the ROM Check page. "What was built" below says where the first
implementation is narrower than the original contract.

## Context

Gamarr needs a generic No-Intro verification design for ROM libraries — one that
works across every No-Intro-backed system without bending current game file
behavior into ROM-specific rules.

The architecture scope is generic No-Intro systems. Game Boy Advance and
Nintendo DS serve as the first validation examples because they already exhibit
the ZIP-heavy and mixed ZIP-plus-raw shapes that v1 must handle. Switch is
deferred: its TitleID-driven metadata model is a separate problem.

## Decision summary

Gamarr keeps a separate ROM verification aggregate for No-Intro-backed systems.

- It does not reuse `HasFile` or wanted semantics, and nothing in it changes
  them. This ADR acts as the migration guard for those legacy concepts.
- ZIP verification is read-only. It does not imply extraction or an import
  overhaul.
- Catalog truth comes from automatic pinned upstream DAT or catalog sync, with
  visible source, version, and last-sync metadata, plus a manual refresh action.

## What was built

- **Scope** is the game files Gamarr already knows, on games whose platform has
  a loaded catalog. A game set to the generic `Nintendo` or `PlayStation`
  platform is not checked: those also stand for consoles without a catalog.
  There are no separate verification roots; files Gamarr does not know about
  are not looked at.
- **Trigger** is the `CheckRoms` command, started by the user. It is never
  scheduled, since the first run reads every file in scope.
- **Results** are one row per game file, replaced as a whole by each run. A run
  that fails, or finds none of the files on disk, leaves the previous rows.
- **Hashing** is shared with component matching (`GameFileHashes`): the triplet
  describes the ROM, which for a `.zip` is the file inside it, and is reused
  while the file's size and last-write time are unchanged.
- **Matching** is SHA1, else MD5, else CRC32, against every loaded catalog, so
  a dump listed under a sibling system (Game Boy and Game Boy Color) is not
  called unknown.
- **Missing** (catalog entries the library does not have) is not reported or
  stored: it is thousands of rows per system, for a library that was never
  meant to hold the whole set.

## Data model boundary

The No-Intro feature owns its own catalog and result tables.

The existing game and game-file model remains separate. A result refers to the
game file it describes, and nothing reads a result to decide whether a game is
present, wanted or monitored.

- Do not implicitly reuse `HasFile` as proof that a ROM is verified.
- Do not reuse existing wanted semantics.

If a later implementation needs a compatibility bridge, it must be an explicit
migration path, not hidden semantic reuse.

## Verification status table

| Status | Meaning | Notes |
| --- | --- | --- |
| Verified | The ROM hash matches a loaded catalog entry, and the filename matches the selected rename profile | Names are only checked under the two No-Intro profiles; under any other, Gamarr's own naming applies and no name is wrong. A zip goes by the ROM's name with `.zip` |
| Name mismatch ("Wrongly named") | The ROM hash matches a loaded catalog entry, but the filename differs | Relative to the selected rename profile |
| Unknown | The ROM hash matches no loaded catalog entry | When the filename is that of an entry, the reason says the contents differ |
| Bad dump | The ROM hash matches a catalog entry flagged as a bad dump | Takes precedence over Verified. The libretro DATs carry no such flags, so with the default sources this does not occur |
| Not checked | Nothing could be compared | Says why: folder, missing, unreadable, damaged or unsupported archive, more than one file in a zip, a file type the catalog does not list, or a disc image on a console whose catalog only lists downloads |
| Duplicate | Orthogonal flag: more than one checked file resolves to the same catalog entry | Does not replace the status |

A file that could not be compared is never reported as Unknown or Bad dump.

## ZIP/raw matching rules

The authoritative verification unit is the normalized catalog ROM entry derived
from raw ROM bytes.

- Loose files are hashed from the raw ROM payload.
- ZIP verification is read-only. It does not imply extraction, import, or an
  archive-management overhaul.
- ZIP-contained matching hashes the selected ROM payload inside the archive
  against the same catalog truth used for loose files.
- Raw and ZIP matches converge on the same canonical ROM entry when the payload
  bytes are the same.
- A zip with more than one file is Not checked, as are other archive formats.
- A successful ZIP match grants no separate import semantics, extracted-file
  lifecycle, or ownership change.

## V1 enablement matrix

| Area | V1 decision |
| --- | --- |
| Architecture scope | Generic No-Intro systems architecture scope |
| Platforms | Every platform with a loaded catalog |
| Catalog source | Automatic pinned upstream DAT or catalog sync |
| Catalog visibility | Show source, version, last-sync, last-attempt, and refresh failure state |
| Refresh behavior | Keep prior good catalog data visible on failed refresh, allow manual refresh |
| Verification inputs | Raw ROM files and ZIP-contained ROM payloads |
| Naming behavior | Keep current Gamarr naming as default, add No-Intro-aware profile evaluation |
| Missing scope | Not built |
| ZIP behavior | Read-only verification only |
| Switch | Deferred |

## Automatic upstream catalog policy

The approved owner decision is automatic pinned upstream DAT or catalog sync,
not an unresolved default.

- The system stores the upstream source identity, pinned version or revision,
  last successful sync, last attempted sync, and failure state.
- The UI and API must expose visible source, version, and last-sync details.
- Manual refresh is available.
- A failed refresh attempt must not silently replace or clear the prior good
  catalog snapshot.

## Validation examples

Game Boy Advance and Nintendo DS are the first validation examples for v1
because they prove the generic design against real library shapes.

- GBA validates ZIP-heavy libraries, numbered by-id naming, and non-retail
  subsets.
- Nintendo DS validates mixed raw `.nds` and ZIP libraries, plus additional
  subset folders.
- These examples validate the architecture. They do not narrow it to only those
  two systems.

## Explicit non-goals

- No implicit reuse of `HasFile` or existing wanted semantics.
- No archive extraction workflow change.
- No ROM import overhaul.
- No forced bulk rename of existing ROM libraries.
- No assumption that current folder names are authoritative catalog truth.
- No Switch implementation in v1. Switch is deferred.

## Consequences

This boundary keeps today's game and file behavior stable while making room for
ROM-specific verification truth, duplicate detection, and profile-relative
naming checks. It also keeps ZIP support narrow and safe, because verification
stays read-only in v1.
