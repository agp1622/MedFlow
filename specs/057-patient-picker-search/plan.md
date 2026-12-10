# Implementation Plan

Branch `057-patient-picker-search`, issue #84.

- New `components/ui/PatientPicker.tsx` (debounced search combobox, role=combobox/listbox).
- Replace the four `<select>` + `usePatients({ pageSize: 200 })` uses with it through react-hook-form `Controller`; default `patientId: 0`.
- i18n: `common.clear`, `common.noResults`.
- Verified in a browser against a mocked API with 450 patients: only 20 rows requested, search finds patient 449.
