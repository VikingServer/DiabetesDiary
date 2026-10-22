namespace DiabetesDiary.Api.Dtos.Auth;

public record RegisterRequest(string UserName, string Email, string Password);