# Feature Specification: Secure messaging

**Feature Branch**: `068-secure-messaging`
**Issue**: Closes #14

## User Scenarios & Testing

### User Story 1 - Patient writes to the care team (P1)
A patient with portal access opens "Messages with your care team", writes a message (optionally with one image or PDF) and sees the replies in one thread.

### User Story 2 - Staff inbox with unread count (P1)
Owners, Doctors and Nurses see an inbox of patients with messages (unread first), the unread total on the dashboard, can reply (with an attachment) and opening a thread marks the patient's messages read.

### User Story 3 - Attachments through the existing pipeline (P2)
Attachments are saved with the same storage as clinical attachments, as shared attachments of the patient (category "Message"), so they appear in the chart and download through the audited endpoints on both sides.

### Edge Cases
- One thread per patient; a patient only ever reaches their own thread, staff only their own clinic's patients.
- Receptionists have no access (messages can hold clinical content).
- Staff cannot message a patient without portal access.
- Files must be PNG, JPEG, GIF, WebP or PDF, at most 10 MB, and the bytes must match the declared type (no SVG or HTML).
- The patient email heads-up never contains the message text, and a burst sends one email until the patient reads.
- Sending is rate limited per user (20 per 5 minutes).

## Requirements
FR-001 portal thread endpoints; FR-002 staff inbox endpoints under `MessagesManage` (Owner, Doctor, Nurse); FR-003 unread counts for both sides; FR-004 audit view and change as item kind Message; FR-005 attachments as shared PatientAttachments; FR-006 client inbox, portal section, dashboard card; FR-007 es/en strings.

## Out of scope
Realtime push (the client polls every 30 seconds), group threads, message deletion or editing.
