using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace TaskManagement.Api.Auth;

internal sealed class TrustedOriginFilter(IConfiguration configuration) : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        var origins = request.Headers.Origin;
        if (origins.Count == 0)
        {
            return;
        }

        var sameOrigin = $"{request.Scheme}://{request.Host}";
        if (origins.Count != 1 || (origins[0] != sameOrigin && origins[0] != configuration["Frontend:Origin"]))
        {
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }
}
