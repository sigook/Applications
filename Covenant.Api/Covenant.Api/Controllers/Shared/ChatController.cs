using Covenant.Api.Authorization;
using Covenant.Api.Configuration;
using Covenant.Api.Utils.Extensions;
using Covenant.Common.Models.Chats;
using Covenant.Common.Utils.Extensions;
using Covenant.Core.BL.Interfaces.Chats;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Net.Mime;
using System.Text.Json;

namespace Covenant.Api.Controllers.Shared;

[Route(RouteName)]
[ApiController]
public class ChatController(
    IChatService chatService,
    IChatResumeService chatResumeService,
    IValidator<StartChatModel> startValidator,
    IValidator<SendChatMessageModel> messageValidator) : ControllerBase
{
    public const string RouteName = "api/chat";

    /// <summary>Starts an anonymous conversation with the website assistant.</summary>
    /// <param name="model">Website the visitor is on and their reCAPTCHA response.</param>
    [HttpPost]
    [ServiceFilter(typeof(CaptchaFilter))]
    [EnableRateLimiting(RateLimitingConfiguration.ChatStartPolicy)]
    [ProducesResponseType(typeof(ChatConversationModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Start([FromBody] StartChatModel model)
    {
        var validation = await startValidator.ValidateAsync(model);
        if (!validation.IsValid) return BadRequest(ModelState.AddErrors(validation.ToResultFailure().Errors));
        var result = await chatService.StartConversation(model.Site);
        if (!result) return BadRequest(ModelState.AddErrors(result.Errors));
        return Ok(result.Value);
    }

    /// <summary>Sends a visitor message and streams the assistant reply as server-sent events, each one a JSON <see cref="ChatStreamEvent"/>.</summary>
    /// <param name="conversationId">Identifier returned when the conversation was started.</param>
    /// <param name="model">Message written by the visitor.</param>
    /// <param name="cancellationToken">Aborts the reply when the visitor disconnects.</param>
    [HttpPost("{conversationId:guid}/messages")]
    [EnableRateLimiting(RateLimitingConfiguration.ChatMessagePolicy)]
    [Produces(MediaTypeNames.Text.EventStream, MediaTypeNames.Application.Json)]
    [ProducesResponseType(typeof(ChatStreamEvent), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SendMessage([FromRoute] Guid conversationId, [FromBody] SendChatMessageModel model, CancellationToken cancellationToken)
    {
        var validation = await messageValidator.ValidateAsync(model, cancellationToken);
        if (!validation.IsValid) return BadRequest(ModelState.AddErrors(validation.ToResultFailure().Errors));
        var result = await chatService.SendMessage(conversationId, model.Message, cancellationToken);
        if (!result) return result.IsNotFound ? NotFound() : BadRequest(ModelState.AddErrors(result.Errors));

        Response.ContentType = MediaTypeNames.Text.EventStream;
        Response.Headers.CacheControl = "no-cache";
        await foreach (var streamEvent in result.Value.WithCancellation(cancellationToken))
        {
            await Response.WriteAsync($"data: {JsonSerializer.Serialize(streamEvent, JsonSerializerOptions.Web)}\n\n", cancellationToken);
            await Response.Body.FlushAsync(cancellationToken);
        }
        return new EmptyResult();
    }

    /// <summary>Attaches the visitor's resume to the conversation and reads its details for the assistant when it is a PDF.</summary>
    /// <param name="conversationId">Identifier returned when the conversation was started.</param>
    /// <param name="cancellationToken">Aborts the upload when the visitor disconnects.</param>
    [HttpPost("{conversationId:guid}/resume")]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting(RateLimitingConfiguration.ChatResumePolicy)]
    [ProducesResponseType(typeof(ChatResumeModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadResume([FromRoute] Guid conversationId, CancellationToken cancellationToken)
    {
        var file = HttpContext.Request.Form.Files.FirstOrDefault();
        await using var resume = file?.OpenReadStream();
        var result = await chatResumeService.UploadResume(conversationId, resume, file?.FileName, cancellationToken);
        if (!result) return result.IsNotFound ? NotFound() : BadRequest(ModelState.AddErrors(result.Errors));
        return Ok(result.Value);
    }
}
