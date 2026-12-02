using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Omnia.Api.Auth;
using Omnia.Api.Services;
using Omnia.Shared.Contracts;

namespace Omnia.Api.Controllers;

[ApiController]
[Route("clips")]
[Authorize]
[EnableRateLimiting("api")]
public sealed class ClipsController(IClipService clipService) : ControllerBase
{
    private const int DefaultPageSize = 50;
    private const int MaxPageSize = 200;

    [HttpGet]
    public async Task<ActionResult<ClipPage>> GetClips(
        [FromQuery] int? limit,
        [FromQuery] long? before,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var pageSize = limit ?? DefaultPageSize;
        if (pageSize is < 1 or > MaxPageSize)
        {
            ModelState.AddModelError("limit", $"limit must be between 1 and {MaxPageSize}.");
            return ValidationProblem(ModelState);
        }

        if (before is <= 0)
        {
            ModelState.AddModelError("before", "before must be a positive cursor returned by a previous page.");
            return ValidationProblem(ModelState);
        }

        var page = await clipService.GetClipsAsync(userId, pageSize, before, cancellationToken);
        return Ok(page);
    }

    [HttpPost]
    public async Task<ActionResult<ClipDto>> CreateClip(CreateClipRequest request, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        if (!ValidateContent(request.Content))
        {
            return ValidationProblem(ModelState);
        }

        if (!ClipLimits.IsWithinLimit(request.Content))
        {
            return PayloadTooLarge($"Clips are limited to {ClipLimits.MaxContentBytes} bytes.");
        }

        // The .NET SignalR client caps inbound frames at 32 KB. Refuse anything whose serialized
        // broadcast could exceed that, before it is persisted and breaks every receiver.
        var frameSize = JsonSerializer.SerializeToUtf8Bytes(
            new ClipDto(Guid.Empty, request.Content, request.DeviceId, DateTimeOffset.UtcNow)).Length;
        if (frameSize > ClipLimits.MaxBroadcastBytes)
        {
            return PayloadTooLarge("Clip is too large to broadcast after escaping.");
        }

        try
        {
            var clip = await clipService.CreateAsync(userId, request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, clip);
        }
        catch (QuotaExceededException exception)
        {
            return PayloadTooLarge(exception.Message);
        }
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteClip(Guid id, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        if (!await clipService.DeleteAsync(userId, id, cancellationToken))
        {
            return NotFound(new ProblemDetails
            {
                Title = "Clip not found.",
                Status = StatusCodes.Status404NotFound
            });
        }

        return NoContent();
    }

    private bool ValidateContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            ModelState.AddModelError(nameof(CreateClipRequest.Content), "Content is required.");
        }

        return ModelState.IsValid;
    }

    private ObjectResult PayloadTooLarge(string title) =>
        StatusCode(StatusCodes.Status413PayloadTooLarge, new ProblemDetails
        {
            Title = title,
            Status = StatusCodes.Status413PayloadTooLarge
        });
}
