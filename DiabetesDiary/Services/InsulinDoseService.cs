using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;
using DiabetesDiary.Dtos.InsulinDoses;
using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Enums;

namespace DiabetesDiary.Services;

public class InsulinDoseService : IInsulinDoseService
{
    private readonly IInsulinDoseRepository _repository;
    private readonly IRepository<Meal> _mealRepository;
    private readonly IInsulinTypeRepository _typeRepository;


    private static InsulinDoseResponse ToResponse(InsulinDose m) => new(m.Id, m.InsulinTypeId, m.DoseKind, m.Units, m.DateTime, m.MealId);

    private async Task ValidateReferencesAsync(Guid userId, int insulinTypeId, Guid? mealId)
    {
        if (!await _typeRepository.ExistsAsync(insulinTypeId))
            throw new ValidationException(new ValidationResult("Тип инсулина не найден.", new[] { "insulinTypeId" }), null, insulinTypeId);
        await ValidateMealAsync(userId, mealId);
    }

    private async Task ValidateMealAsync(Guid userId, Guid? mealId)
    {
        if (!mealId.HasValue)
            return;

        var meal = await _mealRepository.GetByIdAsync(mealId.Value);

        if (meal is null || meal.UserId != userId)
        {
            throw new ValidationException(
                new ValidationResult("Указанный приём пищи не найден.", new[] { "mealId" }),
                validatingAttribute: null,
                value: mealId);
        }
    }

    public InsulinDoseService(IInsulinDoseRepository repository, IRepository<Meal> mealRepository, IInsulinTypeRepository typeRepository)
    {
        _repository = repository;
        _mealRepository = mealRepository;
        _typeRepository = typeRepository;
    }

    public async Task<IEnumerable<InsulinTypeResponse>> GetTypesAsync(InsulinKind? kind = null)
    {
        if (kind.HasValue && !Enum.IsDefined(kind.Value))
        {
            throw new ValidationException(
                new ValidationResult("Указана недопустимая категория инсулина.", new[] { "kind" }),
                validatingAttribute: null,
                value: kind);
        }

        var types = await _typeRepository.GetAllAsync(kind);

        return types.Select(type => new InsulinTypeResponse(type.Id, type.Name, type.Kind));
    }

    public async Task<IEnumerable<InsulinDoseResponse>> GetAllAsync(Guid userId, DateTime? from, DateTime? to)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            throw new ValidationException(
                new ValidationResult("Начало периода не может быть позже окончания.", new[] { "from" }),
                validatingAttribute: null,
                value: from);
        }

        var doses = await _repository.GetByUserIdAsync(userId, from, to);

        return doses.Select(ToResponse);
    }

    public async Task<InsulinDoseResponse?> GetByIdAsync(Guid id, Guid userId)
    {
        var dose = await _repository.GetByIdForUserAsync(id, userId);

        return dose is null ? null : ToResponse(dose);
    }

    public async Task<InsulinDoseResponse> CreateAsync(Guid userId, CreateInsulinDoseRequest request)
    {
        await ValidateReferencesAsync(userId, request.InsulinTypeId, request.MealId);

        var dose = new InsulinDose
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            InsulinTypeId = request.InsulinTypeId,
            DoseKind = request.DoseKind,
            Units = request.Units,
            DateTime = request.DateTime,
            MealId = request.MealId
        };

        await _repository.AddAsync(dose);
        await _repository.SaveChangesAsync();

        return ToResponse(dose);
    }

    public async Task<InsulinDoseResponse?> UpdateAsync(Guid id, Guid userId, UpdateInsulinDoseRequest request)
    {
        var dose = await _repository.GetByIdForUserAsync(id, userId);

        if (dose is null)
            return null;

        await ValidateReferencesAsync(userId, request.InsulinTypeId, request.MealId);

        dose.InsulinTypeId = request.InsulinTypeId;
        dose.DoseKind = request.DoseKind;
        dose.Units = request.Units;
        dose.DateTime = request.DateTime;
        dose.MealId = request.MealId;

        _repository.Update(dose);
        await _repository.SaveChangesAsync();

        return ToResponse(dose);
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId)
    {
        var dose = await _repository.GetByIdForUserAsync(id, userId);

        if (dose is null)
            return false;

        _repository.Delete(dose);
        return await _repository.SaveChangesAsync();
    }
}