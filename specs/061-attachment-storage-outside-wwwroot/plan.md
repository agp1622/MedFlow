# Implementation Plan

Branch `061-attachment-storage-outside-wwwroot`, issue #81.

- `Services/AttachmentStorage.cs`: `IAttachmentStorage` + `LocalAttachmentStorage` (new root, legacy fallback, bare-name check).
- `AttachmentsController` and `PortalController` use it.
- `Program.cs`: register it; 404 for `/uploads` before `UseStaticFiles`.
- `.gitignore` for `MedFlow.Api/App_Data/`; README `Storage:AttachmentsPath`.
- Tests: `AttachmentStorageTests`; `TestApiFactory` uploads to a temp folder removed at process exit.
