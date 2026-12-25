using System.ComponentModel.DataAnnotations;

namespace Eyadty_API.DTOs.Assistant;

public sealed class AssistantRequest
{
    [Required, StringLength(500, MinimumLength = 1)] public string Message { get; set; } = "";
    [RegularExpression("^(ar|en)$")] public string Language { get; set; } = "ar";
    [Range(1, int.MaxValue)] public int? DoctorId { get; set; }
}

public sealed record AssistantAction(string Label, string Path);
public sealed record AssistantDoctor(int Id, string Name, string Specialty);
public sealed record AssistantReply(string Intent, string Text, AssistantAction[] Actions,
    AssistantDoctor[]? Doctors = null, string? Date = null);
