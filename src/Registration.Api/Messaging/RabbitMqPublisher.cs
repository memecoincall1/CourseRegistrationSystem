using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using Shared.Contracts.Events;

namespace Registration.Api.Messaging;

public class RabbitMqPublisher(IConfiguration config, ILogger<RabbitMqPublisher> logger)
{
    public const string ExchangeName = "registration.events";

    public async Task PublishAsync(RegistrationChangedEvent evt, CancellationToken ct = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = config["RabbitMQ:Host"] ?? "localhost",
            Port = int.Parse(config["RabbitMQ:Port"] ?? "5672"),
            UserName = config["RabbitMQ:Username"] ?? "admin",
            Password = config["RabbitMQ:Password"] ?? "Password123!"
        };

        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        // Khai báo Fanout Exchange để phân phối đồng thời cho nhiều subscriber
        await channel.ExchangeDeclareAsync(
            exchange: ExchangeName,
            type: ExchangeType.Fanout,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(evt));
        var props = new BasicProperties { Persistent = true };

        await channel.BasicPublishAsync(
            exchange: ExchangeName,
            routingKey: string.Empty,
            mandatory: false,
            basicProperties: props,
            body: body,
            cancellationToken: ct);

        logger.LogInformation("Đã phát sự kiện {EventType} (EventId: {EventId}) cho lớp {CourseCode} lên RabbitMQ.",
            evt.EventType, evt.EventId, evt.CourseCode);
    }
}