// Middleware/MiddlewareExtensions.cs
using Microsoft.AspNetCore.Diagnostics;
using System.Text.Json;

namespace EmployeeMonitoringServer.Middleware;

public static class MiddlewareExtensions
{
	public static IApplicationBuilder UseCustomExceptionHandler(this IApplicationBuilder app)
	{
		app.UseExceptionHandler(errorApp =>
		{
			errorApp.Run(async context =>
			{
				var exceptionHandlerFeature = context.Features.Get<IExceptionHandlerFeature>();
				if (exceptionHandlerFeature != null)
				{
					var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
					var exception = exceptionHandlerFeature.Error;

					logger.LogError(exception, "Unhandled exception occurred. Path: {Path}", context.Request.Path);

					context.Response.StatusCode = 500;
					context.Response.ContentType = "application/json";

					var response = new
					{
						error = new
						{
							message = "An internal server error occurred.",
							details = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development" ? exception.ToString() : null,
							path = context.Request.Path.Value,
							timestamp = DateTime.Now
						}
					};

					await context.Response.WriteAsync(JsonSerializer.Serialize(response));
				}
			});
		});

		return app;
	}

	public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app)
	{
		app.Use(async (context, next) =>
		{
			var logger = context.RequestServices.GetRequiredService<ILogger<RequestLoggingMiddleware>>();
			var startTime = DateTime.Now;

			// Log request
			logger.LogInformation("Request: {Method} {Path} from {RemoteIpAddress}",
				context.Request.Method,
				context.Request.Path,
				context.Connection.RemoteIpAddress);

			await next();

			// Log response
			var duration = DateTime.Now - startTime;
			logger.LogInformation("Response: {StatusCode} in {Duration}ms",
				context.Response.StatusCode,
				duration.TotalMilliseconds);
		});

		return app;
	}

	public static IApplicationBuilder UseApiKeyValidation(this IApplicationBuilder app)
	{
		app.Use(async (context, next) =>
		{
			// Skip validation for static files and web pages
			if (context.Request.Path.StartsWithSegments("/api"))
			{
				var apiKey = context.Request.Headers["X-API-Key"].FirstOrDefault();
				var clientId = context.Request.Headers["X-Client-ID"].FirstOrDefault();

				// For client endpoints, validate client ID
				if (context.Request.Path.StartsWithSegments("/api/systeminfo") ||
					context.Request.Path.StartsWithSegments("/api/screenshots") ||
					context.Request.Path.StartsWithSegments("/api/activities") ||
					context.Request.Path.StartsWithSegments("/api/heartbeat") ||
					context.Request.Path.StartsWithSegments("/api/configuration"))
				{
					if (string.IsNullOrEmpty(clientId))
					{
						context.Response.StatusCode = 401;
						await context.Response.WriteAsync("Client ID required");
						return;
					}

					// Add client ID to context for later use
					context.Items["ClientId"] = clientId;
				}
			}

			await next();
		});

		return app;
	}

	public static IApplicationBuilder UseRateLimiting(this IApplicationBuilder app)
	{
		app.Use(async (context, next) =>
		{
			var rateLimiter = context.RequestServices.GetRequiredService<IRateLimitService>();
			var clientIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

			if (!await rateLimiter.IsAllowedAsync(clientIp, context.Request.Path))
			{
				context.Response.StatusCode = 429;
				context.Response.Headers.Add("Retry-After", "60");
				await context.Response.WriteAsync("Rate limit exceeded");
				return;
			}

			await next();
		});

		return app;
	}
}

public class RequestLoggingMiddleware
{
	// Placeholder class for logger category
}

public interface IRateLimitService
{
	Task<bool> IsAllowedAsync(string clientId, string endpoint);
}

public class RateLimitService : IRateLimitService
{
	private readonly Dictionary<string, List<DateTime>> _requestHistory = new();
	private readonly object _lock = new object();
	private const int MaxRequests = 100; // requests per minute
	private const int WindowMinutes = 1;

	public Task<bool> IsAllowedAsync(string clientId, string endpoint)
	{
		lock (_lock)
		{
			var key = $"{clientId}:{endpoint}";
			var now = DateTime.Now;
			var windowStart = now.AddMinutes(-WindowMinutes);

			if (!_requestHistory.ContainsKey(key))
			{
				_requestHistory[key] = new List<DateTime>();
			}

			var requests = _requestHistory[key];

			// Remove old requests
			requests.RemoveAll(r => r < windowStart);

			if (requests.Count >= MaxRequests)
			{
				return Task.FromResult(false);
			}

			requests.Add(now);
			return Task.FromResult(true);
		}
	}
}

public static class SecurityHeaders
{
	public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
	{
		app.Use(async (context, next) =>
		{
			// Add security headers
			context.Response.Headers.Add("X-Content-Type-Options", "nosniff");
			context.Response.Headers.Add("X-Frame-Options", "DENY");
			context.Response.Headers.Add("X-XSS-Protection", "1; mode=block");
			context.Response.Headers.Add("Referrer-Policy", "strict-origin-when-cross-origin");

			// Only add HSTS in production with HTTPS
			var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
			if (context.Request.IsHttps && env != "Development")
			{
				context.Response.Headers.Add("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
			}

			await next();
		});

		return app;
	}
}

public class HealthCheckMiddleware
{
	private readonly RequestDelegate _next;
	private readonly ILogger<HealthCheckMiddleware> _logger;

	public HealthCheckMiddleware(RequestDelegate next, ILogger<HealthCheckMiddleware> logger)
	{
		_next = next;
		_logger = logger;
	}

	public async Task InvokeAsync(HttpContext context)
	{
		if (context.Request.Path == "/health")
		{
			var health = new
			{
				status = "healthy",
				timestamp = DateTime.Now,
				version = "1.0.0",
				environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Unknown"
			};

			context.Response.ContentType = "application/json";
			await context.Response.WriteAsync(JsonSerializer.Serialize(health));
			return;
		}

		await _next(context);
	}
}

// Extension method to add all middleware
public static class ApplicationBuilderExtensions
{
	public static IApplicationBuilder UseMonitoringMiddleware(this IApplicationBuilder app, bool isDevelopment = false)
	{
		if (isDevelopment)
		{
			app.UseRequestLogging();
		}

		app.UseSecurityHeaders();
		app.UseCustomExceptionHandler();
		app.UseMiddleware<HealthCheckMiddleware>();

		// Uncomment if you want to use rate limiting
		// app.UseRateLimiting();

		// Uncomment if you want to use API key validation
		// app.UseApiKeyValidation();

		return app;
	}
}