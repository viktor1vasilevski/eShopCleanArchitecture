# Phase 53 – Starting the app must not wake the database

## Goal
On 27 December the free database time of the month was used up ([Phase 52](52-database-pause-page.md)). More than a third of it
was spent when nobody was in the shop: each time the sleeping app starts, something asks for the home page, and the home page
reads the products. After this phase a start of the app leaves the database asleep.

## Learning focus
- **Measure first.** The code was right and its tests passed; the cause was outside the code, and only the telemetry of Azure shows it.
- **What a platform does to an app by itself**: App Service sends a request of its own to a container that has just started.

## What was found (2027-01-01, read only)
Sources: the metric `app_cpu_billed` of the database, and the requests, SQL calls and log lines in Application Insights.

Of the 120,000 vCore seconds billed from 2 to 27 December:

| What happened while the database was awake | Times awake | Seconds | Share |
|---|---|---|---|
| **Only the request at the start of the app** | 48 | 44,400 | 37% |
| A deployment | 25 | 44,200 | 37% |
| A signed-in MCP client | 11 | 16,200 | 14% |
| A visit with a browser | 8 | 14,600 | 12% |
| Nothing found | 1 | 700 | 1% |

An awake time with more than one reason counts once, for the first that fits: deployment, browser, MCP. Without the first row it
would have been about 76,000, under the free 100,000. Since 20 December the picture is different: half of the seconds belong to
deployments, 14% to the first row.

**The chain.** The free app sleeps. Something wakes it: in 94 of 146 starts a `POST /mcp` without a token, which is answered with 401
and needs no database. With the start comes a `GET /`, and that one reads the database.

**Who sends the `GET /`.** App Service itself, by two facts:
- 170 of 172 such requests came within 150 seconds of a start.
- They come over plain HTTP. All 61 warnings "Failed to determine the https port for redirect" belong to them. A visitor cannot cause
  it: the front end accepts only HTTPS and tells the app so.

**What does not fit.** Microsoft's [documentation](https://learn.microsoft.com/azure/app-service/reference-app-settings) says that the
platform asks for `/robots933456.txt`, and that `WEBSITE_WARMUP_PATH` changes it. In 30 days our log has no request for that address,
only for `/`. So it is not certain that the setting moves *this* request. That is why W2 exists.

`architecture.md`, `azure-setup.md` and ADR 0011 say that a cold start does not wake the database. It is true for our code, and the
tests prove only that.

## Decisions
| # | Decision | Why |
|---|---|---|
| W1 | App setting `WEBSITE_WARMUP_PATH` = `/health`. | The documented way. `/health` runs no check and opens no connection. |
| W2 | App setting `ASPNETCORE_HTTPS_PORT` = `443`. | `UseHttpsRedirection` then knows where to send a plain HTTP request and answers it with 307, before any page runs. Today it only logs the warning and lets the request through. It works for whatever address the platform asks. For App Service any answer means "the container is ready". |
| W3 | Both in one deployment. | Each is right by itself, and every deployment costs database time. What we would not learn: which of the two helped. |
| W4 | The calls of `/mcp` without a token stay as they are. | After W1 and W2 they start the app, which is free, and not the database. They are probably Claude's connection to the shop: the clients that do sign in are `ClaudeAI` and `claude-code`. The log does not name the others. |
| W5 | Deployments: a habit, no code. **Merge pull requests that are ready one after the other.** | The database stays awake for a while after a deployment, so the next one soon after costs little more. A rule in the pipeline for changes of tests only would have saved 2 deployments since 20 December. |

## Build
1. **Test first** (integration): with the HTTPS port set, a plain HTTP `GET /` is answered with 307 and opens no database connection; over
   HTTPS the home page is 200 as today. Without the setting the same test must fail: that is today's Azure.
2. **Bicep**: the two app settings, each with its reason.
3. **Docs**: the three places above, `configuration.md`, `ways-of-working.md` (W5), `OVERVIEW.md`; the last open point of Phase 52.

No migration, no new Azure resource, no cost.

## After the deployment
- **The same day**: leave the shop alone for more than an hour, until the database is paused. Then call `/health`. The app starts, and the
  database must stay `Paused`.
- **After a week**: the table above once more. The first row should be gone.
- **If the database still wakes**: the platform follows the redirect to the public address. Then the next step is a cheap answer for that
  request in the app, as a new decision.

### The check of the same day (2027-01-01, UTC)
| Time | What happened |
|---|---|
| 13:47 | The database paused |
| about 16:18 | The app fell asleep, almost two hours after the last request |
| 16:37 | `/health` called; 200 after 41 seconds |
| 16:37:40 | "Application started" |
| 16:37:42 | Two `GET /` from the platform, **both answered with 307** |
| until 16:48 | No SQL call; the database `Paused` without a break since 13:47 |

- **W2 did the work.** The platform asked for `/` again, so W1 did not move this request. W1 stays: it is documented and does no harm.
- **The check needs a real start.** Two earlier tries that day proved nothing, because the app was still awake. In 30 days it fell asleep
  68 times: 60 times between 60 and 130 minutes after the last logged request (the median is 101 minutes), and not after 20 minutes, as our docs
  said. Calls of `/health` are not in that log.

## Not in this phase
- A warning before the free amount is used up. Azure has the metric `free_amount_remaining`; an alert on it has a price, to be looked up first.
- A home page from a cache: declined on 2026-12-21.
- Why a short awake time is billed with about 900 seconds, less than the 60 minutes of the auto-pause delay would give.

## Status
- [x] Measured (2027-01-01)
- [x] Plan approved (2027-01-01), both settings in one deployment
- [x] The test first: without the port the home page answered plain HTTP with 200, as in Azure. Then the two settings and the docs
- [x] All five test projects (2027-01-01): 684 fast tests, 542 integration and 19 browser tests, the last two twice
- [x] Merged and deployed (2027-01-01, PR #40); the check of the same day: a cold start left the database `Paused`
- [ ] The check after a week (about 2027-01-08)
