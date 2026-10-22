using Microsoft.AspNetCore.Identity;

namespace DiabetesDiary.Domain.Entities;

public class ApplicationUser : IdentityUser<Guid>
{
    public decimal TargetMin { get; set; }
    public decimal TargetMax { get; set; }
}
