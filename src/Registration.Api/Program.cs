using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Registration.Api.Data;
using Registration.Api.Messaging;
using Shared.Contracts.Events;
using Shared.Contracts.Grpc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<RegistrationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddGrpcClient<CapacityGrpc.CapacityGrpcClient>(o =>
{
    o.Address = new Uri(builder.Configuration["GrpcSettings:CapacityUrl"] ?? "http://localhost:5001");
});

builder.Services.AddSingleton<RabbitMqPublisher>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RegistrationDbContext>();
    db.Database.EnsureCreated();
}

app.MapGet("/", () => "Registration API is running on port 5002.");

// 1. Tra cứu danh sách lớp học phần
app.MapGet("/courses", async (CapacityGrpc.CapacityGrpcClient grpcClient) =>
{
    var reply = await grpcClient.GetAllCoursesAsync(new EmptyRequest());
    return Results.Ok(reply.Courses);
});

// 2. Tra cứu chi tiết một lớp học phần
app.MapGet("/courses/{id:guid}", async (Guid id, CapacityGrpc.CapacityGrpcClient grpcClient) =>
{
    try
    {
        var course = await grpcClient.GetCourseByIdAsync(new CourseIdRequest { CourseId = id.ToString() });
        return Results.Ok(course);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
    {
        return Results.NotFound(new { message = ex.Status.Detail });
    }
});

// 3. Đăng ký lớp học phần + Phát sự kiện RegistrationCreated
app.MapPost("/registrations", async (
    CreateRegistrationRequest req,
    RegistrationDbContext db,
    CapacityGrpc.CapacityGrpcClient grpcClient,
    RabbitMqPublisher publisher,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(req.StudentId))
        return Results.BadRequest(new { message = "StudentId không được để trống." });

    var exists = await db.Registrations.AnyAsync(r =>
        r.StudentId == req.StudentId && r.CourseId == req.CourseId && r.Status == "Active");
    if (exists)
        return Results.Conflict(new { message = "Sinh viên đã đăng ký lớp học phần này rồi." });

    CourseReply courseInfo;
    try
    {
        courseInfo = await grpcClient.GetCourseByIdAsync(new CourseIdRequest { CourseId = req.CourseId.ToString() });
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
    {
        return Results.NotFound(new { message = "Lớp học phần không tồn tại." });
    }

    var reserveReply = await grpcClient.ReserveSeatAsync(new SeatRequest
    {
        CourseId = req.CourseId.ToString(),
        StudentId = req.StudentId
    });

    if (!reserveReply.Success)
        return Results.BadRequest(new { message = reserveReply.Message });

    var registration = new Registration.Api.Data.Registration
    {
        Id = Guid.NewGuid(),
        StudentId = req.StudentId.Trim(),
        CourseId = req.CourseId,
        CourseCode = courseInfo.Code,
        Status = "Active",
        CreatedAtUtc = DateTime.UtcNow
    };

    try
    {
        db.Registrations.Add(registration);
        await db.SaveChangesAsync();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Lỗi lưu DB đăng ký, tiến hành hoàn chỗ cho lớp {CourseId}", req.CourseId);
        await grpcClient.ReleaseSeatAsync(new SeatRequest { CourseId = req.CourseId.ToString(), StudentId = req.StudentId });
        return Results.Problem("Lỗi hệ thống khi lưu đăng ký.");
    }

    // Phát sự kiện lên RabbitMQ
    var evt = new RegistrationChangedEvent(
        EventId: Guid.NewGuid(),
        EventType: "RegistrationCreated",
        RegistrationId: registration.Id,
        StudentId: registration.StudentId,
        CourseId: registration.CourseId,
        CourseCode: registration.CourseCode,
        RemainingSeats: reserveReply.RemainingSeats,
        TimestampUtc: DateTime.UtcNow
    );
    await publisher.PublishAsync(evt);

    return Results.Created($"/registrations/{registration.Id}", new
    {
        registration,
        remainingSeats = reserveReply.RemainingSeats
    });
});

// 4. Hủy đăng ký lớp học phần + Phát sự kiện RegistrationCancelled
app.MapDelete("/registrations/{id:guid}", async (
    Guid id,
    RegistrationDbContext db,
    CapacityGrpc.CapacityGrpcClient grpcClient,
    RabbitMqPublisher publisher) =>
{
    var reg = await db.Registrations.FirstOrDefaultAsync(r => r.Id == id && r.Status == "Active");
    if (reg is null)
        return Results.NotFound(new { message = "Không tìm thấy phiếu đăng ký đang hiệu lực." });

    reg.Status = "Cancelled";
    await db.SaveChangesAsync();

    var releaseReply = await grpcClient.ReleaseSeatAsync(new SeatRequest
    {
        CourseId = reg.CourseId.ToString(),
        StudentId = reg.StudentId
    });

    var evt = new RegistrationChangedEvent(
        EventId: Guid.NewGuid(),
        EventType: "RegistrationCancelled",
        RegistrationId: reg.Id,
        StudentId: reg.StudentId,
        CourseId: reg.CourseId,
        CourseCode: reg.CourseCode,
        RemainingSeats: releaseReply.RemainingSeats,
        TimestampUtc: DateTime.UtcNow
    );
    await publisher.PublishAsync(evt);

    return Results.Ok(new
    {
        message = "Hủy đăng ký thành công",
        registrationId = reg.Id,
        remainingSeats = releaseReply.RemainingSeats
    });
});

// 5. Tra cứu danh sách học phần đã đăng ký của sinh viên
app.MapGet("/students/{studentId}/registrations", async (string studentId, RegistrationDbContext db) =>
{
    var list = await db.Registrations
        .AsNoTracking()
        .Where(r => r.StudentId == studentId)
        .OrderByDescending(r => r.CreatedAtUtc)
        .ToListAsync();

    return Results.Ok(list);
});

app.Run();

public record CreateRegistrationRequest(string StudentId, Guid CourseId);