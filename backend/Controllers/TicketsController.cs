using backend.Models;
using backend.Dtos;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace backend.Controllers;

[ApiController]
[Route("api/tickets")]
[Authorize]
public class TicketsController : ControllerBase
{
    private readonly ITicketService _service;
    public TicketsController(ITicketService service) => _service = service;

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        if (User.IsInRole(DomainValue.AdminRole)) return Ok(await _service.GetAllAsync());
        if (!User.IsInRole(DomainValue.EngineerRole)) return Forbid();
        return Ok(await _service.GetAllAsync(GetCurrentUserId()));
    }

    [HttpGet("fault-types")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> GetFaultTypes([FromQuery] string? type = null)
    {
        if (type is not null && !DomainValue.IsValid<TicketType>(type))
            return Problem(title: "Недопустимый тип заявки", detail: "Допустимы только Scheduled и Repair.", statusCode: 400);
        return Ok(await _service.GetFaultTypesAsync(type));
    }

    [HttpGet("estimate")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Estimate([FromQuery] int faultTypeId)
    {
        var estimate = await _service.GetScheduleEstimateAsync(faultTypeId);
        return estimate is null
            ? Problem(title: "Вид работ не найден", detail: "Выбранный вид работ не найден или отключён.", statusCode: 404)
            : Ok(estimate);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        if (User.IsInRole(DomainValue.AdminRole))
        {
            var adminTicket = await _service.GetByIdAsync(id);
            return adminTicket is null ? Problem(title: "Заявка не найдена", detail: "Заявка с указанным идентификатором не существует.", statusCode: 404) : Ok(adminTicket);
        }
        if (!User.IsInRole(DomainValue.EngineerRole)) return Forbid();
        var ticket = await _service.GetByIdAsync(id, GetCurrentUserId());
        return ticket is null ? Problem(title: "Заявка недоступна", detail: "Заявка не найдена или не назначена вам.", statusCode: 404) : Ok(ticket);
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Create([FromBody] CreateTicketRequest request)
    {
        var created = await _service.CreateAsync(
            request.Title, request.AtmId, request.Description, request.Type,
            GetCurrentUserId(), request.FaultTypeId);

        return created is null
            ? Problem(title: "Невозможно создать заявку", detail: "Проверьте тип заявки, вид работ и наличие активного банкомата.", statusCode: 400)
            : CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPatch("{id:int}/assignee")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Assign(int id, [FromBody] PatchAssigneeRequest request)
    {
        var success = await _service.AssignAsync(id, request.AssigneeUserId);
        return success ? Ok(await _service.GetByIdAsync(id)) : Problem(title: "Ресурс не найден", detail: "Заявка или активный инженер не найдены.", statusCode: 404);
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "EngineerOnly")]
    public async Task<IActionResult> ChangeStatus(int id, [FromBody] PatchStatusRequest request)
    {
        var (code, ticket) = await _service.ChangeStatusAsync(id, request.Status, GetCurrentUserId());
        return code switch
        {
            TicketStatusChangeResult.Ok => Ok(ticket),
            TicketStatusChangeResult.NotFound => Problem(title: "Заявка не найдена", detail: "Заявка с указанным идентификатором не существует.", statusCode: 404),
            TicketStatusChangeResult.InvalidStatus => Problem(title: "Недопустимый статус", detail: "Указан неизвестный статус заявки.", statusCode: 400),
            TicketStatusChangeResult.NeedAssignee => Problem(title: "Нарушение бизнес-правила", detail: "Нельзя начать работу без назначенного инженера.", statusCode: 409),
            TicketStatusChangeResult.NotAssignedToEngineer => Forbid(),
            _ => StatusCode(500)
        };
    }

    private int GetCurrentUserId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
