using Covenant.Common.Configuration;
using Covenant.Common.Entities.Chats;
using Covenant.Common.Enums;
using Covenant.Common.Functionals;
using Covenant.Common.Interfaces;
using Covenant.Common.Models.Chats;
using Covenant.Common.Repositories.Chats;
using Covenant.Core.BL.Interfaces.Chats;
using Covenant.Core.BL.Interfaces.Chats.Tools;
using Covenant.Core.BL.Services.Chats.Prompts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Runtime.CompilerServices;
using System.Text;

namespace Covenant.Core.BL.Services.Chats;

public class ChatService(
    IChatRepository chatRepository,
    IChatModelClient chatModelClient,
    IChatToolDispatcher chatToolDispatcher,
    IOptions<ChatConfiguration> chatOptions,
    TimeProvider timeProvider,
    ILogger<ChatService> logger) : IChatService
{
    public const string ChatUnavailable = "The chat is not available right now";
    public const string ConversationNotFound = "Conversation not found";
    public const string ConversationLimitReached = "This conversation has reached its message limit";
    public const string ReplyFailed = "The assistant could not answer. Please try again";
    public const string EmptyReply = "Sorry, I can't help with that. Is there anything about staffing or jobs I can help you with?";

    private readonly ChatConfiguration configuration = chatOptions.Value;

    public async Task<Result<ChatConversationModel>> StartConversation(ChatSite site)
    {
        if (!configuration.Enabled) return Result.Fail<ChatConversationModel>(ChatUnavailable);

        var conversation = ChatConversation.Start(site, Now());
        await chatRepository.Create(conversation);
        await chatRepository.SaveChangesAsync();
        return Result.Ok(new ChatConversationModel { Id = conversation.Id });
    }

    public async Task<Result<IAsyncEnumerable<ChatStreamEvent>>> SendMessage(Guid conversationId, string message, CancellationToken cancellationToken)
    {
        if (!configuration.Enabled) return Result.Fail<IAsyncEnumerable<ChatStreamEvent>>(ChatUnavailable);

        var conversation = await chatRepository.GetConversation(conversationId);
        if (conversation is null) return Result.Fail<IAsyncEnumerable<ChatStreamEvent>>(ResultError.NotFound(ConversationNotFound));
        if (conversation.CountUserMessages() >= configuration.MaxUserMessages) return Result.Fail<IAsyncEnumerable<ChatStreamEvent>>(ConversationLimitReached);

        var userMessage = conversation.AddMessage(ChatRole.User, message.Trim(), Now());
        await chatRepository.Create(userMessage);
        await chatRepository.SaveChangesAsync();

        var prompt = conversation.Messages
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Role)
            .Select(m => new ChatPromptMessage(m.Role, m.Content))
            .ToList();
        return Result.Ok(StreamReply(conversation, prompt, cancellationToken));
    }

    private async IAsyncEnumerable<ChatStreamEvent> StreamReply(ChatConversation conversation, IReadOnlyList<ChatPromptMessage> prompt, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reply = new StringBuilder();
        var failed = false;
        var request = new ChatModelRequest(ChatSystemPrompt.For(conversation.Site, timeProvider.GetLocalNow().DateTime, conversation.ResumeFileName is not null, conversation.ResumeDetails), prompt, chatToolDispatcher.Definitions);
        await using var deltas = chatModelClient
            .StreamReply(request, call => chatToolDispatcher.Execute(conversation, call), cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            string delta;
            try
            {
                if (!await deltas.MoveNextAsync()) break;
                delta = deltas.Current;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Chat model call failed. ConversationId={ConversationId}", conversation.Id);
                failed = true;
                break;
            }
            reply.Append(delta);
            yield return ChatStreamEvent.Delta(delta);
        }

        if (failed)
        {
            yield return ChatStreamEvent.Error(ReplyFailed);
            yield break;
        }

        if (reply.Length == 0)
        {
            reply.Append(EmptyReply);
            yield return ChatStreamEvent.Delta(EmptyReply);
        }

        var assistantMessage = conversation.AddMessage(ChatRole.Assistant, reply.ToString(), Now());
        await chatRepository.Create(assistantMessage);
        await chatRepository.SaveChangesAsync();
        yield return ChatStreamEvent.Done();
    }

    private DateTime Now() => timeProvider.GetLocalNow().DateTime;
}
