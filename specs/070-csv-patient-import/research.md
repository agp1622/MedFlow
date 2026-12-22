# Research
- Decision: parse on the client, validate on the server. Alternative (upload the file) needs multipart size limits and a server CSV parser, with no benefit since the user maps columns in the browser.
- Decision: no update-on-duplicate mode, per the issue's "never overwrite existing data without asking". Approving a duplicate creates a new patient only.
- Decision: audit per created patient (the audit log is per patient), with changed field "import" so imported rows are identifiable.
