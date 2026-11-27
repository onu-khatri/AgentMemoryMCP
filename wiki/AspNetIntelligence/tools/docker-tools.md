# DockerTools

Read-only docker-compose log/status inspection for the hosted application. Source `docker-compose`. Never runs `exec`/write docker commands.

| Tool | Purpose |
|------|---------|
| `docker_ps` | List compose services (service/container name + state) |
| `docker_logs` | Tail a service's logs, with optional regex `pattern` + `context` |

## Tools

### `docker_ps`
- **Purpose:** list the docker-compose services of the hosted app (service, container name, state) so the agent can pick the correct `service` for `docker_logs`.
- **Parameters:** none.
- **Notes:** requires `Docker:ComposeProjectPath`.

### `docker_logs`
- **Purpose:** read the tail of a service's logs; optionally filter by a regex `pattern` and include `context` lines around each match to surface server/DB errors.
- **Parameters:** `service` (required), `tail` (default 200), `pattern` (optional regex), `context` (default 3), `since` (optional duration).
- **Notes:** read-only; output byte-capped and secret-redacted; requires `Docker:ComposeProjectPath`.

## Configuration
- `Docker__ComposeProjectPath` — the directory containing the app's `docker-compose.yml`. Accepts an **absolute path**, or a **name/relative path resolved under `TargetApp__SolutionRoot`** (portable across machines).