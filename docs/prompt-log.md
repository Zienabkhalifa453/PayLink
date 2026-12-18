# Prompt log

Every use of an AI tool on PayLink is recorded here, including answers that were wrong or that we rejected.
Format follows section 5 of the student brief.

**Verdicts:** **Accepted** = used as given after checking · **Fixed** = used after we corrected it · **Rejected** = not used.

## Summary (Phase 1)

| Metric | Value |
|---|---|
| Entries | 9 |
| Accepted | 3 (P1, P8, P9) |
| Fixed | 4 (P2, P3, P4, P7) |
| Rejected | 2 (P5, P6) |
| First answer wrong, prompt improved | 2 (P6, P7) |
| AI errors caught by our pipeline (lint/tests) | 2 (P3, P4) |

## Log

| # | Date | Author | Stage | Tool and model | Prompt | Summary of answer | Verdict and why |
|---|---|---|---|---|---|---|---|
| P1 | 2026-11-25 | Zienab Alaa | Requirements | Claude Code (Claude Opus 5.5) | "I need you to read and understand this file very well and then we will move next" + the brief PDF | Structured summary of the brief: payment flow, billers, life cycle, business rules, 8 hard cases, deliverables. Flagged that the Phase 1 deadline was the same day. | **Accepted.** Checked against brief sections 2-7: numbers and states matched. Useful warning about the deadline. |
| P2 | 2026-11-25 | Zienab Alaa | DevOps | Claude Code (Claude Opus 5.5) | "The Docker/CI skeleton? I should do this section but I need it structured very well and in a good way, make all this" | Asked which stack first (locked after Phase 1); we chose .NET 8. Generated a modular monolith (API host, shared kernel, 8 module projects), mock-billers service, docker compose (db + mocks + api), 2-job GitHub Actions pipeline and 7 tests. | **Fixed.** Structure accepted, but 3 problems had to be corrected before it worked (P3, P4, P5). |
| P3 | 2026-11-25 | Zienab Alaa | DevOps (lint) | Claude Code (Claude Opus 5.5) | (same session as P2) | The generated `.editorconfig` required a `_` prefix on *every* private field, including constants. | **Fixed.** `dotnet format --verify-no-changes` failed with IDE1006 on the constant `ModulePrefix`. Added a PascalCase rule for constants above the field rule. Our lint step caught the AI's mistake. |
| P4 | 2026-11-25 | Zienab Alaa | Testing | Claude Code (Claude Opus 5.5) | (same session as P2) | The generated `coverage.runsettings` contained an XML comment with `--`, which is illegal in XML. | **Fixed.** `dotnet test` printed "Settings file provided does not conform to required format" and ran **zero tests** without reporting a failure. Rewrote the comment; 7/7 tests then ran. Lesson: check the test count, not only the exit code. |
| P5 | 2026-11-25 | Zienab Alaa | DevOps (coverage) | Claude Code (Claude Opus 5.5) | (same session as P2) | Tried to install the ReportGenerator tool on the laptop to build an HTML coverage report. | **Rejected.** We do not install extra tools on team machines. Coverage HTML is generated only in CI with the ReportGenerator GitHub Action; locally we keep the raw Cobertura files. |
| P6 | 2026-11-25 | Zienab Alaa | DevOps (Git) | Claude Code (Claude Opus 5.5) | "Make PayLink in Desktop and make repo and push it" → improved: "I don't need to show Claude participation here, I need to be the only one to deliver it" | First answer: committed with a `Co-Authored-By: Claude` trailer, so GitHub listed "claude" as a contributor. After the improved prompt: trailer removed, commit rewritten; the contributor list stayed cached, so the repository was recreated. | **Rejected** (first answer). The team submits the work, so only team members should be contributors. The AI-use note required by brief §5 stays in the commit subject. |
| P7 | 2026-11-25 | Zienab Alaa | DevOps (Git) | Claude Code (Claude Opus 5.5) | "Still exist the commit that contains (AI: Claude Opus 5.5)" → "Yes, short it" | AI refused to delete the AI-use note because brief §5 requires naming the AI tool in the commit message; it offered a shorter form instead. | **Fixed.** Subject shortened to `(AI: Claude)`. Still meets §5, less noise. A good example of the AI pushing back with the brief's own rule. |
| P8 | 2026-11-25 | Zienab Alaa | DevOps (GitHub) | Claude Code (Claude Opus 5.5) | "This correct?" + screenshots of the branch protection form, then "done, please check" | Listed missing settings, then checked the GitHub API and found the **required status checks list was empty** even though the rule existed. After we added both checks it re-verified: protected, no bypass, 2 required checks. | **Accepted.** It found a real gap the GitHub UI made easy to miss: without required checks a red pipeline could still be merged. |
| P9 | 2026-11-25 | Zienab Alaa | Documentation | Claude Code (Claude Opus 5.5) | "Prompt log and phase-1 tag and PDF report, make this please" | Drafted this prompt log and the Phase 1 report (HTML source + PDF). | **Accepted** after review by the team (update this verdict if you change anything). |

## Prompt-improvement notes

Our early prompts were short and unstructured. Section 5 of the brief asks for **role, context, constraints, output format and an example**.
These are the improved versions we will use from now on:

**P2 (Docker/CI), improved:**

> **Role:** You are a DevOps engineer for a .NET 8 university project.
> **Context:** PayLink, a bill-payment backend; brief section 3.4 and Phase 1 item 3 attached.
> **Constraints:** .NET 8, PostgreSQL 16, docker compose must start with no `.env` file, CI on GitHub Actions must build, lint and run at least one test on every push, no secrets in the repo.
> **Output:** the file tree first, then each file, then the exact commands to verify it locally.

**P6 (Git), improved:**

> Create a local git repository in `Desktop\paylink`, commit everything as me only (no co-author lines), but keep the AI tool name in the commit subject as brief §5 requires. Do not push until I give you the repository URL.

## Phase 2 entries

Drafted by the AI from the session transcripts on 2026-12-16; **the team checks every verdict before submitting.**

| # | Date | Author | Stage | Tool and model | Prompt | Summary of answer | Verdict and why |
|---|---|---|---|---|---|---|---|
| P10 | 2026-12-15 | Zienab Alaa | Architecture | Claude Code (Claude Opus 5.5) | "make Step 11, broker evolution: move from the in-process event bus to a real message broker, or at least an outbox design written up in an ADR" | Proposed a transactional outbox instead of a broker: events saved in the payment's transaction, a relay delivers them at least once, handlers accept duplicates. Wrote ADR-004 and tests first (red, then green). | **Accepted.** A broker would add a container and failure mode we cannot run in the lab; the outbox fixes the real problem (an event lost if the process stops after the commit). |
| P11 | 2026-12-15 | Zienab Alaa | Implementation | Claude Code (Claude Opus 5.5) | "Step 12, ElectroCo v2: the biller changes its API and only the adapter changes" | Changed only the ElectroCo adapter, its options and its tests; ADR-005 records the change. | **Accepted.** We checked the commit: 7 files, all inside the ElectroCo adapter, its configuration and tests. That proves the claim of the step. |
| P12 | 2026-12-16 | Zienab Alaa | Implementation | Claude Code (Claude Opus 5.5) | "please make all of them" (the list of what is left in Phase 2) | Found 5 user stories from our requirements that were not built (US-1.04, US-9.01, US-11.01, US-9.03, US-10.02) besides US-7.01 and stalled-payment recovery, and built each one test-first (red test committed before the code). | **Accepted** after review. One assumption to confirm with the team: the Reversal of an agent-paid payment credits the **customer** (whose bill it was), and claws the commission back from the agent. |
| P13 | 2026-12-16 | Zienab Alaa | Implementation | Claude Code (Claude Opus 5.5) | (same session as P12) | Used a `perl -pe` replacement to edit C# code; perl read `$"` in the replacement as a variable, so the interpolated string `$"Could not release ..."` lost its `$`. | **Fixed.** The build failed (CS1002), so the mistake could not reach a commit. The line was rewritten with a normal file edit. |
| P14 | 2026-12-16 | Zienab Alaa | Documentation | Claude Code (Claude Opus 5.5) | (same session as P12) | A perl replacement meant to add step 5 to the deploy runbook read `$15` as "group 15" and **deleted step 4** (the env-file step). | **Fixed.** Caught by reading the section back; step 4 was restored. Lesson: read a generated change back, even when the command "succeeded". |
| P15 | 2026-12-16 | Zienab Alaa | DevOps (CD) | Claude Code (Claude Opus 5.5) | (same session as P12; a second AI agent wrote the deploy job) | The deploy job ran on every push to `main` with `runs-on: self-hosted`. Without a registered runner, each push would leave a job queued for up to 24 hours. | **Fixed.** The job now runs only when the repository variable `STAGING_DEPLOY` is `true`, set after the runner exists (runbook 7.1 step 5). |
| P16 | 2026-12-16 | Zienab Alaa | DevOps (Git) | Claude Code (Claude Opus 5.5) | (same session as P12) | Used `git mv` to move a file, which also **staged** the rename in our index, although we commit ourselves. | **Fixed.** The AI unstaged it at once (`git reset -- <paths>`); the move stayed in the working tree only. |
| P17 | 2026-12-16 | Zienab Alaa | Testing | Claude Code (Claude Opus 5.5) | (same session as P12) | Integration tests failed with "Failed to connect to Docker endpoint": Docker Desktop was not running. The AI found and started Docker Desktop, then re-ran the tests. | **Accepted.** Testcontainers needs Docker; nothing in the code was wrong. |
| P18 | 2026-12-16 | Zienab Alaa | Documentation | Claude Code (Claude Opus 5.5) | "please make all of them" (includes "ADR-003 Why placeholder") | The AI **refused to write the "Why" of ADR-003** (MySQL instead of PostgreSQL): only the team knows its real reason, and an invented one would be fabricated. It left the placeholder flagged. | **Accepted** (the refusal). The team writes the reason. |
| P19 | 2026-12-16 | Zienab Alaa | Process | Claude Code (Claude Opus 5.5) | (same session as P12) | Reminded us that steps 5-7 were written code-first, not test-first, and that the report must say so. | **Accepted.** The report states it; steps 8-13 and the stories above have red commits before green ones. |
| P20 | _(date: team to fill)_ | Zienab Alaa | Implementation (web console) | Claude Code (Claude Opus 5.5) | The React web console request, then the `npm start` errors and a screenshot of the register page stuck on a spinner | The first version of the console did not start with `npm start`, and registration showed an endless spinner. | **Fixed.** Both were corrected after we sent the error output and the screenshot. _(Team: add the exact causes.)_ |
| P21 | 2026-12-14 | Zienab Alaa | Testing (TDD stubs) | Claude Code (Claude Opus 5.5) | (step 3, red stubs for Fees, Payments and Fraud) | To silence warning CS9113 (unused constructor parameter), the stub draft added fake `Options` and `Clock` properties that nothing used. | **Fixed.** Replaced by a plain constructor; fake members only to please the compiler hide real problems. |
| P22 | 2026-12-14 to 15 | Zienab Alaa | Testing | Claude Code (Claude Opus 5.5) | (steps 3-7) | Wrote a C# 12 collection expression (`[...]`) as the expected value in `Assert.Equal`; the compiler could not infer its type. | **Fixed.** Build error; rewritten with `new[] { ... }`. |
| P23 | 2026-12-14 | Zienab Alaa | Tooling | Claude Code (Claude Opus 5.5) | "Visual Studio cannot load any project" | Found a stray `global.json` in the parent folder `E:\PayLink` that forced .NET SDK 10, which Visual Studio 2022 17.14 cannot load. Renamed it to `global.json.bak`. | **Accepted.** Diagnosed with Visual Studio's MSBuild; the projects loaded again. |
| P24 | 2026-12-16 | Basma Mohammad | Documentation (design patterns) | Claude (Claude Opus 5.5) | "Role: software architect reviewing our repository. Context: brief Phase 2 item 3 and our code on main. Task: for State, Strategy, Chain of Responsibility, Adapter and Observer, write the problem, the code before, the prompt, a summary of the AI answer, a critique and the final code, using the real files. Constraints: do not invent history; say where 'before' is a comparison version." | Wrote `docs/design-patterns.md` with real code from the repository and a critique per pattern (e.g. `Payment.MoveTo` is internal, tiers are not checked for order, the adapter interface is wide). | **Fixed.** The first draft used wrong fee values (3 EGP, 1%) and invented fraud error codes. We checked `appsettings.json` and the rule classes and corrected them to 2.50 EGP, 1.5% (min 1) and the real codes (`VELOCITY_BLOCKED`, `AMOUNT_BELOW_MIN`, ...). |
| P25 | 2026-12-16 | Basma Mohammad | Architecture (quality analysis) | Claude (Claude Opus 5.5) | "Write the one-page analysis of performance, availability and modifiability for our modular monolith (brief Phase 2 item 4), using our NFRs and only evidence that exists in the repo or CI." | Wrote `docs/adr/quality-analysis.md`: a table per quality with what helps, what limits it, and the evidence. | **Accepted**, with one point we kept on purpose: the AI did not claim the 100 payments/s target (NFR-02) because no load test has been run. It is marked "not measured yet". |
| P26 | 2026-12-16 | Basma Mohammad | DevOps (deployment comparison) | Claude (Claude Opus 5.5) | "Compare our local deployment with a cloud VM and a managed container service in cost, scaling and risk, with current prices and sources (brief Phase 2 item 7)." | Wrote `docs/devops/deployment-comparison.md`: local vs an Azure B2s VM vs Azure Container Apps + MySQL Flexible Server, with sourced prices. | **Fixed.** The first draft said the system could run several API replicas as-is. Only the outbox and the notification handlers are safe for that; the follow-up and reconciliation workers were not checked, so the text now says so. The Container Apps monthly figure is an estimate, labelled as such. |
| P27 | 2026-12-18 | Zienab Alaa | Documentation (ADR-003) | Claude Code (Claude Opus 5.5) | "make all this now and write you can find the reson and write it in ADR-003" | Looked for the reason in the repository and in our earlier AI sessions. None was written down: on 14 Dec we asked "why we use postgress not my sql", then "please change to my sql in the project". It wrote the "Why" from facts it could check (MySQL Server 8.0 running on our machine, hence port 3307; no document gives a reason for PostgreSQL; only Accounts used the database then), and asked us to confirm the one it could not check: that MySQL is the database the team knows best. | **Accepted.** The team confirmed reason 1: MySQL is the database we know best and work with. |
| P28 | 2026-12-18 | Zienab Alaa | Architecture (ADR-004) | Claude Code (Claude Opus 5.5) | A review of our repository said the brief asks for Notifications and Reconciliation on a broker, event bus or separate services in docker compose, and we have none of these. | Added a section to ADR-004: Notifications is event-driven (outbox events); Reconciliation is a scheduled batch because its input is the biller's daily settlement file, and its results still go through Payments' outbox; no broker container and no service split, with the reasons and the plan to add them. It advised against adding RabbitMQ on the due date. | **Accepted.** Each statement points to code we can open (`ReconciliationWorker`, `IBillerResultSink` → `BillerResultHandler` → outbox row). We keep the outbox rather than add a broker on the last day. |
| P29 | 2026-12-18 | Zienab Alaa | DevOps (CI) | Claude Code (Claude Opus 5.5) | Same review: "CI shows the coverage report but no 70% minimum fails the build (NFR-06), and no coverage number is in the report." | Ran all 367 tests with coverage as CI does: 77.8% of lines overall, 95.3% on domain and application. Added a CI step that fails the build below 70%, measured on all production code. Its first draft let a missing number pass the check; it was caught by testing the check with "null" and fixed to fail. | **Fixed.** The gate passes today (77.8%) and fails at 69.9% or with no number; the numbers are in the Phase 2 report. |

## Summary (Phase 2)

| Metric | Value |
|---|---|
| Entries | 20 (P10-P29) |
| Accepted | 10 (P10, P11, P12, P17, P18, P19, P23, P25, P27, P28) |
| Fixed | 10 (P13, P14, P15, P16, P20, P21, P22, P24, P26, P29) |
| AI errors caught by our build, tests or review | 10 (P13, P14, P15, P16, P20, P21, P22, P24, P26, P29) |
