# Contracts
`POST /api/prescriptions/check {patientId,drugName}` -> 200 `{source,isPartial,coverageNoteEs,coverageNoteEn,findings:[{kind,severity,drug,with,messageEs,messageEn}]}`.
`POST /api/prescriptions` adds optional `overrideWarnings`, `overrideReason`; 409 `{code:"drug_warnings",message,safety}` when findings exist and no override.
