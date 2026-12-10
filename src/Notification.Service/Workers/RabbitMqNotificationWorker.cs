using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Notification.Service.Hubs;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Contracts.Events;

namespace Notification.Service.Workers;

public class RabbitMqNotificationWorker(
    IConfiguration config,
    IHubContext<CourseHub> hubContext,
    ILogger<RabbitMqNotificationWorker> logger) : BackgroundService
{
    private const string ExchangeName = "registration.events";
    private const string QueueName = "notification.queue";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = config["RabbitMQ:Host"] ?? "localhost",
            Port = int.Parse(config["RabbitMQ:Port"] ?? "5672"),
            UserName = config["RabbitMQ:Username"] ?? "admin",
            Password = config["RabbitMQ:Password"] ?? "Password123!"
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

                await channel.ExchangeDeclareAsync(
                    exchange: ExchangeName,
                    type: ExchangeType.Fanout,
                    durable: true,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    queue: QueueName,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    cancellationToken: stoppingToken);

                await channel.QueueBindAsync(
                    queue: QueueName,
                    exchange: ExchangeName,
                    routingKey: string.Empty,
                    cancellationToken: stoppingToken);

                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += async (_, ea) =>
                {
                    try
                    {
                        var json = Encoding.UTF8.GetString(ea.Body.ToArray());
                        var evt = JsonSerializer.Deserialize<RegistrationChangedEvent>(json);

                        if (evt is not null)
                        {
                            await hubContext.Clients.All.SendAsync("CourseCapacityUpdated", evt, stoppingToken);
                            logger.LogInformation(
                                "[SignalR Broadcast] Sự kiện {EventType} - Lớp {CourseCode} còn {RemainingSeats} chỗ.",
                                evt.EventType, evt.CourseCode, evt.RemainingSeats);
                        }

                        await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "Lỗi xử lý message từ RabbitMQ trong Notification.Service");
                        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, stoppingToken);
                    }
                };

                await channel.BasicConsumeAsync(
                    queue: QueueName,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                logger.LogInformation("Notification.Service đã lắng nghe queue '{QueueName}' thành công.", QueueName);

                // Giữ worker chạy cho tới khi ứng dụng dừng hoặc mất kết nối
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Mất kết nối RabbitMQ, thử kết nối lại sau 5 giây...");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}