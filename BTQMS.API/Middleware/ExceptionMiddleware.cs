using BTQMS.Application.DTOs;
using BTQMS.Domain.Exceptions;
using System.Net;
using System.Text.Json;

namespace BTQMS.API.Middleware;

// ── Global exception handler middleware ───────────────────────────────────────
public class ExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionMiddleware> _logger;

    public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
    {
        _next   = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(ctx, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext ctx, Exception ex)
    {
        var (statusCode, code, message) = ex switch
        {
            NotFoundException e          => (HttpStatusCode.NotFound,            e.Code, e.Message),
            InsufficientStockException e => (HttpStatusCode.Conflict,            e.Code, e.Message),
            UnauthorizedException e      => (HttpStatusCode.Forbidden,           e.Code, e.Message),
            BusinessRuleException e      => (HttpStatusCode.UnprocessableEntity, e.Code, e.Message),
            DomainException e            => (HttpStatusCode.BadRequest,          e.Code, e.Message),
            _                            => (HttpStatusCode.InternalServerError, "INTERNAL_ERROR",
                                             "An unexpected error occurred. Please contact support.")
        };

        if (statusCode == HttpStatusCode.InternalServerError)
            _logger.LogError(ex, "Unhandled exception: {Message}", ex.Message);

        ctx.Response.StatusCode  = (int)statusCode;
        ctx.Response.ContentType = "application/json";

        var correlationId = ctx.TraceIdentifier;
        ctx.Response.Headers["X-Correlation-Id"] = correlationId;

        var response = ApiResponse<object>.Fail(code, message);
        await ctx.Response.WriteAsync(JsonSerializer.Serialize(response,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }
}
