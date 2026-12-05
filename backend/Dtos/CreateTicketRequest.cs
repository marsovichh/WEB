using backend.Models;
using System.ComponentModel.DataAnnotations;

namespace backend.Dtos;

public class CreateTicketRequest
{
    [Required, StringLength(80, MinimumLength = 5)]
    public string Title { get; set; } = "";

    [Required, Range(1, int.MaxValue)]
    public int AtmId { get; set; }

    [Required, StringLength(500, MinimumLength = 10)]
    public string Description { get; set; } = "";

    [Required, RegularExpression("^(Scheduled|Repair)$")]
    public string Type { get; set; } = DomainValue.Text(TicketType.Repair);

    [Required, Range(1, int.MaxValue)]
    public int FaultTypeId { get; set; }
}
