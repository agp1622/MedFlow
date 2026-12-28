# Feature Specification: Drug allergy and interaction warnings

**Feature Branch**: `071-drug-interactions`
**Issue**: Closes #19

## User Scenarios & Testing
### User Story 1 - Warned before prescribing something risky (P1)
When a prescriber saves a prescription, the drug is checked against the patient's allergies (the prescriber's own allergy list plus the patient's general allergy note) and against what the patient already takes (the prescriber's medication list plus every active prescription in the clinic). If anything is found the prescription is NOT saved; the form shows each finding (allergy, interaction or duplicate, with severity and a plain explanation in Spanish or English).

### User Story 2 - Override with a reason (P1)
The prescriber can still issue it by giving a reason (required, trimmed, up to 500 characters). The reason is stored on the prescription and the audit event notes a safety override. Without a reason the request is refused (400).

### User Story 3 - No match never reads as "safe" (P1)
Every check names its source and says it is partial ("built-in list"): the form and the check endpoint always carry a coverage note that no warning does NOT mean there are no interactions.

### User Story 4 - Swappable source (P2)
Drug knowledge sits behind `IDrugKnowledge`. The built-in list is a small curated set (about 60 common drugs, common anticoagulant, NSAID, ACE/ARB, serotonergic, opioid/benzodiazepine, lithium, PDE5/nitrate rules, penicillin/cephalosporin/sulfonamide allergy classes). A licensed source (RxNorm, a commercial API) replaces it by registering another implementation in `Program.cs`.

## Requirements
- `POST /api/prescriptions/check` (PrescriptionsWrite) returns `{source,isPartial,coverageNoteEs,coverageNoteEn,findings[]}`; 404 for a patient of another clinic.
- `POST /api/prescriptions` returns 409 `{code:"drug_warnings",safety}` when there are findings and no override; `overrideWarnings` with a reason creates it.
- Clinical lists stay private per doctor: only the prescriber's own allergy and medication entries are used.
- Updating a prescription is unchanged (checks run on creation).

## Out of scope
- A complete or licensed drug database, dose checks, renal/pregnancy checks, brand-name coverage beyond a few common ones.
