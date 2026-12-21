using MedFlow.Core.DTOs;
using MedFlow.Core.Entities;
using MedFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Api.Services;

public enum SendOutcome { Sent, Empty, TooLong, BadFile, FileTooLarge }

/// <summary>Result of sending. <see cref="NotifyOtherSide"/> is true when no earlier message of this sender was still unread.</summary>
public record SendResult(SendOutcome Outcome, MessageDto? Message = null, bool NotifyOtherSide = false);

public interface IMessagingService
{
    Task<IReadOnlyList<MessageDto>> ListAsync(int clinicId, int patientId, int take = 200);
    Task<SendResult> SendAsync(Patient patient, bool fromPatient, string senderUserId, string senderName, string? body, IFormFile? file);
    /// <summary>Marks the messages written by the other side as read. Returns how many changed.</summary>
    Task<int> MarkReadAsync(int clinicId, int patientId, bool readerIsPatient);
    Task<int> UnreadForPatientAsync(int clinicId, int patientId);
    Task<int> UnreadForClinicAsync(int clinicId);
    Task<IReadOnlyList<MessageThreadDto>> ThreadsAsync(int clinicId, int take = 100);
}

/// <summary>
/// The patient-to-clinic thread. Attachments are stored as shared <see cref="PatientAttachment"/> rows through the same storage
/// the clinical attachments use, so they show up in the patient's chart and download through the audited endpoints.
/// </summary>
public class MessagingService : IMessagingService
{
    public const int MaxBodyLength = 4000;
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const string AttachmentCategory = "Message";

    private readonly AppDbContext _db;
    private readonly IAttachmentStorage _storage;
    public MessagingService(AppDbContext db, IAttachmentStorage storage) { _db = db; _storage = storage; }

    // Only what a patient plausibly sends. The bytes must match the declared type; SVG and HTML are never accepted.
    private static readonly Dictionary<string, Func<byte[], bool>> Signatures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = b => b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47,
        ["image/jpeg"] = b => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF,
        ["image/gif"] = b => b.Length > 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8',
        ["image/webp"] = b => b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P',
        ["application/pdf"] = b => b.Length > 5 && b[0] == '%' && b[1] == 'P' && b[2] == 'D' && b[3] == 'F',
    };

    public async Task<IReadOnlyList<MessageDto>> ListAsync(int clinicId, int patientId, int take = 200)
    {
        var rows = await _db.PatientMessages.AsNoTracking()
            .Where(m => m.ClinicId == clinicId && m.PatientId == patientId)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(take).ToListAsync();
        rows.Reverse();
        return await MapAsync(rows);
    }

    private async Task<List<MessageDto>> MapAsync(List<PatientMessage> rows)
    {
        var ids = rows.Where(r => r.AttachmentId != null).Select(r => r.AttachmentId!.Value).ToList();
        var files = ids.Count == 0
            ? new Dictionary<int, MessageAttachmentDto>()
            : (await _db.PatientAttachments.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync())
                .ToDictionary(a => a.Id, a => new MessageAttachmentDto(a.Id, a.FileName, a.ContentType, a.FileSize));
        return rows.Select(m => new MessageDto(m.Id, m.FromPatient, m.SenderName, m.Body, m.CreatedAt, m.ReadAt,
            m.AttachmentId != null && files.TryGetValue(m.AttachmentId.Value, out var f) ? f : null)).ToList();
    }

    public async Task<SendResult> SendAsync(Patient patient, bool fromPatient, string senderUserId, string senderName, string? body, IFormFile? file)
    {
        var text = body?.Trim() ?? string.Empty;
        var hasFile = file is { Length: > 0 };
        if (text.Length == 0 && !hasFile) return new SendResult(SendOutcome.Empty);
        if (text.Length > MaxBodyLength) return new SendResult(SendOutcome.TooLong);

        byte[]? bytes = null;
        if (hasFile)
        {
            if (file!.Length > MaxFileBytes) return new SendResult(SendOutcome.FileTooLarge);
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            bytes = ms.ToArray();
            if (!Signatures.TryGetValue(file.ContentType ?? string.Empty, out var matches) || !matches(bytes))
                return new SendResult(SendOutcome.BadFile);
        }

        // Notify only when the other side has nothing of ours still unread, so a burst of messages sends one email
        var alreadyPending = await _db.PatientMessages.AnyAsync(m =>
            m.ClinicId == patient.ClinicId && m.PatientId == patient.Id && m.FromPatient == fromPatient && m.ReadAt == null);

        int? attachmentId = null;
        if (hasFile)
        {
            var stored = $"{Guid.NewGuid()}{ExtensionFor(file!.ContentType!)}";
            await using (var stream = new MemoryStream(bytes!))
                await _storage.SaveAsync(patient.Id, stored, new FormFile(stream, 0, bytes!.Length, "file", stored) { Headers = new HeaderDictionary(), ContentType = file.ContentType });
            var attachment = new PatientAttachment
            {
                ClinicId = patient.ClinicId,
                PatientId = patient.Id,
                DoctorId = fromPatient ? patient.DoctorId : senderUserId,
                FileName = Path.GetFileName(file.FileName),
                StoredFileName = stored,
                ContentType = file.ContentType!,
                FileSize = bytes!.Length,
                Category = AttachmentCategory,
                SharedWithPatient = true
            };
            _db.PatientAttachments.Add(attachment);
            await _db.SaveChangesAsync();
            attachmentId = attachment.Id;
        }

        var message = new PatientMessage
        {
            ClinicId = patient.ClinicId,
            PatientId = patient.Id,
            FromPatient = fromPatient,
            SenderUserId = senderUserId,
            SenderName = senderName.Length > 200 ? senderName[..200] : senderName,
            Body = text,
            AttachmentId = attachmentId
        };
        _db.PatientMessages.Add(message);
        await _db.SaveChangesAsync();
        return new SendResult(SendOutcome.Sent, (await MapAsync(new List<PatientMessage> { message }))[0], !alreadyPending);
    }

    private static string ExtensionFor(string contentType) => contentType.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        "image/gif" => ".gif",
        "image/webp" => ".webp",
        _ => ".pdf",
    };

    public async Task<int> MarkReadAsync(int clinicId, int patientId, bool readerIsPatient)
    {
        var unread = await _db.PatientMessages
            .Where(m => m.ClinicId == clinicId && m.PatientId == patientId && m.FromPatient != readerIsPatient && m.ReadAt == null)
            .ToListAsync();
        var now = DateTime.UtcNow;
        foreach (var m in unread) m.ReadAt = now;
        if (unread.Count > 0) await _db.SaveChangesAsync();
        return unread.Count;
    }

    public Task<int> UnreadForPatientAsync(int clinicId, int patientId) =>
        _db.PatientMessages.CountAsync(m => m.ClinicId == clinicId && m.PatientId == patientId && !m.FromPatient && m.ReadAt == null);

    public Task<int> UnreadForClinicAsync(int clinicId) =>
        (from m in _db.PatientMessages
         join p in _db.Patients on m.PatientId equals p.Id // the patient's own filter hides deleted patients
         where m.ClinicId == clinicId && m.FromPatient && m.ReadAt == null
         select m.Id).CountAsync();

    public async Task<IReadOnlyList<MessageThreadDto>> ThreadsAsync(int clinicId, int take = 100)
    {
        var groups = await (from m in _db.PatientMessages.AsNoTracking()
                            join p in _db.Patients.AsNoTracking() on m.PatientId equals p.Id
                            where m.ClinicId == clinicId
                            group new { m, p } by new { p.Id, p.FirstName, p.LastName } into g
                            select new
                            {
                                g.Key.Id, g.Key.FirstName, g.Key.LastName,
                                Last = g.Max(x => x.m.Id),
                                Unread = g.Count(x => x.m.FromPatient && x.m.ReadAt == null)
                            }).ToListAsync();
        var lastIds = groups.Select(g => g.Last).ToList();
        var lastMessages = (await _db.PatientMessages.AsNoTracking().Where(m => lastIds.Contains(m.Id)).ToListAsync()).ToDictionary(m => m.Id);
        return groups.Select(g =>
            {
                var m = lastMessages[g.Last];
                var preview = m.Body.Length > 80 ? m.Body[..80] + "…" : m.Body;
                return new MessageThreadDto(g.Id, $"{g.FirstName} {g.LastName}", m.CreatedAt, preview, m.FromPatient, g.Unread);
            })
            .OrderByDescending(t => t.UnreadCount > 0).ThenByDescending(t => t.LastMessageAt).Take(take).ToList();
    }
}
