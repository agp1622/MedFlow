using MedFlow.Core;
using MedFlow.Core.Entities;
using MedFlow.Core.Enums;
using MedFlow.Core.Interfaces;
using MedFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Services;

/// <summary>
/// Demo patients and appointments so a new clinic can explore the app. Every sample patient carries
/// <see cref="Patient.IsSample"/>, which is how they are found and removed again in one step.
/// </summary>
public interface ISampleDataService
{
    /// <summary>Adds the demo data unless the clinic already has it. Returns how many sample patients exist afterwards.</summary>
    Task<int> AddAsync(ClinicScope scope);

    /// <summary>Removes every sample patient and the records attached to them. Returns how many patients were removed.</summary>
    Task<int> RemoveAsync(ClinicScope scope);
}

public class SampleDataService : ISampleDataService
{
    private readonly AppDbContext _db;
    private readonly IClinicService _clinics;
    public SampleDataService(AppDbContext db, IClinicService clinics) { _db = db; _clinics = clinics; }

    private static readonly (string First, string Last, int BirthYear, Gender Gender, BloodType Blood, string Condition)[] People =
    {
        ("Lucía", "Fernández Ruiz", 1984, Gender.Female, BloodType.APos, "Hipertensión arterial"),
        ("Mateo", "García Soler", 1971, Gender.Male, BloodType.OPos, "Diabetes tipo 2"),
        ("Carmen", "Ortega Vidal", 1993, Gender.Female, BloodType.BPos, "Asma leve"),
        ("Javier", "Molina Prieto", 1958, Gender.Male, BloodType.ABNeg, "Control de colesterol"),
    };

    public async Task<int> AddAsync(ClinicScope scope)
    {
        var existing = await _db.Patients.CountAsync(p => p.ClinicId == scope.ClinicId && p.IsSample);
        if (existing > 0) return existing;

        var doctorId = await _clinics.ResolveTreatingDoctorAsync(scope, null) ?? scope.UserId;
        var patients = People.Select((x, i) => new Patient
        {
            ClinicId = scope.ClinicId,
            DoctorId = doctorId,
            FirstName = x.First,
            LastName = x.Last,
            DateOfBirth = new DateOnly(x.BirthYear, 1 + i * 2, 10 + i),
            Gender = x.Gender,
            BloodType = x.Blood,
            Email = $"paciente.demo{i + 1}@example.com",
            Phone = $"+34 600 000 00{i + 1}",
            PrimaryCondition = x.Condition,
            Notes = "Paciente de demostración",
            IsSample = true
        }).ToList();
        _db.Patients.AddRange(patients);
        await _db.SaveChangesAsync();

        // Future appointments only: the API refuses to schedule in the past, and so should the demo
        var day = DateTime.UtcNow.Date;
        var appointments = new[]
        {
            (0, 1, 10, AppointmentType.FollowUp, "Revisión de tensión arterial"),
            (1, 2, 11, AppointmentType.CheckUp, "Control de glucemia"),
            (2, 3, 9, AppointmentType.Consultation, "Consulta por tos persistente"),
            (3, 4, 12, AppointmentType.LabReview, "Revisión de analítica"),
        }.Select(a => new Appointment
        {
            ClinicId = scope.ClinicId,
            PatientId = patients[a.Item1].Id,
            DoctorId = doctorId,
            ScheduledAt = day.AddDays(a.Item2).AddHours(a.Item3),
            DurationMinutes = 30,
            Type = a.Item4,
            Status = AppointmentStatus.Pending,
            Reason = a.Item5
        });
        _db.Appointments.AddRange(appointments);
        await _db.SaveChangesAsync();
        return patients.Count;
    }

    public async Task<int> RemoveAsync(ClinicScope scope)
    {
        var patients = await _db.Patients.Where(p => p.ClinicId == scope.ClinicId && p.IsSample).ToListAsync();
        if (patients.Count == 0) return 0;
        var ids = patients.Select(p => p.Id).ToList();

        // Soft delete, the same as deleting through the app, so nothing dangles
        foreach (var a in await _db.Appointments.Where(x => ids.Contains(x.PatientId)).ToListAsync()) a.IsDeleted = true;
        foreach (var x in await _db.Prescriptions.Where(x => ids.Contains(x.PatientId)).ToListAsync()) x.IsDeleted = true;
        foreach (var x in await _db.Invoices.Where(x => ids.Contains(x.PatientId)).ToListAsync()) x.IsDeleted = true;
        foreach (var x in await _db.VitalSigns.Where(x => ids.Contains(x.PatientId)).ToListAsync()) x.IsDeleted = true;
        foreach (var x in await _db.MedicalNotes.Where(x => ids.Contains(x.PatientId)).ToListAsync()) x.IsDeleted = true;
        foreach (var p in patients) p.IsDeleted = true;
        await _db.SaveChangesAsync();
        return patients.Count;
    }
}
