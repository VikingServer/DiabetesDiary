using DiabetesDiary.Domain.Entities;

namespace DiabetesDiary.Api.Services;

public interface ITokenService
{
    string GenerateToken(ApplicationUser user);
}