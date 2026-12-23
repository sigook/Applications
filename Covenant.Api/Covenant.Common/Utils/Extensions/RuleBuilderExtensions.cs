using Covenant.Common.Resources;
using FluentValidation;

namespace Covenant.Common.Utils.Extensions;

public static class RuleBuilderExtensions
{
    private const int PhoneExtMinimum = 0;
    private const int PhoneExtMaximum = 99999999;
    private const int DocumentDescriptionMaxLength = 100;

    extension<T>(IRuleBuilder<T, string> ruleBuilder)
    {
        public IRuleBuilderOptions<T, string> DocumentDescription() =>
            ruleBuilder
                .NotEmpty().WithMessage("Description is required")
                .MaximumLength(DocumentDescriptionMaxLength).WithMessage($"Description must be at most {DocumentDescriptionMaxLength} characters")
                .Matches("^[-_ a-zA-Z0-9]+$").WithMessage("Description can only contain letters, numbers, spaces, - and _");

        public IRuleBuilderOptions<T, string> PhoneNumber() =>
            ruleBuilder
                .Must(v => CommonValidators.IsValidPhoneNumber(v))
                .WithName(ApiResources.Phone)
                .WithMessage("'{PropertyName}' is not in the correct format.");
    }

    extension<T>(IRuleBuilder<T, int?> ruleBuilder)
    {
        public IRuleBuilderOptions<T, int?> PhoneExt() =>
            ruleBuilder.InclusiveBetween(PhoneExtMinimum, PhoneExtMaximum).WithName(ApiResources.PhoneExt);
    }

    extension<T, TElement>(IRuleBuilder<T, IEnumerable<TElement>> ruleBuilder)
    {
        public IRuleBuilderOptions<T, IEnumerable<TElement>> ListMustContainAtLeastOneElement() =>
            ruleBuilder.Must(list => list is not null && list.Any()).WithMessage("{PropertyName} must contain at least one element");
    }
}
