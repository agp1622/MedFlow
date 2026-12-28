using MedFlow.Core;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using MedFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Services;

public record PrescriptionSafetyResult(string Source, bool IsPartial, string CoverageNoteEs, string CoverageNoteEn, IReadOnlyList<DrugFinding> Findings, IReadOnlyList<string> Checked)
{
    public bool HasFindings => Findings.Count > 0;
}

public interface IPrescriptionSafetyService
{
    /// <summary>Null when the patient is not in the caller's clinic.</summary>
    Task<PrescriptionSafetyResult?> CheckAsync(ClinicScope scope, string prescriberId, int patientId, string drugName);
}

/// <summary>
/// Gathers what the patient is allergic to and already takes and asks the configured <see cref="IDrugKnowledge"/> source.
/// Allergies and medications the prescriber recorded themselves are used (clinical lists are private per doctor), plus the
/// patient's general allergy note and every active prescription in the clinic.
/// </summary>
public class PrescriptionSafetyService : IPrescriptionSafetyService
{
    private readonly AppDbContext _db;
    private readonly IDrugKnowledge _knowledge;
    public PrescriptionSafetyService(AppDbContext db, IDrugKnowledge knowledge) { _db = db; _knowledge = knowledge; }

    public async Task<PrescriptionSafetyResult?> CheckAsync(ClinicScope scope, string prescriberId, int patientId, string drugName)
    {
        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId && p.ClinicId == scope.ClinicId);
        if (patient == null) return null;

        var allergies = await _db.PatientAllergies.AsNoTracking()
            .Where(a => a.PatientId == patientId && a.ClinicId == scope.ClinicId && a.DoctorId == prescriberId && !a.IsDeleted)
            .Select(a => a.Substance).ToListAsync();
        if (!string.IsNullOrWhiteSpace(patient.Allergies)) allergies.Add(patient.Allergies!);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var drugs = await _db.PatientMedications.AsNoTracking()
            .Where(m => m.PatientId == patientId && m.ClinicId == scope.ClinicId && m.DoctorId == prescriberId && !m.IsDeleted)
            .Select(m => m.Name).ToListAsync();
        drugs.AddRange(await _db.Prescriptions.AsNoTracking()
            .Where(r => r.PatientId == patientId && r.ClinicId == scope.ClinicId && !r.IsDeleted
                        && r.Status != PrescriptionStatus.Cancelled && r.ExpiryDate >= today)
            .Select(r => r.DrugName).ToListAsync());

        var findings = await _knowledge.CheckAsync(drugName, allergies, drugs.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        var note = _knowledge.IsPartial
            ? ("Comprobación con una lista parcial integrada: que no aparezca ninguna advertencia NO significa que no existan interacciones o alergias cruzadas. Confirme siempre con una fuente farmacológica completa.",
               "Checked against a partial built-in list: no warning does NOT mean there are no interactions or cross-reactions. Always confirm with a complete drug reference.")
            : ("Comprobación con una fuente farmacológica.", "Checked against a drug reference source.");
        return new PrescriptionSafetyResult(_knowledge.SourceName, _knowledge.IsPartial, note.Item1, note.Item2, findings,
            new[] { "allergies", "medications", "prescriptions" });
    }
}
