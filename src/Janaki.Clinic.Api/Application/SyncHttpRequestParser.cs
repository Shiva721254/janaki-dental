using System.Globalization;
using System.Text.Json;
using Janaki.Contracts;

namespace Janaki.Clinic.Api.Application;

public interface ISyncHttpRequestParser
{
    SyncOperationRequest Parse(JsonElement body);
}

internal sealed class SyncHttpRequestParser : ISyncHttpRequestParser
{
    public SyncOperationRequest Parse(JsonElement body)
    {
        try
        {
            RequireShape(body, "operation_id", "author_account_id", "device_id", "operation_type", "resource_id", "expected_row_version", "payload");
            var mutation = ParseMutation(Text(body, "operation_type"), Id(body, "resource_id"), Version(body), body.GetProperty("payload"));
            return new(Id(body, "operation_id"), Id(body, "author_account_id"), Text(body, "device_id"), mutation);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException or KeyNotFoundException)
        {
            throw new ArgumentException("invalid_sync_operation");
        }
    }

    private static OfflineMutation ParseMutation(string type, Guid resourceId, long version, JsonElement payload) => type switch
    {
        "patient.create" when version == 0 => PatientCreate(resourceId, payload),
        "patient.update" when version > 0 => PatientUpdate(resourceId, version, payload),
        "patient.deactivate" when version > 0 => PatientDeactivate(resourceId, version, payload),
        "appointment.create" when version == 0 => AppointmentCreate(resourceId, payload),
        "appointment.reschedule" when version > 0 => AppointmentReschedule(resourceId, version, payload),
        "appointment.status" when version > 0 => AppointmentStatusChange(resourceId, version, payload),
        _ => throw new ArgumentException("invalid_sync_operation")
    };

    private static SyncPatientCreate PatientCreate(Guid id, JsonElement payload)
    {
        RequireShape(payload, "clinic_number", "full_name", "phone", "date_of_birth", "notes_non_clinical", "confirm_duplicate");
        return new(new(id, Text(payload, "clinic_number"), Demographics(payload), payload.GetProperty("confirm_duplicate").GetBoolean()));
    }

    private static SyncPatientUpdate PatientUpdate(Guid id, long version, JsonElement payload)
    {
        RequireShape(payload, "full_name", "phone", "date_of_birth", "notes_non_clinical", "confirm_duplicate");
        return new(id, new(version, Demographics(payload), payload.GetProperty("confirm_duplicate").GetBoolean()));
    }

    private static SyncPatientDeactivate PatientDeactivate(Guid id, long version, JsonElement payload)
    {
        RequireShape(payload);
        return new(id, version);
    }

    private static PatientDemographicsInput Demographics(JsonElement payload) => new(Text(payload, "full_name"),
        payload.GetProperty("phone").GetString(), DateOfBirth(payload), payload.GetProperty("notes_non_clinical").GetString());

    private static DateOnly? DateOfBirth(JsonElement payload)
    {
        var date = payload.GetProperty("date_of_birth").GetString();
        return date is null ? null : DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static SyncAppointmentCreate AppointmentCreate(Guid id, JsonElement payload)
    {
        RequireShape(payload, "patient_id", "dentist_account_id", "treatment_id", "chair_number", "start_utc", "end_utc");
        return new(new(id, Id(payload, "patient_id"), Slot(payload)));
    }

    private static SyncAppointmentReschedule AppointmentReschedule(Guid id, long version, JsonElement payload)
    {
        RequireShape(payload, "dentist_account_id", "treatment_id", "chair_number", "start_utc", "end_utc");
        return new(id, new(version, Slot(payload)));
    }

    private static SyncAppointmentStatus AppointmentStatusChange(Guid id, long version, JsonElement payload)
    {
        RequireShape(payload, "status");
        return new(id, new(version, Text(payload, "status")));
    }

    private static AppointmentSlot Slot(JsonElement payload) => new(Id(payload, "dentist_account_id"),
        payload.GetProperty("treatment_id").ValueKind == JsonValueKind.Null ? null : Id(payload, "treatment_id"),
        payload.GetProperty("chair_number").GetInt32(), Instant(payload, "start_utc"), Instant(payload, "end_utc"));

    private static DateTimeOffset Instant(JsonElement payload, string key)
    {
        var value = Text(payload, key);
        if (!value.EndsWith('Z') && !(value.Length >= 6 && value[^6] is '+' or '-' && value[^3] == ':'))
            throw new ArgumentException("invalid_sync_operation");
        string[] formats = ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFK"];
        if (!DateTimeOffset.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant))
            throw new ArgumentException("invalid_sync_operation");
        return instant;
    }

    private static long Version(JsonElement body)
    {
        var raw = Text(body, "expected_row_version");
        if (!long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || raw != version.ToString(CultureInfo.InvariantCulture))
            throw new ArgumentException("invalid_sync_operation");
        return version;
    }

    private static Guid Id(JsonElement body, string key)
    {
        if (!Guid.TryParseExact(Text(body, key), "D", out var id) || id == Guid.Empty)
            throw new ArgumentException("invalid_sync_operation");
        return id;
    }

    private static string Text(JsonElement body, string key) =>
        body.GetProperty(key).GetString() ?? throw new ArgumentException("invalid_sync_operation");

    private static void RequireShape(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new ArgumentException("invalid_sync_operation");
        var remaining = new HashSet<string>(names, StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!remaining.Remove(property.Name)) throw new ArgumentException("invalid_sync_operation");
        if (remaining.Count != 0) throw new ArgumentException("invalid_sync_operation");
    }
}
