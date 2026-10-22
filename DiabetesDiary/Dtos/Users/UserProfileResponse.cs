namespace DiabetesDiary.Dtos.Users;

public record UserProfileResponse(Guid Id, string Email, decimal TargetMin, decimal TargetMax);