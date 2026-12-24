---
name: write-plan
description: Plan a chef-lan feature or fix (backend, website, admin, or several) before any code is written, then hand it to the implementer subagents. Use when the user asks to build, change or fix something in chef-lan, chef-lan-web or chef-lan-admin that is more than a one-line edit.
---

# Write a plan, then delegate

The main session plans and reviews; the implementer subagents in `.claude/agents/` code. A plan is good when an
implementer that starts cold can do the work without guessing, and when every decision in it was confirmed by the user.

## 1. Read before deciding (yourself, not a subagent)

- Read the files the change touches and the nearest existing code that does the same kind of thing. For a broad sweep
  across many files or all three repos, use the read-only `Explore` agent and keep only its conclusions.
- Find the root cause for a bug before proposing a fix (e.g. "`BuyNote` ignores the `ready` flag", not "add a delay").
- Note what the implementer must respect and would not find on its own:
  - **Mechanisms to reuse:** hooks, providers, helpers (`useAuth`, `useHydrated`, `CourseAccess` `ready`, `IClock`, `Vnd`, `Result<T>`, ...).
  - **Constraints:** server HTML cannot know who is signed in; React Activity keeps pages mounted after navigation;
    CLAUDE.md rules for the area (schema boundaries, partial unique indexes, slugs, video links, ...).
  - **Who else uses a shared component or method** (grep / codegraph callers) and what must not change for them.
- Measure when the problem is about speed or size, so the plan has a before number.

## 2. Ask, do not assume

Every open choice goes to the user with AskUserQuestion before the plan is written: behaviour, scope, naming,
defaults. Recommended option first, with "(Recommended)". Each question must stand on its own. Never fill a gap with a
guess, and never add features the user did not ask for.

Tell the user up front if the change needs a **breaking migration** (drop, rename, NOT NULL without default) or a
user-side step (VPS `.env`, Cloudflare, dashboard settings).

## 3. Write the plan file

Where: backend `docs/<feature>/plans/NN-<name>.md` (and a row in `docs/<feature>/spec.md`); website
`../chef-lan-web/docs/plans/NN-<name>.md`; admin `../chef-lan-admin/docs/plans/NN-<name>.md` (and its `docs/spec.md`).
Number after the last existing plan. One plan per repo; a cross-repo feature gets one plan in each.

```markdown
# Plan NN: <what changes, in one line>

Why: the problem in two or three sentences, with numbers if measured.

## Decisions (confirmed)

| | |
|---|---|
| <topic> | <what the user chose, and the reason when it is not obvious> |

## API contract            <!-- only when backend and a frontend are both involved -->

## Build

1. `path/to/file`: what changes, which existing mechanism to reuse, what must stay as it is.
2. ...
3. Tests: which cases, in which test file, mock data to add.

## Done when

The exact commands (build, tests twice for e2e, curl against the local API, a measurement) and any manual check
(375 px viewport, a real iPhone for video or media). Implementation notes added here.

## Implementation notes
```

### The API contract (cross-repo features)

Written once, in the **backend** plan; the website and admin plans link to it instead of copying it. For each endpoint:
method and route, auth (anonymous / customer / staff / either), request and response shape, status codes and error
codes. State the **semantics**, not just field names: what a value means, when a key is absent, what is derived rather
than stored (e.g. `recipesLocked` = "there is a recipe you cannot see"; a non-free video has no `url` key; order status
is computed lazily). Enums travel as strings.

## 4. Delegate

- `be-implementer` for this repo, `fe-implementer` for `../chef-lan-web`, `fe-admin-implementer` for `../chef-lan-admin`.
  Give the plan's absolute path; the agent reads everything else itself.
- Backend first; once its endpoints answer on the local API (check with curl), run the website and admin plans in
  parallel. Run frontend against the contract before the backend only when the contract is small and settled (the
  website's e2e runs on `tests/mock-api.mjs`).
- Never let two agents edit the same files at the same time.

## 5. Review, verify, commit

- Read the whole diff against the plan and the code you read in step 1. Fix small things yourself; send bigger ones
  back to the same agent with SendMessage.
- Re-run the checks you doubt, and check the behaviour yourself (curl, the browser at 375 px). Green tests are not proof.
- Commit locally per repo with a message that says what and why. Push (which deploys) only when the user says so.
- When a gap was found (something the plan or the agent missed), write it down where the next session will read it:
  that repo's CLAUDE.md, a test, or a comment at the spot.
