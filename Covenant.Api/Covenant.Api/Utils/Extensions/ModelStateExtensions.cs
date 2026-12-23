using Covenant.Common.Functionals;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Covenant.Api.Utils.Extensions;

public static class ModelStateExtensions
{
    extension(ModelStateDictionary modelState)
    {
        public ModelStateDictionary AddErrors(IEnumerable<ResultError> errors)
        {
            foreach (ResultError error in errors)
            {
                modelState.AddModelError(error.Key, error.Message);
            }
            return modelState;
        }

        public ModelStateDictionary AddError(string error, string key = null)
        {
            modelState.AddModelError(key ?? string.Empty, error);
            return modelState;
        }
    }
}
