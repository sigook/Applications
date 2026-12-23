using Covenant.Common.Configuration;
using Covenant.Common.Models.Chats;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Covenant.Api.Validators.Chats;

public class SendChatMessageModelValidator : AbstractValidator<SendChatMessageModel>
{
    public SendChatMessageModelValidator(IOptions<ChatConfiguration> chatOptions)
    {
        RuleFor(x => x.Message).NotEmpty().MaximumLength(chatOptions.Value.MaxMessageLength);
    }
}
