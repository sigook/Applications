using Microsoft.AspNetCore.Mvc;

namespace Covenant.Api.Utils.Extensions;

public static class ControllerResult
{   
    extension(ControllerBase controller)
    {
        public IActionResult GetByIdResult<T>(T detail) where T : class
        {
            if (detail is null) return controller.NotFound();
            return controller.Ok(detail);
        }
    }
}
