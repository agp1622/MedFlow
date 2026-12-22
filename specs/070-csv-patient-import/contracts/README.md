# Contracts
- POST /api/patients/import/preview `{rows:[{firstName,lastName,dateOfBirth,gender,bloodType,email,phone,address,city,state,zipCode,primaryCondition,allergies,notes,insuranceProvider,insurancePolicyNumber}]}` -> `{total,ok,errors,duplicates,rows:[{row,status,errors,duplicateOf}]}`
- POST /api/patients/import `{rows, importDuplicateRows:[rowNumbers]}` -> `{imported,skippedDuplicates,skippedErrors,problems}`
- 400 when rows is empty or over 1000; 403 for Nurse; row numbers are 1-based positions in `rows`.
