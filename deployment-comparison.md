# Deployment comparison: local vs two cloud options

Brief, Phase 2 item 7: our local deployment compared with two cloud options in cost, scaling and risk.
The stack is three containers: the API, the mock billers and MySQL 8.4.

| | **A. Local (what we use)** | **B. One cloud VM** | **C. Managed containers + managed database** |
|---|---|---|---|
| What it is | `docker compose` on a team laptop with a self-hosted GitHub Actions runner (`deploy/`, runbook §7) | Azure **Standard B2s** Linux VM (2 vCPU, 4 GB) running the same `docker compose` file | **Azure Container Apps** for the API and the mock billers, **Azure Database for MySQL Flexible Server** (Burstable B1ms, 1 vCPU, 2 GiB) for the database |
| Changes needed | None | Install Docker and the runner on the VM, open port 443, add TLS | A Container Apps environment, images pushed to a registry, a connection string from a secret, and the DB backup/restore scripts replaced by the managed backups |
| **Cost** (pay-as-you-go, East US, Dec 2026) | $0 extra (the laptop and power we already have) | About **$30/month** for the VM ($0.0416/hour × 730 h), plus a small disk and outbound traffic | Database about **$12/month** compute plus storage and backups. Container Apps charges per second of vCPU and memory, with a monthly free grant (180,000 vCPU-s, 360,000 GiB-s and 2 million requests per subscription). An always-on API at 0.5 vCPU / 1 GiB is roughly **$30-40/month** (our estimate, check it in the Azure pricing calculator), and close to **$0** if it may scale to zero. |
| **Scaling** | None: one laptop, one API process. Limited by the laptop's CPU and RAM. | Vertical only: move to a bigger VM size (a restart). A second instance would need a load balancer and a second VM. | Horizontal and automatic: Container Apps adds API replicas by HTTP load (scale rules) and can scale to zero. The database scales by changing its tier. Our outbox and idempotent notification handlers already tolerate a second API replica; the other background workers (follow-up, reconciliation) would need a check before running more than one. |
| **Availability** | Only while the laptop is on and online. No public address. | One VM is a single point of failure, but it is always on, (Azure's single-VM SLA needs Premium SSD disks). | The platform restarts failed replicas and spreads them out. The managed database has automated backups and point-in-time restore, and optional high availability at a higher price. |
| **Risk** | Highest operational risk: lost laptop = lost deployment. Data is on a personal machine. Fine for a course demo only. | We patch the OS, Docker and MySQL ourselves, and we must run our own backups (`deploy/` scripts already do this). A misconfigured firewall exposes MySQL. | The least work for us, but lock-in to Azure services, cost that grows with traffic, and the cold start after scaling to zero (the first payment after an idle period is slower). Secrets must be moved to Azure Key Vault or Container Apps secrets. |
| **Fits PayLink when** | Development, the course demo, the discussion | A small pilot with steady traffic and a fixed monthly budget | Real traffic that changes during the day (bill payments peak around salary days), and the team does not want to run servers |

**Our choice for the course:** A (local), because the brief asks for a local deployment and it costs nothing.
**If PayLink went live:** C, because payment traffic is uneven and a managed database removes the riskiest part
we would otherwise run ourselves: backups of the money ledger. B is the cheaper middle step if the budget is fixed.

*Sources (checked 16 Dec 2026): Azure B2s Linux price, East US, from economize.cloud; Azure Database for MySQL
Flexible Server B1ms price, East US, from bytebase.com/dbcost; Container Apps billing model and free grant from
learn.microsoft.com/azure/container-apps/billing. Prices change; re-check in the Azure pricing calculator before quoting.*
