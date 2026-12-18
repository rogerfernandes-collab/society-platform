using Microsoft.AspNetCore.Http;

namespace Society.Shared;

public static class ApiProblems
{
    public static IResult BadRequest(string detail) => Results.Problem(
        statusCode: StatusCodes.Status400BadRequest, title: "Bad Request",
        type: "https://www.rfc-editor.org/rfc/rfc9110#section-15.5.1", detail: detail);

    public static IResult Conflict(string detail) => Results.Problem(
        statusCode: StatusCodes.Status409Conflict, title: "Conflict",
        type: "https://www.rfc-editor.org/rfc/rfc9110#section-15.5.10", detail: detail);

    public static void Configure(Microsoft.AspNetCore.Http.ProblemDetailsOptions options)
    {
        options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            if (problem.Status == 400)
            {
                problem.Title = "Bad Request";
                problem.Type = "https://www.rfc-editor.org/rfc/rfc9110#section-15.5.1";
            }
            else if (problem.Status == 409)
            {
                problem.Title = "Conflict";
                problem.Type = "https://www.rfc-editor.org/rfc/rfc9110#section-15.5.10";
            }
        };
    }
}
