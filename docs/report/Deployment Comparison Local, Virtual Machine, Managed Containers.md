# Deployment Comparison: Local, Virtual Machine, Managed Containers

PayLink Phase 2 · Person B · Task 12 · prices checked on 18 December 2026

## What we are deploying

PayLink is one .NET API plus a PostgreSQL database. The three mock billers (ElectroCo, AquaCo, TopUpNet) exist only for testing and are not part of the real system, so the pipeline starts only the API and its database. Today this runs as **docker compose on one machine** (two commands, see the README). The question is what changes if the system had to serve real customers: a virtual machine (VM), or a managed container service.

To keep the comparison fair we price one vendor for both cloud options (AWS, region us-east-1, 730 hours per month). Prices are for compute only: storage, backups, the load balancer and data transfer are extra, and the numbers are list prices, not a quote.

## Comparison

|  | **Local (docker compose)** | **Virtual machine** | **Managed container service** |
| --- | --- | --- | --- |
| Example | Our laptops and the CI runner | One EC2 `t3.small` (2 vCPU, 2 GiB) running the same compose file | ECS on Fargate: 2 API tasks (0.5 vCPU, 1 GB each) and RDS PostgreSQL `db.t4g.micro` |
| **Cost per month** | 0 cloud cost | about 15 USD | about 48 USD (36 for the two tasks, 12 for the database) |
| **How the cost grows** | Does not grow, but nobody outside the machine can use it | Fixed per VM, so a second VM doubles it | Per second of vCPU and memory used, so it follows the load |
| **Scaling** | Only a bigger machine | Resize the VM, or add a second VM and a load balancer by hand | Add tasks (by hand or by a CPU rule); the database is scaled separately |
| **Availability** | Stops when the machine sleeps or fails | One VM is one point of failure; the database shares its 2 GiB of memory | Several tasks across zones, and the managed database can add a standby |
| **Main risks** | Not reachable by customers, data lost with the disk, secrets on a personal machine | We patch the OS, take backups, renew certificates and watch the disk ourselves | Bill grows with load, more parts to set up (registry, network, roles, load balancer), vendor lock-in |
| **Work for the team** | Done: README with two commands | Small: copy the compose file, open one port, add TLS | Largest: new pipeline steps, task definitions, a managed database and secrets |

### How the monthly numbers were calculated

- **VM:** 0.0208 USD per hour × 730 hours = about 15.18 USD for a `t3.small`.
- **Fargate task:** 0.5 vCPU × 0.04048 + 1 GB × 0.004445 = 0.024685 USD per hour, × 730 = about 18.02 USD per task, so 36.04 USD for two.
- **Database:** a `db.t4g.micro` PostgreSQL instance is listed at about 12 USD per month in us-east-1 (storage extra).
- **Managed container total:** 36.04 + 12 = about 48 USD, before the load balancer, storage and data transfer.

We have not sized these machines against our target of 100 payments per second. The load test result (Person D, task 10) decides whether one small VM or two small tasks is enough, so the table shows the cheapest starting point for each option, not a capacity promise.

## What our own code says about scaling out

Money correctness is already enforced by the database, so it survives more than one API instance: a unique index on customer and idempotency key stops a duplicate payment, and the wallet hold uses version locking, which the 20-round concurrency test proves on real PostgreSQL.

Three things are **not** yet safe for more than one instance, and they matter most for the managed container option:

1. **The re-query scheduler** (`PaymentRequeryScheduler`) polls for due `Unknown` payments and processes them without claiming them first. Two instances could pick the same payment at the same moment and apply the biller’s answer twice. Before running two tasks we should claim a payment first (for example by moving its `NextRequeryAt` forward in the same database update) or run the scheduler in one instance only.
2. **The event bus** is registered as an in-process singleton, so an event published in one instance reaches only that instance’s consumers. A broker (Person D’s task 8) is the fix.
3. **Migrations run at startup** (`Database.MigrateAsync()`), so several instances starting together would all try to migrate. Run the migration as a separate step, or start one instance first.

## Recommendation

- **For the submission:** keep the local compose deployment. It is what the pipeline already deploys, it needs the least work, and a stranger can run it with two commands.
- **If the system had to go live soon:** a single VM is the cheapest honest step (about 15 USD per month), with a daily database backup and TLS in front.
- **If the load or the availability target grows:** move to the managed container service, but only after fixing the three points above and reading the load test result.

## Sources

- AWS Fargate price per vCPU hour and per GB hour (Linux x86, us-east-1): [Vantage, Fargate pricing explained](https://www.vantage.sh/blog/fargate-pricing) and [AWS Fargate pricing](https://aws.amazon.com/fargate/pricing/)
- EC2 `t3.small` on-demand price: [Vantage instance page](https://instances.vantage.sh/aws/ec2/t3.small)
- RDS PostgreSQL `db.t4g.micro` monthly price: [Bytebase RDS price list](https://www.bytebase.com/dbcost/rds/instance/db.t4g.micro/)
