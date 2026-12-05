
using System.ComponentModel.DataAnnotations;

namespace backend.Dtos;

public class PatchStatusRequest
{
    [Required(ErrorMessage = "Статус заявки обязателен")]
    [RegularExpression(
        "^(New|InProgress|Closed|Cancelled)$",
        ErrorMessage = "Недопустимый статус заявки"
    )]
    public string Status { get; set; } = string.Empty;
}
