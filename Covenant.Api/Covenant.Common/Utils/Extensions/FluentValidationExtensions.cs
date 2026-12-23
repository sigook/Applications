using Covenant.Common.Functionals;
using FluentValidation.Results;

namespace Covenant.Common.Utils.Extensions;

public static class FluentValidationExtensions
{
    extension(ValidationResult result)
    {
        public Result ToResultFailure() => Result.Fail(result.ToResultErrors());

        public Result<T> ToResultFailure<T>() => Result.Fail<T>(result.ToResultErrors());

        private IEnumerable<ResultError> ToResultErrors() => result.Errors.Select(e => new ResultError(e.PropertyName, e.ErrorMessage));
    }
}
