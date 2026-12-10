# Feature Specification: Safe Hosts and CORS Origins

**Feature Branch**: `060-cors-allowed-hosts`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #82 - "[LOW] Allowed Hosts and CORS Configuration in Production Settings"

## Clarifications

### Session 2026-12-10

- Q: What happens to the base `appsettings.json`? → A: The `https://YOUR_AZURE_STATIC_WEB_APP_URL` placeholder origin is removed (it would also have survived a one-entry environment override as a second origin) and `AllowedHosts` changes from `*` to `localhost`. Development keeps its own `*` in `appsettings.development.json`.
- Q: What is validated and when? → A: At startup outside Development and Testing, the same fail-fast style as the JWT key check: hosts must be set, not a wildcard, not a placeholder; origins must be set, be scheme-plus-host only, have no wildcard or placeholder, and use https (http only for loopback).
- Q: Deployment impact? → A: A Production deployment that relied on the base `AllowedHosts: "*"` must now set `AllowedHosts` (and `AllowedOrigins__0`). This is intended and is noted in the README.

## Requirements *(mandatory)*

- **FR-001**: Outside Development/Testing the API MUST refuse to start when `AllowedHosts` is empty, a wildcard, or a placeholder.
- **FR-002**: Outside Development/Testing the API MUST refuse to start when `AllowedOrigins` is empty or contains a wildcard, placeholder, malformed, path-carrying or non-https non-loopback entry.
- **FR-003**: Error messages MUST NOT echo the configured values.
