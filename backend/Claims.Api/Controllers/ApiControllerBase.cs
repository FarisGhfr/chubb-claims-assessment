using System.Security.Claims;
using Claims.Application.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Claims.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected CurrentUser Identity => new(Guid.Parse(User.FindFirstValue("sub")!), Guid.Parse(User.FindFirstValue("tenant")!), User.FindFirstValue("role")!);
    protected IActionResult Respond(Outcome result) => result.Code switch
    {
        OutcomeCode.Success => Ok(result.Value), OutcomeCode.Created => Created(result.Location!, result.Value),
        OutcomeCode.Invalid => BadRequest(result.Value), OutcomeCode.NotFound => NotFound(),
        OutcomeCode.Conflict => Conflict(result.Value), OutcomeCode.Forbidden => Forbid(),
        OutcomeCode.Unauthorized => Unauthorized(), OutcomeCode.NoContent => NoContent(),
        _ => StatusCode(500)
    };
}
