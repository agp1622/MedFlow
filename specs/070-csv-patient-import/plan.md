# Plan
- The client parses the CSV and sends mapped rows as text; the server parses, validates and detects duplicates (`PatientImportService`), so rules live in one place and are tested.
- Endpoints on `PatientsController`; row errors are stable codes the client translates.
- Client: `utils/csv.ts` (parser, header aliases, template), `ImportPatientsDialog`, an Import button on the Patients page.
