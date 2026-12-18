using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Users;
using ItTaskSystem.Application.Common.Security;

namespace ItTaskSystem.Api.Controllers;

[Route("api/users")]
[Authorize(Policy = Permissions.UsersManage)]
public sealed class UsersController(IUserManagementService users) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] UserQuery query, CancellationToken cancellationToken) =>
        Success(await users.ListAsync(query, cancellationToken));

    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken cancellationToken) =>
        Success(await users.GetStatsAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken) =>
        Respond(await users.GetAsync(id, cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SaveUserRequest request, CancellationToken cancellationToken) =>
        Respond(await users.CreateAsync(request, cancellationToken), StatusCodes.Status201Created);

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] SaveUserRequest request, CancellationToken cancellationToken) =>
        Respond(await users.UpdateAsync(id, request, cancellationToken));

    [HttpPatch("{id}/status")]
    public async Task<IActionResult> SetStatus(string id, [FromBody] SetUserStatusRequest request, CancellationToken cancellationToken) =>
        Respond(await users.SetStatusAsync(id, request.IsActive, cancellationToken));

    [HttpPost("{id}/resend-credentials")]
    public async Task<IActionResult> ResendCredentials(string id, CancellationToken cancellationToken) =>
        Respond(await users.ResendCredentialsAsync(id, cancellationToken));

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        Respond(await users.DeleteAsync(id, cancellationToken));
}
