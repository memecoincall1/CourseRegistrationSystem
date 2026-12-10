namespace Shared.Contracts.Events;

public record RegistrationChangedEvent(
    Guid EventId,
    string EventType, // "RegistrationCreated" hoặc "RegistrationCancelled"
    Guid RegistrationId,
    string StudentId,
    Guid CourseId,
    string CourseCode,
    int RemainingSeats,
    DateTime TimestampUtc
);