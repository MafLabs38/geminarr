# 0028: The review agents come from review-kit and follow its rules

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-11-30
- Changes how [ADR 0010](0010-review-findings-are-answered-in-a-register-the-agents-read.md) is applied; its principle stands. The same decision as Orchestrarr's ADR 0064.

## Context

The four review agents, the triage skill and the checker of the register were copies of the organisation's template, each project's drifting from the others. Their instructions did not define their levels nor limit a report, and a pull request of Orchestrarr took eleven rounds of ever more contrived findings. The maintainer asked, on 2026-11-30, for reviews that stay strict on what matters without perfectionism, and for one place to change them for every project.

## Decision

1. **The agents, their rules, the actions that run them and the checker of the register come from `MafLabs38/review-kit`**, a public repository of the organisation, versioned by tags. The two workflows pin a commit of it; Dependabot proposes the next version. Every report says which commit of the kit wrote it.
2. **The rules of the kit bind the agents**: three levels (*blocking* only with a realistic scenario that the agent tried to refute against the threat model and the existing controls; *to fix*; *nit*); form is never more than a nit; at most five findings; a later round reviews what changed since. A fifth agent (`spec-reviewer`) keeps the documentation true.
3. **The project holds what is its own**: `docs/THREAT-MODEL.md` (one page, the maintainer's, summarising `docs/SPEC.md` §11) and its notes for each agent in `.claude/review/`.
4. **Two rounds, then stop** (rule 14).
5. The hardening this repository's workflow had (the model in a job with no write permission, reading the repository only, a job with no model to publish, a report that looks like it carries a secret withheld) is now the kit's, for every project.

## Consequences

- `.claude/agents/`, `.claude/skills/review-triage/` and `tools/review-decisions/` leave this repository; the agents and the skills are installed on the developer's machine by the kit.
- The registers written before keep their levels: the checker reads the older scales as well.
- What the review checks now depends on a second repository: only the maintainer merges into its `main`, and this repository moves to a new version only through a pull request that the maintainer merges.
