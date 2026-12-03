using CourseCapacity.Service.Data;
using CourseCapacity.Service.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGrpc();
builder.Services.AddDbContext<CapacityDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

var app = builder.Build();

// Tự động tạo DB và dữ liệu mẫu khi khởi động
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CapacityDbContext>();
    db.Database.EnsureCreated();

    if (!db.Courses.Any())
    {
        db.Courses.AddRange(
            new Course { Id = Guid.Parse("11111111-1111-1111-1111-111111111111"), Code = "INT3306", Name = "Phát triển ứng dụng phân tán", MaxCapacity = 2, EnrolledCount = 0 },
            new Course { Id = Guid.Parse("22222222-2222-2222-2222-222222222222"), Code = "INT3307", Name = "Kiến trúc hướng dịch vụ", MaxCapacity = 30, EnrolledCount = 28 },
            new Course { Id = Guid.Parse("33333333-3333-3333-3333-333333333333"), Code = "INT3308", Name = "Điện toán đám mây", MaxCapacity = 40, EnrolledCount = 15 }
        );
        db.SaveChanges();
    }
}

app.MapGrpcService<CapacityGrpcService>();
app.MapGet("/", () => "CourseCapacity gRPC Service is running on port 5001.");

app.Run();