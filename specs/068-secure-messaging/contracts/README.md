# Contracts
Portal (patient): GET /api/portal/messages, GET /api/portal/messages/unread-count, POST /api/portal/messages/read, POST /api/portal/messages (multipart `body`, `file`).
Staff (MessagesManage): GET /api/messages/threads, GET /api/messages/unread-count, GET /api/messages/patient/{id}, POST /api/messages/patient/{id}/read, POST /api/messages/patient/{id} (multipart).
Attachment downloads reuse GET /api/attachments/{id}/download (staff) and GET /api/portal/attachments/{id}/download (patient).
Errors: 400 `{errors:[message]}`; 404 for another clinic's patient; 429 when rate limited.
