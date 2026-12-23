using Covenant.Common.Models.Chats;
using FluentValidation;

namespace Covenant.Api.Validators.Chats;

public class ChatCandidateModelValidator : AbstractValidator<ChatCandidateModel>
{
    public const int MaxNameLength = 60;
    public const int MaxEmailLength = 100;
    public const int MaxTextLength = 200;

    public ChatCandidateModelValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(MaxNameLength);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(MaxEmailLength);
        RuleFor(x => x.City).NotEmpty().MaximumLength(MaxTextLength);
        RuleFor(x => x.Phone).MaximumLength(MaxTextLength);
        RuleFor(x => x.Skills).MaximumLength(MaxTextLength);
        RuleFor(x => x.JobNumber).MaximumLength(MaxTextLength);
    }
}
