using backend.Models;
namespace backend.Services;

public enum TicketStatusChangeResult { Ok, NotFound, InvalidStatus, NeedAssignee, NotAssignedToEngineer }

public interface ITicketService
{
    Task<IReadOnlyList<object>> GetFaultTypesAsync(string? requestType = null);
    Task<object?> GetScheduleEstimateAsync(int faultTypeId);
    Task<IReadOnlyList<Ticket>> GetAllAsync(int? engineerId = null);
    Task<Ticket?> GetByIdAsync(int id, int? engineerId = null);
    Task<Ticket?> CreateAsync(string title, int atmId, string description, string type, int createdByUserId, int faultTypeId);
    Task<bool> AssignAsync(int id, int engineerId);
    Task<(TicketStatusChangeResult code, Ticket? ticket)> ChangeStatusAsync(int id, string status, int engineerId);
}
