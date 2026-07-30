# API and Integrations

The backend listens on `http://localhost:5000` by default. Authentication is cookie-based when dashboard authentication is enabled; admin routes additionally require an authenticated Admin role/session.

## Public/health routes

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/health` | Backend health |
| GET | `/api/hardware/ping` | Backend routing only |
| GET | `/api/hardware/status` | Service, IPC, compatibility, sample |
| GET | `/api/hardware/compare` | Active-provider versus OpenHardwareMonitorLib comparison; diagnostic |
| GET | `/compare` | Live two-column comparison page, refreshed every second |
| GET | `/api/sensors` | Current sensor snapshot |
| GET | `/api/metrics/definitions` | Available metric definitions |
| GET | `/api/metrics/values` | Current metric values |
| GET | `/api/metrics/{metricId}` | One metric |
| GET | `/api/metrics/{metricId}/history` | History; `range=hour` or `day` |
| GET | `/api/settings` | Dashboard defaults |
| GET | `/api/features` | Feature state |
| GET | `/api/system-info` | Service-backed system information |
| GET | `/api/weather` | Weather provider data |
| GET | `/api/quote` | Quote provider data |
| GET | `/api/integration-providers` | Integration metadata |
| GET | `/api/access-url` | LAN access URL |

Hardware-dependent failures return HTTP 503 with an error code and reason. The hardware service has no network API; its IPC is a local Named Pipe.

## Hardware service routes

| Method | Route | Purpose |
|---|---|---|
| POST | `/api/hardware/install` | Explicit UAC install/repair |
| POST | `/api/hardware/repair` | Explicit UAC repair |
| POST | `/api/hardware/remove` | Explicit UAC removal |

## Application APIs

- Notes: `GET/POST /api/notes`, `DELETE /api/notes/{id}`.
- Jellyfin: `GET /api/services/jellyfin`, `POST /api/services/jellyfin/{action}`.
- Media: `GET /api/media`, `POST /api/media/{action}`.
- Audio: `GET /api/audio`, `POST /api/audio/volume`, `POST /api/audio/mute`.
- Power: `POST /api/power/{action}`; actions are `shutdown`, `restart`, `sleep`, `hibernate`, `lock`.
- Input: mouse, keyboard, and release routes under `/api/input`.
- Desktop: `/api/desktop/info`, `/api/desktop/preview`.
- SignalR: `/hubs/sensors`, events include `sensorUpdate` and `clipboardUpdate`.

## Authentication

- `GET /api/auth/me`
- `POST /api/auth/login`
- `POST /api/auth/logout`
- `POST /api/auth/register`
- `GET /api/auth/registration-status`

Admin APIs under `/api/admin` require the admin session bridge and appropriate role. See [Admin Panel](Admin-Panel.md).
