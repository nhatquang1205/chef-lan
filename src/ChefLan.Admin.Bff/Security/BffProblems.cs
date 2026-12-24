using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Admin.Bff.Security;

internal static class BffProblems
{
    public const string NotSignedIn = "bff.not_signed_in";
    public const string SessionExpired = "bff.session_expired";
    public const string BadOrigin = "bff.bad_origin";
    public const string UpstreamUnavailable = "bff.upstream_unavailable";

    public static Task WriteAsync(HttpContext context, int status, string code)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = code switch
            {
                NotSignedIn => "Not signed in",
                SessionExpired => "Session expired",
                BadOrigin => "Origin not allowed",
                _ => "Upstream service failed",
            },
            Instance = context.Request.Path,
        };
        problem.Extensions["code"] = code;
        context.Response.StatusCode = status;

        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }
}
