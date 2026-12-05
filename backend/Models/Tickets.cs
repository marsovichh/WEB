
namespace backend.Models;

public class Ticket
{
    public int Id { get; set; }

    public string Number { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Status { get; set; } = "New";

    public string Type { get; set; } = "Scheduled";

    public DateTime? DueDate { get; set; }

    public int AtmId { get; set; }

    public string? AtmAddress { get; set; }

    // Пользователь, создавший заявку
    public int CreatedByUserId { get; set; }

    // Пользователь, которому назначена заявка
    public int? AssigneeUserId { get; set; }

    public DateTime CreatedAt { get; set; }
}
