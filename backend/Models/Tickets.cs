namespace backend.Models;

public class Ticket
{
    public int Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = DomainValue.Text(TicketStatus.New);
    public string Type { get; set; } = DomainValue.Text(TicketType.Scheduled);
    public DateTime? DueDate { get; set; }
    public int AtmId { get; set; }
    public string? AtmAddress { get; set; }
    public int CreatedByUserId { get; set; }
    public int? AssigneeUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int FaultTypeId { get; set; }

    public string FaultType { get; set; } = string.Empty;
    public int RepairMinutes { get; set; }
}
