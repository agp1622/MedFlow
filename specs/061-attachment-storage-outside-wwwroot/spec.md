# Feature Specification: Attachment Storage Outside wwwroot

**Feature Branch**: `061-attachment-storage-outside-wwwroot`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #81 - "[MEDIUM] Direct Attachment Storage in `wwwroot` Folder"

## Clarifications

### Session 2026-12-10

- Q: Where do files go? → A: A private folder, `App_Data/uploads/attachments` next to the API by default, configurable with `Storage:AttachmentsPath`. The static file middleware never sees it.
- Q: What about files already under `wwwroot/uploads`? → A: They stay readable and deletable through the authenticated attachment endpoints (a legacy fallback in the storage class), and a middleware now answers 404 for every `/uploads/...` URL so they can no longer be fetched statically. They are not moved automatically. Removing them from the repo and migrating them belongs to issue #57 (private cloud storage), which this change prepares by putting file access behind one `IAttachmentStorage` interface.
- Q: Per-clinic paths? → A: Left for #57; paths stay `{patientId}/{generated name}` so existing records keep working.

## Requirements *(mandatory)*

- **FR-001**: New uploads MUST be written outside `wwwroot`.
- **FR-002**: Any URL under `/uploads` MUST return 404 from the static layer.
- **FR-003**: Download, preview, portal download and delete MUST find files in the new folder and in the legacy folder.
- **FR-004**: Stored file names MUST be bare names (no path segments).
