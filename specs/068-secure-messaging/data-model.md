# Data model
PatientMessages: Id, ClinicId, PatientId, FromPatient, SenderUserId, SenderName, Body (<=4000), AttachmentId?, ReadAt?, CreatedAt, IsDeleted. Indexes (PatientId, CreatedAt) and (ClinicId, FromPatient, ReadAt).
