
using backend.Dtos;
using backend.Services;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[ApiController]
[Route("api/tickets")]
public class TicketsController : ControllerBase
{
    private readonly TicketService _service;

    public TicketsController(TicketService service)
    {
        _service = service;
    }

    // Получение всех заявок из PostgreSQL
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var tickets = await _service.GetAllAsync();

        return Ok(tickets);
    }

    // Получение заявки по ID
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var ticket = await _service.GetByIdAsync(id);

        if (ticket == null)
        {
            return NotFound(new
            {
                message = "Заявка не найдена"
            });
        }

        return Ok(ticket);
    }

    // Создание заявки
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateTicketRequest request)
    {
        var created = await _service.CreateAsync(
            request.Title,
            request.AtmId,
            request.Description,
            request.Type,
            request.DueDate
        );

        if (created == null)
        {
            return BadRequest(new
            {
                message =
                    "Не удалось создать заявку. Проверьте наличие банкомата, типа заявки и пользователя-диспетчера в базе данных."
            });
        }

        return CreatedAtAction(
            nameof(GetById),
            new { id = created.Id },
            created
        );
    }

    // Назначение исполнителя
    [HttpPatch("{id:int}/assignee")]
    public async Task<IActionResult> Assign(
        int id,
        [FromBody] PatchAssigneeRequest request)
    {
        var success = await _service.AssignAsync(
            id,
            request.AssigneeUserId
        );

        if (!success)
        {
            return NotFound(new
            {
                message =
                    "Заявка или исполнитель не найдены"
            });
        }

        return Ok(await _service.GetByIdAsync(id));
    }

    // Изменение статуса
    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(
        int id,
        [FromBody] PatchStatusRequest request)
    {
        var (code, ticket) =
            await _service.ChangeStatusAsync(
                id,
                request.Status
            );

        return code switch
        {
            TicketService.ChangeStatusResultCode.Ok =>
                Ok(ticket),

            TicketService.ChangeStatusResultCode.NotFound =>
                NotFound(new
                {
                    message = "Заявка не найдена"
                }),

            TicketService.ChangeStatusResultCode.InvalidStatus =>
                BadRequest(new
                {
                    message = "Недопустимый статус заявки"
                }),

            TicketService.ChangeStatusResultCode.NeedAssignee =>
                Conflict(new
                {
                    message =
                        "Нельзя взять заявку в работу без исполнителя"
                }),

            _ => StatusCode(500)
        };
    }
}
