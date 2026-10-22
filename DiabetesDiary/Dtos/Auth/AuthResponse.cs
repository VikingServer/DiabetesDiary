namespace DiabetesDiary.Api.Dtos.Auth;

public record AuthResponse(string Token, string Email, Guid UserId);