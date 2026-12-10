using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;

namespace TaskManagement.Api.Errors;

internal static class ApiProblems
{
    private const string ContentType = "application/problem+json";

    public static string GetTraceId(HttpContext context) => Activity.Current?.Id ?? context.TraceIdentifier;

    public static IActionResult InvalidModelState(ActionContext context)
    {
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateValidationProblemDetails(
            context.HttpContext, context.ModelState, statusCode: StatusCodes.Status400BadRequest);

        return new JsonResult(problem) { StatusCode = problem.Status, ContentType = ContentType };
    }

    public static async Task WriteAsync(
        HttpContext context, ProblemDetails problem, CancellationToken cancellationToken)
    {
        var status = problem.Status ?? context.Response.StatusCode;
        context.Response.StatusCode = status;
        problem.Status = status;

        var service = context.RequestServices.GetRequiredService<IProblemDetailsService>();
        if (!await service.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem }))
        {
            // Keep error responses in the API's JSON format even when no writer matches Accept.
            problem.Title ??= ReasonPhrases.GetReasonPhrase(status);
            problem.Extensions["traceId"] = GetTraceId(context);
            await context.Response.WriteAsJsonAsync(
                problem, problem.GetType(), options: null, contentType: ContentType, cancellationToken: cancellationToken);
        }
    }
}
