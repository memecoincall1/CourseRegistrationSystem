namespace Registration.Api.Data;

public class Registration
{
    public Guid Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public Guid CourseId { get; set; }
    public string CourseCode { get; set; } = string.Empty;
    public string Status { get; set; } = "Active"; // "Active" hoặc "Cancelled"
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}