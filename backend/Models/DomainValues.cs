namespace backend.Models;

/// <summary>Единые доменные значения. В БД они хранятся строками для совместимости SQL-схемы.</summary>
public enum UserRole { Admin, Engineer }
public enum TicketStatus { New, InProgress, Closed, Cancelled }
public enum TicketType { Scheduled, Repair }
public enum AtmStatus { Operational, NeedsMaintenance, UnderRepair, OutOfService }

public static class DomainValue
{
    public const string AdminRole = nameof(UserRole.Admin);
    public const string EngineerRole = nameof(UserRole.Engineer);
    public static string Text<T>(T value) where T : struct, Enum => value.ToString();
    public static bool IsValid<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed);
}
