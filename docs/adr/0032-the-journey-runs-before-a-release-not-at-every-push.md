# 0032 — The end-to-end journey runs before a release, not at every push

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-21
- **Spec**: D-40

## Context

A pipeline took about thirty minutes, and a change waited for it three times in a row (its pull request, `develop`, `main`): an hour and a half from a change to a published version. The end-to-end journey (`tests/e2e/journey.spec.ts`, ten tests) took 24 of those minutes; the 36 other end-to-end tests took 24 seconds. The journey drives the real extension against a fake assistant: each step waits for a round of the extension, and the shortest interval of the rounds was a minute.

The maintainer decided that such a test is not to be run at every push (2026-12-21).

## Decision

1. **The journey runs on a pull request into `main` (the release) and on demand** (`workflow_dispatch`). A pull request into `develop` and the pushes run the other end-to-end tests. The check keeps its name, `e2e-smoke`, so the required checks do not change.
2. **A test stack may set the rounds in seconds** (`GEMINARR__EXTENSION__TESTROUNDSECONDS`, not set by default, 2 to 60). The end-to-end stack sets five: the journey takes about fifteen minutes instead of 24. What is left is the time the extension takes to read a page, which is calibrated on the real page and is not shortened for a test.
3. **The job has a time budget**: ten minutes without the journey, thirty with it.

## Alternatives considered

- **Run the journey when the reader's files change.** A pull request on the reader would run it at every push again, and an update of a dependency or of the base image, which can break it, would not.
- **Shorten the waits of the extension in a test build.** The journey would then test another extension than the one that ships.
- **A nightly run.** A failure that nobody waits for is easily missed.

## Consequences

- A change that breaks the journey is seen on the release pull request, not on its own pull request. Nothing broken is published, but the correction comes later. This holds because `main` takes a release through a pull request only (the branch rules): a release made another way would need the journey on that way.
- A change to the reader is checked with `gh workflow run ci.yml --ref <branch>`, or locally, before it is presented.
