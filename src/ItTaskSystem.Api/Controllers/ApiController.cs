using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using ItTaskSystem.Api.Extensions;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Api.Controllers;

[ApiController]
[ApiVersionNeutral]
public abstract class ApiController : ControllerBase
{
    protected ActionResult Problem(List<Error> errors) => this.ToActionResult(errors);

    /// <summary>Wraps a value in the standard success envelope.</summary>
    protected ActionResult Success<T>(T value, int statusCode = StatusCodes.Status200OK)
    {
        Result<T> response = value;
        return StatusCode(statusCode, response);
    }

    /// <summary>Maps a service result to the envelope with the matching HTTP status.</summary>
    protected ActionResult Respond<T>(Result<T> result, int statusCode = StatusCodes.Status200OK) =>
        result.IsError ? Problem(result.Errors) : StatusCode(statusCode, result);
}
