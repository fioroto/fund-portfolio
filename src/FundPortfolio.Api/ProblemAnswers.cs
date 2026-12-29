using Microsoft.Data.SqlClient;

namespace FundPortfolio.Api;

/// <summary>How the API says that something is wrong: always as problem details (RFC 9457), and with the reason when the request is what is wrong.</summary>
internal static class ProblemAnswers
{
    /// <summary>The history of a table refuses a transaction that began before the last change of the row.</summary>
    private const int TransactionOlderThanRow = 13535;

    public static IServiceCollection AddProblemAnswers(this IServiceCollection services)
    {
        // Otherwise a body that is not what is expected gets an answer without the reason.
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        return services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            if (context.Exception is BadHttpRequestException exception)
            {
                context.ProblemDetails.Detail = (exception.InnerException ?? exception).Message;
            }
        });
    }

    public static void UseProblemAnswers(this WebApplication app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            StatusCodeSelector = exception => exception switch
            {
                BadHttpRequestException badRequest => badRequest.StatusCode,
                // Another request about the same portfolio ended first, and what it registered stays.
                SqlException { Number: TransactionOlderThanRow } => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status500InternalServerError,
            },
        });
        app.UseStatusCodePages();
    }
}
