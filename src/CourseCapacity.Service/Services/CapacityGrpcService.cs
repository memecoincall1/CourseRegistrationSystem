using CourseCapacity.Service.Data;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Grpc;

namespace CourseCapacity.Service.Services;

public class CapacityGrpcService(CapacityDbContext db, ILogger<CapacityGrpcService> logger)
    : CapacityGrpc.CapacityGrpcBase
{
    public override async Task<CourseListReply> GetAllCourses(EmptyRequest request, ServerCallContext context)
    {
        var courses = await db.Courses.AsNoTracking().OrderBy(c => c.Code).ToListAsync();
        var reply = new CourseListReply();
        reply.Courses.AddRange(courses.Select(MapToReply));
        return reply;
    }

    public override async Task<CourseReply> GetCourseById(CourseIdRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.CourseId, out var id))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "CourseId không hợp lệ"));

        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "Không tìm thấy lớp học phần"));

        return MapToReply(course);
    }

    public override async Task<SeatReply> ReserveSeat(SeatRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.CourseId, out var id))
            return new SeatReply { Success = false, Message = "CourseId không hợp lệ" };

        // Cập nhật nguyên tử chống Race Condition khi nhiều sinh viên đăng ký cùng lúc
        var rows = await db.Courses
            .Where(c => c.Id == id && c.EnrolledCount < c.MaxCapacity)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.EnrolledCount, c => c.EnrolledCount + 1));

        if (rows == 0)
        {
            logger.LogWarning("Từ chối giữ chỗ cho SV {StudentId} vào lớp {CourseId} (hết chỗ hoặc không tồn tại)", request.StudentId, id);
            return new SeatReply { Success = false, Message = "Lớp học phần đã đủ chỗ hoặc không tồn tại." };
        }

        var updated = await db.Courses.AsNoTracking().FirstAsync(c => c.Id == id);
        var remaining = updated.MaxCapacity - updated.EnrolledCount;
        logger.LogInformation("Giữ chỗ thành công lớp {Code} cho SV {StudentId}. Còn lại: {Remaining}", updated.Code, request.StudentId, remaining);

        return new SeatReply { Success = true, Message = "Giữ chỗ thành công", RemainingSeats = remaining };
    }

    public override async Task<SeatReply> ReleaseSeat(SeatRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.CourseId, out var id))
            return new SeatReply { Success = false, Message = "CourseId không hợp lệ" };

        var rows = await db.Courses
            .Where(c => c.Id == id && c.EnrolledCount > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.EnrolledCount, c => c.EnrolledCount - 1));

        if (rows == 0)
            return new SeatReply { Success = false, Message = "Không thể trả chỗ." };

        var updated = await db.Courses.AsNoTracking().FirstAsync(c => c.Id == id);
        var remaining = updated.MaxCapacity - updated.EnrolledCount;
        logger.LogInformation("Trả chỗ thành công lớp {Code} từ SV {StudentId}. Còn lại: {Remaining}", updated.Code, request.StudentId, remaining);

        return new SeatReply { Success = true, Message = "Trả chỗ thành công", RemainingSeats = remaining };
    }

    private static CourseReply MapToReply(Course c) => new()
    {
        Id = c.Id.ToString(),
        Code = c.Code,
        Name = c.Name,
        MaxCapacity = c.MaxCapacity,
        EnrolledCount = c.EnrolledCount,
        RemainingSeats = c.MaxCapacity - c.EnrolledCount
    };
}