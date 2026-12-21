# Research
- Decision: reuse PatientAttachment (SharedWithPatient=true) instead of a message-specific file table, so download, audit and chart views need no new code paths.
- Decision: sniff file signatures; declared content type alone is not trusted.
- Decision: poll every 30 seconds instead of adding SignalR for now.
- Decision: email heads-up carries no content (health data in email), and only fires when the sender has nothing unread outstanding.
