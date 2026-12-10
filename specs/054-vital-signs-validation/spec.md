# Feature Specification: Vital Signs Range Validation

**Feature Branch**: `054-vital-signs-validation`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #78 - "[MEDIUM] Vital Signs Boundary Checks Missing on Backend"

## Clarifications

### Session 2026-12-10

- Q: Which units? → A: Temperature in °C (the app already displays °C), height in cm, weight in kg, as in the issue.
- Q: Blood pressure format? → A: Out of scope for this issue; unchanged.
- Q: Is there a client form? → A: No vitals entry form exists in the client yet, so this is API-only.

## Requirements *(mandatory)*

- **FR-001**: Create MUST reject heart rate outside 20..300, oxygen saturation outside 50..100, temperature outside 30..45, height outside 20..250, weight outside 1..500.
- **FR-002**: Every bad field MUST be reported together in one localized 400 keyed by field name.
- **FR-003**: Every reading stays optional; boundary values are accepted.
