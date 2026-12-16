# DevOps foundation (Phase 1)

This page describes how PayLink is built, tested and run, and how the team works on the repository.

## 1. Repository layout

```
paylink/
├── src/
│   ├── PayLink.Api/                 API host (composition root): OpenAPI, health checks, module wiring
│   ├── PayLink.SharedKernel/        Types every module may use (IModule contract; Money later)
│   └── Modules/                     One project per module; modules never reference each other
│       ├── PayLink.Modules.Accounts            Accounts and Wallet
│       ├── PayLink.Modules.Catalog             Biller Catalog
│       ├── PayLink.Modules.Payments            Payment Processing
│       ├── PayLink.Modules.BillerIntegration   Biller Integration (adapters)
│       ├── PayLink.Modules.Fees                Fees and Commissions
│       ├── PayLink.Modules.Notifications       Notifications
│       ├── PayLink.Modules.Fraud               Fraud Checks (extra)
│       └── PayLink.Modules.Reconciliation      Reconciliation (extra)
├── mocks/PayLink.MockBillers/       Mock ElectroCo, AquaCo, TopUpNet, NetCo servers
├── tests/
│   ├── PayLink.Api.IntegrationTests/  Boots the real API in memory
│   └── PayLink.ArchitectureTests/     Enforces module boundaries
├── docs/                            Requirements, design, ADRs, prompt log
├── .github/                         CI workflow, PR and issue templates
├── docker-compose.yml               db + mock-billers + api
├── Directory.Build.props            Shared compiler/lint settings (warnings = errors)
├── Directory.Packages.props         All NuGet versions in one place
├── coverage.runsettings             Coverage collection settings
└── .editorconfig                    Code style used by the linter
```

## 2. Runtime view (docker compose)

```mermaid
flowchart LR
    client([Client / Swagger UI]) -->|":5080"| api[api<br/>PayLink.Api]
    api -->|SQL| db[(db<br/>MySQL 8.4)]
    api -->|HTTP| mocks[mock-billers<br/>ElectroCo / AquaCo / TopUpNet / NetCo]
    client -.->|":5090"| mocks
```

| Service | Image | Host port | Health |
|---|---|---|---|
| `db` | `mysql:8.4` | 3307 (3306 inside the network) | `SELECT 1` over TCP as the app user |
| `mock-billers` | `paylink/mock-billers` | 5090 | `GET /health/live` |
| `api` | `paylink/api` | 5080 | `GET /health/live` (process), `GET /health/ready` (database) |

Start order is enforced: `api` waits until `db` and `mock-billers` report healthy.

## 3. CI pipeline (`.github/workflows/ci.yml`)

Runs on every push to any branch, on pull requests to `main`, and on `phase-*` / `final` tags.

```mermaid
flowchart LR
    A[Checkout] --> B[Restore] --> C[Lint<br/>dotnet format] --> D[Build<br/>warnings = errors] --> E[Test + coverage] --> F[Coverage report<br/>job summary + artifact]
    F --> G[Build Docker images] --> H[compose up --wait] --> I[Health checks<br/>live, ready, mocks, OpenAPI] --> J[Tear down]
```

| Stage | What fails the pipeline |
|---|---|
| Lint | Any formatting or code-style difference from `.editorconfig` |
| Build | Any compiler or analyzer warning |
| Test | Any failing test |
| Docker | An image that does not build, or a container that is not healthy within 180 s |
| Health checks | API not live, database not reachable, mock billers down, or no OpenAPI document |

Phase 2 adds a third job, `Deploy to staging (self-hosted)`, on pushes to `main` and on `phase-*` / `final` tags: see [section 7](#7-deploy-and-rollback-phase-2-step-13).

## 4. Branch protection and PR rules (set once in GitHub)

**Settings → Branches → Add branch ruleset** (or classic *Add rule*) for `main`:

1. **Require a pull request before merging**
   - Required approvals: **1** (a teammate other than the author)
   - Dismiss stale approvals when new commits are pushed
   - Require conversation resolution before merging
2. **Require status checks to pass**
   - Require branches to be up to date before merging
   - Required checks: `Build, lint, test` and `Docker images and stack smoke test`
     (they appear in the list after the workflow has run once)
3. **Block force pushes** and **restrict deletions**
4. Do not allow bypassing the above settings (include administrators)

Also: **Settings → General → Pull Requests**: allow squash merging and enable *Automatically delete head branches*.

Add the instructor and TAs under **Settings → Collaborators** (read access).

## 5. Team workflow

Two long-lived branches:

| Branch | Purpose | Who can push |
|---|---|---|
| `main` | Released, graded code. Tags `phase-1` and `final` are made here. | **Nobody directly.** Only merged pull requests from `devops`. |
| `devops` | Integration branch: all daily work lands here first. | Team members (directly or through feature-branch PRs). |

```mermaid
flowchart LR
    F[feature/... docs/... ci/...] -->|PR| D[devops]
    D -->|PR + green CI + 1 approval| M[main]
    M -->|tag| T[phase-1 / final]
```

1. Pick or create an issue (use the **User story** template).
2. Create a branch from `devops`: `feature/us-09-pay-bill`, `fix/...`, `docs/...`, `ci/...`.
3. Commit small steps. For TDD features, commit in order: `test: ... (failing)`, then `feat: ...`, then `refactor: ...`.
4. If AI wrote more than half of a change, name it in the commit message, e.g. `feat: add fee strategies (AI: Claude)`.
5. Open a PR into `devops` (the template asks for tests and AI use). CI runs on it.
6. When `devops` is ready to deliver, open a PR from `devops` into `main`. CI must be green and a teammate must approve.

## 6. Submission checklist (`phase-1` tag)

- [ ] Fresh clone + `docker compose up --build` starts db, mock billers and api
- [ ] `http://localhost:5080/health/ready` returns `Healthy`
- [ ] Pipeline is green on `main`
- [ ] Branch protection on `main` is enabled (screenshot in the PDF report)
- [ ] `docs/requirements.md`, `docs/design/`, `docs/prompt-log.md` are committed
- [ ] `git tag phase-1 && git push origin phase-1`, and the pipeline is green on the tag

## 7. Deploy and rollback (Phase 2, step 13)

The "staging" environment is the full docker compose stack (db, mock billers, api) running on a machine of the team, under its own compose project `paylink-staging`, with its own ports (api 6080, mock billers 6090, db 6307) so it can run next to the local dev stack. A GitHub **self-hosted runner** on that machine runs the deploy.

| File | What it does |
|---|---|
| `deploy/deploy.sh <tag>` | Backs up the database, starts the images with that tag, waits for `/health/ready`, rolls back on failure |
| `deploy/rollback.sh [tag]` | Goes back to the previous tag (or the one named), with the same health check |
| `deploy/restore-db.sh <backup> --yes` | Restores a database backup taken by `deploy.sh` (bad migration) |
| `deploy/staging.env.example` | Ports and secrets of the target machine (copy it there, never commit the real one) |
| `.github/workflows/ci.yml`, job `deploy` | Builds images tagged with the short commit SHA and runs `deploy.sh` |
| `.github/workflows/rollback.yml` | Manual rollback from the Actions tab |

State lives on the target machine, outside the checkout (CI cleans the workspace): `~/.paylink-deploy/paylink-staging/` holds `current` and `previous` (image tags), `history.log` and `backups/`. The env file is `~/.paylink-deploy/paylink-staging.env`. All paths and ports can be changed with environment variables (list at the top of `deploy/lib.sh`).

### 7.1 One-time setup of the target machine

1. Install Docker (Docker Desktop on Windows/macOS, Docker Engine on Linux) and Git. On Windows the runner needs Git Bash's `bash` on `PATH`, and Docker Desktop must be running.
2. Register a self-hosted runner for the repository: **Settings → Actions → Runners → New self-hosted runner**, then run the commands GitHub shows on that page (download, `config`, `run`). Docs: [Adding self-hosted runners](https://docs.github.com/en/actions/hosting-your-own-runners/managing-self-hosted-runners/adding-self-hosted-runners). The registration token is shown only on that page and expires; never put it in the repository. For a public repository, keep the runner for this repository only: the `deploy` job runs only on pushes, never on pull requests from forks.
3. Create the environment: **Settings → Environments → New environment → `staging`**. Optional: required reviewers (a deploy then waits for approval) and environment secrets `STAGING_DB_PASSWORD`, `STAGING_DB_ROOT_PASSWORD`, `STAGING_TOPUPNET_CALLBACK_SECRET`, `STAGING_ELECTROCO_SIGNING_KEY`.
4. Instead of (or as well as) secrets, copy `deploy/staging.env.example` to `~/.paylink-deploy/paylink-staging.env` on the machine and fill it in. A secret that is set wins over the file. Set the database passwords **before the first deploy**: MySQL reads them only when it creates its data volume.
5. Turn the deploy job on: **Settings → Secrets and variables → Actions → Variables → New repository variable** `STAGING_DEPLOY` = `true`. Until it is set the job is skipped, so pushes to `main` never wait for a runner that does not exist yet.

### 7.2 What the deploy job does

Trigger: a push to `main` (a merged PR) or a `phase-*` / `final` tag, after `Build, lint, test` and `Docker images and stack smoke test` pass. Pull requests and other branches never deploy, and nothing deploys until the variable `STAGING_DEPLOY` is `true` (7.1 step 5).

```mermaid
flowchart LR
    A[CI green on main or tag] --> B[Build images<br/>tag = short SHA] --> C[mysqldump backup<br/>keep last 5] --> D[compose up new tag] --> E{/health/ready<br/>within 180 s?}
    E -->|yes| F[current = new tag<br/>previous = old tag]
    E -->|no| G[print api logs] --> H[compose up old tag] --> I[job fails, red X]
```

- Only one deploy or rollback runs at a time (concurrency group `deploy-staging`, shared by both workflows, plus a lock folder on the machine). A newer push to `main` waits; it does not cancel a running deploy.
- The health check is `GET /health/ready` (the API is up and MySQL is reachable) from the expected image, plus `GET /health/live` of the mock billers.
- Exit codes: `0` deployed, `1` failed and rolled back (or nothing to roll back to on the very first deploy), `2` the rollback failed too.
- The images of earlier tags stay on the machine, so a rollback needs no rebuild. To free space, delete old ones with `docker image rm paylink/api:<tag> paylink/mock-billers:<tag>`, but keep `current` and `previous`.

### 7.3 Rolling back

- **Automatic:** when a new version is not healthy in time, `deploy.sh` starts the version that was running before and the job fails. Nothing to do except fix the bug and push again.
- **Manual, from GitHub:** **Actions → Rollback staging → Run workflow**. Leave `tag` empty to go back to `previous`, or type a short SHA that was deployed before (see `history.log`). The workflow file must be on the default branch to show up there.
- **Manual, on the machine:**

  ```bash
  cd <repository checkout>                 # any clone at main
  bash deploy/rollback.sh                  # back to "previous"
  bash deploy/rollback.sh 3f9c2ab          # back to a named tag
  cat ~/.paylink-deploy/paylink-staging/history.log
  ```

  If the rollback target is not healthy either, the script starts the version that was running again.

### 7.4 Database migrations: what a rollback does NOT undo

A rollback changes only the **application images**. The API applies EF Core migrations at startup (`Database:MigrateOnStartup` is `true` in `appsettings.json`), and nothing ever runs a migration backwards. That is safe here because PayLink's migrations only **add** tables and columns: the older version ignores what it does not know and keeps working on the newer schema.

If a migration itself is wrong:

1. **Forward fix (preferred):** write a new migration that repairs the schema or data, and deploy it as a normal commit. No data is lost.
2. **Restore the backup** taken just before the deploy, if data was damaged and a forward fix is not possible. Every change made after the backup is lost (payments, top-ups), so the team agrees first:

   ```bash
   bash deploy/rollback.sh                  # first: the app version that matches the old schema
   ls ~/.paylink-deploy/paylink-staging/backups/
   bash deploy/restore-db.sh ~/.paylink-deploy/paylink-staging/backups/<time>-before-<tag>.sql.gz --yes
   ```

   `restore-db.sh` stops the api, drops and recreates the database from the dump (tables, data and the append-only triggers), starts the api and checks its health.

A migration that **drops or renames** a column breaks the rollback of the app, so such a change is split over two releases (expand, then contract): first add the new column and stop using the old one, and only in a later release remove it.

### 7.5 Rehearsing a failed deploy

Do this on a test project, so the real staging stack is not touched. It builds no new code: the "broken" image is the good one listening on the wrong port, so its health check fails.

```bash
export DEPLOY_PROJECT=paylink-deploytest API_PORT=6180 MOCK_BILLERS_PORT=6190 DB_PORT=6317 HEALTH_TIMEOUT=45
IMAGE_TAG=rehearsal-good docker compose build
printf 'FROM paylink/api:rehearsal-good\nENV ASPNETCORE_HTTP_PORTS=9999\n' | docker build -t paylink/api:rehearsal-broken -
docker tag paylink/mock-billers:rehearsal-good paylink/mock-billers:rehearsal-broken

bash deploy/deploy.sh rehearsal-good     # SUCCESS: 'rehearsal-good' is deployed and healthy.     exit 0
bash deploy/deploy.sh rehearsal-broken   # ... did not start or did not become healthy within 45s ...
                                         # ROLLING BACK automatically to 'rehearsal-good'         exit 1
curl http://localhost:6180/health/ready  # Healthy, served by rehearsal-good

# clean up the test project only
docker compose -p paylink-deploytest down --volumes
docker image rm paylink/api:rehearsal-good paylink/api:rehearsal-broken paylink/mock-billers:rehearsal-good paylink/mock-billers:rehearsal-broken
rm -rf ~/.paylink-deploy/paylink-deploytest ~/.paylink-deploy/paylink-deploytest.env
```
