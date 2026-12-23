using Covenant.Common.Models.Chats;
using FluentValidation;

namespace Covenant.Api.Validators.Chats;

public class StartChatModelValidator : AbstractValidator<StartChatModel>
{
    public StartChatModelValidator()
    {
        RuleFor(x => x.Site).IsInEnum();
    }
}
