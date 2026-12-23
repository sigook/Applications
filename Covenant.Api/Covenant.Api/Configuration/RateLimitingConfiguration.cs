using System.Threading.RateLimiting;

namespace Covenant.Api.Configuration;

public static class RateLimitingConfiguration
{
    public const string PasswordResetPolicy = "password-reset";
    public const string CandidateApplicationPolicy = "candidate-application";
    public const string ChatStartPolicy = "chat-start";
    public const string ChatMessagePolicy = "chat-message";
    public const string ChatResumePolicy = "chat-resume";

    private const int SegmentsPerWindow = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private const int PasswordResetPermitsPerWindow = 10;
    private const int CandidateApplicationPermitsPerWindow = 30;
    private const int ChatStartPermitsPerWindow = 10;
    private const int ChatMessagePermitsPerWindow = 60;
    private const int ChatResumePermitsPerWindow = 5;

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCovenantRateLimiting() =>
            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.OnRejected = (context, _) =>
                {
                    var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(RateLimitingConfiguration));
                    logger.LogWarning("Rate limit exceeded. Path={Path} ClientIp={ClientIp}", context.HttpContext.Request.Path, ClientIp(context.HttpContext));
                    return ValueTask.CompletedTask;
                };
                options.AddSlidingWindowPerClientIp(PasswordResetPolicy, PasswordResetPermitsPerWindow);
                options.AddSlidingWindowPerClientIp(CandidateApplicationPolicy, CandidateApplicationPermitsPerWindow);
                options.AddSlidingWindowPerClientIp(ChatStartPolicy, ChatStartPermitsPerWindow);
                options.AddSlidingWindowPerClientIp(ChatMessagePolicy, ChatMessagePermitsPerWindow);
                options.AddSlidingWindowPerClientIp(ChatResumePolicy, ChatResumePermitsPerWindow);
            });
    }

    extension(Microsoft.AspNetCore.RateLimiting.RateLimiterOptions options)
    {
        private void AddSlidingWindowPerClientIp(string policy, int permitsPerWindow) =>
            options.AddPolicy(policy, httpContext =>
                RateLimitPartition.GetSlidingWindowLimiter(ClientIp(httpContext), _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = permitsPerWindow,
                    Window = Window,
                    SegmentsPerWindow = SegmentsPerWindow,
                    QueueLimit = 0
                }));
    }

    private static string ClientIp(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
