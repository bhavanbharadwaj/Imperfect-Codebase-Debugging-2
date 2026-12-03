using System.Text.Json.Serialization;
using Remind.Api;
using Remind.Data;
using Remind.Delivery;
using Remind.Messaging;
using Remind.Services;
using Remind.Workers;

namespace Remind;

public static class Startup
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddControllers()
            .AddApplicationPart(typeof(Startup).Assembly)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        builder.Services.AddSingleton(builder.Configuration.GetSection("Workers").Get<WorkerOptions>() ?? new WorkerOptions());
        builder.Services.AddSingleton(builder.Configuration.GetSection("Senders").Get<SenderOptions>() ?? new SenderOptions());
        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddSingleton<IReminderRepository, InMemoryReminderRepository>();
        builder.Services.AddSingleton<DeliveryQueue>();
        builder.Services.AddSingleton<ReminderValidator>();
        builder.Services.AddSingleton<ReminderService>();
        builder.Services.AddSingleton<EmailSender>();
        builder.Services.AddSingleton<WebhookSender>();
        builder.Services.AddSingleton<IReminderSender, CompositeSender>();
        builder.Services.AddHostedService<DueScanner>();
        builder.Services.AddHostedService<DeliveryWorker>();

        var app = builder.Build();

        app.UseMiddleware<ErrorHandlingMiddleware>();
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapControllers();

        return app;
    }
}
