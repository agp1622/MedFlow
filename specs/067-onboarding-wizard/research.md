# Research
- Decision: store the logo as bytes on the clinic. Alternative: IAttachmentStorage files; rejected as that is per-patient and adds a serving path.
- Decision: refuse SVG (can carry script) and sniff magic bytes rather than trust the declared type.
- Decision: soft delete for sample removal to match the rest of the app and avoid foreign key trouble if the user attached records to a demo patient.
