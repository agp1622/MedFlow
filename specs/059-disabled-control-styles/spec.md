# Feature Specification: Visible Disabled and Busy Controls

**Feature Branch**: `059-disabled-control-styles`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #87 - "[LOW] Missing Visual Indication on Disabled Interactive Controls"

## Clarifications

### Session 2026-12-10

- Q: What does the issue require concretely? → A: It is loosely worded. Submit buttons already show a spinner while saving; the gaps were that nothing told assistive tech the button was busy, disabled and read-only fields looked editable, and the icon-only row actions on the appointments list could be clicked repeatedly and had no accessible names.
- Q: Scope? → A: Client only. A global style for `.input:disabled` / `[readonly]`, `aria-busy` on every submit button that disables itself while a request runs (34 buttons), a progress cursor while busy, and on the appointments list: row actions disabled while a status change or delete is running, plus accessible names on the icon buttons.

## Requirements *(mandatory)*

- **FR-001**: Disabled and read-only inputs MUST look different from editable ones in light and dark mode.
- **FR-002**: Buttons disabled by a pending request MUST expose `aria-busy` and show a progress cursor.
- **FR-003**: Appointment row actions MUST be disabled while a status change or delete is in flight and MUST have accessible names.
