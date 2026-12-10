# Feature Specification: Attachment Preview Without URL Tokens

**Feature Branch**: `051-attachment-preview-no-url-token`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #79 - "[HIGH] JWT Access Token Exposed in URL Query String for Attachment Previews"

## Clarifications

### Session 2026-12-10

- Q: Download ticket (as the issue suggests) or something simpler? → A: The client now fetches the preview with the normal Authorization header and shows it through a `blob:` URL, and the server stops reading `access_token` from the query string. This removes the token from URLs without server-side ticket state. A single-use ticket would break video playback, which issues several range requests, and PDF viewers that re-request.
- Q: Memory cost? → A: Files are capped at 50 MB by upload; previews load only on open (full) or per visible thumbnail (images).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Previews still work, token never in a URL (Priority: P1)

Staff open image, video and PDF previews and see image thumbnails as before; no request URL contains the session token.

**Independent Test**: `GET /api/attachments/{id}/preview` with the header returns 200; with `?access_token=` and no header returns 401.

## Requirements *(mandatory)*

- **FR-001**: The API MUST NOT authenticate a request from an `access_token` query parameter.
- **FR-002**: The client MUST load previews and thumbnails with the Authorization header and render them from blob URLs, revoking them on unmount.
- **FR-003**: A failed preview load MUST show a localized message instead of a broken element.
