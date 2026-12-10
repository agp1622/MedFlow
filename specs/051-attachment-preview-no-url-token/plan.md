# Implementation Plan

Branch `051-attachment-preview-no-url-token`, issue #79.

- API: remove the `JwtBearerEvents.OnMessageReceived` query-string handler from `Program.cs`.
- Client: `attachmentsApi.fetchPreviewBlob` replaces `getPreviewUrl`; `useAttachmentBlobUrl` hook, `AttachmentThumbnail`, modal uses the hook; i18n `attachments.previewFailed`.
- Tests: `AttachmentPreviewAuthTests`.
