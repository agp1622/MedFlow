using System.Globalization;
using System.Net.Mail;
using System.Text;
using MedFlow.Core;
using MedFlow.Core.DTOs;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using MedFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Services;

public interface IPatientImportService
{
    Task<ImportPreviewDto> PreviewAsync(ClinicScope scope, IReadOnlyList<ImportPatientRow> rows);
    /// <summary>Creates the valid, non-duplicate rows (plus duplicates the user explicitly approved as new). Never changes an existing patient.</summary>
    Task<ImportResultDto> ImportAsync(ClinicScope scope, IReadOnlyList<ImportPatientRow> rows, IReadOnlyCollection<int> importDuplicateRows);
}

/// <summary>
/// Validates and imports patients from already-mapped CSV rows. The clinic comes from the caller's scope, duplicates are
/// only ever skipped or created as new (existing records are never overwritten), and every created patient is audited.
/// </summary>
public class PatientImportService : IPatientImportService
{
    public const int MaxRows = 1000;

    private readonly AppDbContext _db;
    private readonly IClinicService _clinics;
    private readonly IAuditService _audit;
    public PatientImportService(AppDbContext db, IClinicService clinics, IAuditService audit) { _db = db; _clinics = clinics; _audit = audit; }

    private sealed record Parsed(Patient? Patient, List<string> Errors);

    public async Task<ImportPreviewDto> PreviewAsync(ClinicScope scope, IReadOnlyList<ImportPatientRow> rows)
    {
        var results = await AnalyseAsync(scope, rows);
        return new ImportPreviewDto(rows.Count, results.Count(r => r.Status == "Ok"), results.Count(r => r.Status == "Error"),
            results.Count(r => r.Status == "Duplicate"), results);
    }

    public async Task<ImportResultDto> ImportAsync(ClinicScope scope, IReadOnlyList<ImportPatientRow> rows, IReadOnlyCollection<int> importDuplicateRows)
    {
        var results = await AnalyseAsync(scope, rows);
        var doctorId = await _clinics.ResolveTreatingDoctorAsync(scope, null) ?? scope.UserId;
        var clinical = scope.Has(Permission.PatientClinicalFields);

        var created = new List<Patient>();
        var createdRows = new HashSet<int>();
        foreach (var r in results)
        {
            // A duplicate is only created as new when the user explicitly approved that row; a repeat inside the file never is
            var approvedDuplicate = r.Status == "Duplicate" && importDuplicateRows.Contains(r.Row) && r.DuplicateOf?.Reason != "file";
            if (r.Status != "Ok" && !approvedDuplicate) continue;
            var p = Parse(rows[r.Row - 1]).Patient!;
            p.ClinicId = scope.ClinicId;
            p.DoctorId = doctorId;
            if (!clinical) { p.BloodType = BloodType.Unknown; p.PrimaryCondition = null; p.Allergies = null; p.Notes = null; }
            created.Add(p);
            createdRows.Add(r.Row);
        }

        _db.Patients.AddRange(created);
        await _db.SaveChangesAsync();
        foreach (var p in created)
            await _audit.RecordAsync(scope, p.Id, AuditAction.Change, AuditItemKind.Patient, p.Id, new[] { "import" });

        return new ImportResultDto(created.Count,
            results.Count(r => r.Status == "Duplicate" && !createdRows.Contains(r.Row)),
            results.Count(r => r.Status == "Error"),
            results.Where(r => r.Status != "Ok" && !createdRows.Contains(r.Row)).ToList());
    }

    // ── Analysis ──────────────────────────────────────────────────────────────
    private async Task<List<ImportRowResultDto>> AnalyseAsync(ClinicScope scope, IReadOnlyList<ImportPatientRow> rows)
    {
        var existing = await _db.Patients.AsNoTracking().Where(p => p.ClinicId == scope.ClinicId)
            .Select(p => new { p.Id, p.FirstName, p.LastName, p.DateOfBirth, p.Email }).ToListAsync();
        var byEmail = existing.Where(e => !string.IsNullOrWhiteSpace(e.Email))
            .GroupBy(e => e.Email.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
        var byIdentity = existing.GroupBy(e => Identity(e.FirstName, e.LastName, e.DateOfBirth)).ToDictionary(g => g.Key, g => g.First());

        var seenEmail = new Dictionary<string, int>();
        var seenIdentity = new Dictionary<string, int>();
        var results = new List<ImportRowResultDto>();
        for (var i = 0; i < rows.Count; i++)
        {
            var n = i + 1;
            var parsed = Parse(rows[i]);
            if (parsed.Patient == null) { results.Add(new ImportRowResultDto(n, "Error", parsed.Errors, null)); continue; }

            var p = parsed.Patient;
            var email = p.Email.Trim().ToLowerInvariant();
            var identity = Identity(p.FirstName, p.LastName, p.DateOfBirth);

            ImportDuplicateDto? dup = null;
            if (email.Length > 0 && byEmail.TryGetValue(email, out var e1)) dup = new ImportDuplicateDto(e1.Id, $"{e1.FirstName} {e1.LastName}", "email");
            else if (byIdentity.TryGetValue(identity, out var e2)) dup = new ImportDuplicateDto(e2.Id, $"{e2.FirstName} {e2.LastName}", "name");
            else if ((email.Length > 0 && seenEmail.TryGetValue(email, out var r1)) || seenIdentity.TryGetValue(identity, out r1))
                dup = new ImportDuplicateDto(0, $"#{r1}", "file");

            if (email.Length > 0) seenEmail.TryAdd(email, n);
            seenIdentity.TryAdd(identity, n);
            results.Add(new ImportRowResultDto(n, dup == null ? "Ok" : "Duplicate", new List<string>(), dup));
        }
        return results;
    }

    private static string Identity(string first, string last, DateOnly dob) => $"{Fold(first)}|{Fold(last)}|{dob:yyyy-MM-dd}";

    /// <summary>Case and accent insensitive form used to compare names.</summary>
    private static string Fold(string s)
    {
        var d = s.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    // ── Row parsing ───────────────────────────────────────────────────────────
    // Error texts are stable codes; the client turns them into Spanish or English.
    private static Parsed Parse(ImportPatientRow r)
    {
        var errors = new List<string>();
        string? Text(string? v, int max, string code)
        {
            var t = v?.Trim();
            if (string.IsNullOrEmpty(t)) return null;
            if (t.Length > max) { errors.Add(code); return null; }
            return t;
        }

        var first = Text(r.FirstName, 100, "firstNameTooLong"); if (first == null && !errors.Contains("firstNameTooLong")) errors.Add("firstNameRequired");
        var last = Text(r.LastName, 100, "lastNameTooLong"); if (last == null && !errors.Contains("lastNameTooLong")) errors.Add("lastNameRequired");

        DateOnly dob = default;
        var dobText = r.DateOfBirth?.Trim();
        if (string.IsNullOrEmpty(dobText)) errors.Add("dateOfBirthRequired");
        else if (!TryParseDate(dobText, out dob) || dob < new DateOnly(1900, 1, 1) || dob > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)) errors.Add("dateOfBirthInvalid");

        var email = Text(r.Email, 256, "emailInvalid");
        if (email != null && !IsEmail(email)) { errors.Add("emailInvalid"); email = null; }
        var phone = Text(r.Phone, 30, "phoneInvalid");

        var gender = Gender.PreferNotToSay;
        if (!string.IsNullOrWhiteSpace(r.Gender) && !TryGender(r.Gender, out gender)) errors.Add("genderInvalid");
        var blood = BloodType.Unknown;
        if (!string.IsNullOrWhiteSpace(r.BloodType) && !TryBlood(r.BloodType, out blood)) errors.Add("bloodTypeInvalid");

        var address = Text(r.Address, 300, "addressTooLong");
        var city = Text(r.City, 100, "cityTooLong");
        var state = Text(r.State, 100, "stateTooLong");
        var zip = Text(r.ZipCode, 20, "zipTooLong");
        var condition = Text(r.PrimaryCondition, 500, "conditionTooLong");
        var allergies = Text(r.Allergies, 1000, "allergiesTooLong");
        var notes = Text(r.Notes, 4000, "notesTooLong");
        var insurer = Text(r.InsuranceProvider, 200, "insuranceTooLong");
        var policy = Text(r.InsurancePolicyNumber, 100, "insuranceTooLong");

        if (errors.Count > 0) return new Parsed(null, errors.Distinct().ToList());
        return new Parsed(new Patient
        {
            FirstName = first!, LastName = last!, DateOfBirth = dob, Gender = gender, BloodType = blood,
            Email = email ?? string.Empty, Phone = phone ?? string.Empty, Address = address, City = city, State = state, ZipCode = zip,
            PrimaryCondition = condition, Allergies = allergies, Notes = notes, InsuranceProvider = insurer, InsurancePolicyNumber = policy
        }, errors);
    }

    private static readonly string[] DateFormats = { "yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "dd-MM-yyyy", "d.M.yyyy", "dd.MM.yyyy" };

    /// <summary>ISO or day-first dates (the Spanish convention). A date like 03/04/2000 is always read as 3 April.</summary>
    internal static bool TryParseDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool IsEmail(string v) =>
        MailAddress.TryCreate(v, out var a) && a.Address == v && v.Contains('.', StringComparison.Ordinal) && !v.Contains(' ');

    private static bool TryGender(string raw, out Gender g)
    {
        switch (Fold(raw))
        {
            case "male" or "m" or "hombre" or "masculino" or "varon" or "h": g = Gender.Male; return true;
            case "female" or "f" or "mujer" or "femenino": g = Gender.Female; return true;
            case "nonbinary" or "non-binary" or "no binario" or "no-binario" or "otro" or "other": g = Gender.NonBinary; return true;
            case "prefernottosay" or "prefiere no decirlo" or "no especificado" or "desconocido": g = Gender.PreferNotToSay; return true;
        }
        g = default; return false;
    }

    private static bool TryBlood(string raw, out BloodType b)
    {
        var v = raw.Trim().ToUpperInvariant().Replace(" ", "");
        var map = new Dictionary<string, BloodType>
        {
            ["A+"] = BloodType.APos, ["APOS"] = BloodType.APos, ["A-"] = BloodType.ANeg, ["ANEG"] = BloodType.ANeg,
            ["B+"] = BloodType.BPos, ["BPOS"] = BloodType.BPos, ["B-"] = BloodType.BNeg, ["BNEG"] = BloodType.BNeg,
            ["AB+"] = BloodType.ABPos, ["ABPOS"] = BloodType.ABPos, ["AB-"] = BloodType.ABNeg, ["ABNEG"] = BloodType.ABNeg,
            ["O+"] = BloodType.OPos, ["OPOS"] = BloodType.OPos, ["O-"] = BloodType.ONeg, ["ONEG"] = BloodType.ONeg,
            ["UNKNOWN"] = BloodType.Unknown, ["DESCONOCIDO"] = BloodType.Unknown,
        };
        return map.TryGetValue(v, out b);
    }
}
