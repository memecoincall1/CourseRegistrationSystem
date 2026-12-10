using Notification.Service.Hubs;
using Notification.Service.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .SetIsOriginAllowed(_ => true)
              .AllowCredentials());
});

builder.Services.AddSignalR();
builder.Services.AddHostedService<RabbitMqNotificationWorker>();

var app = builder.Build();

app.UseCors();

app.MapGet("/", () => "Notification SignalR Service is running on port 5003.");
app.MapHub<CourseHub>("/hubs/courses");

app.Run();