using SkiaSharp;
using System.ComponentModel.DataAnnotations;
using DiabetesDiary.Domain.Entities;
using DiabetesDiary.Domain.Interfaces;

namespace DiabetesDiary.Services;

public sealed class RecipePhotoService(IRecipePhotoRepository repository) : IRecipePhotoService
{
    public const int MaxBytes = 5 * 1024 * 1024;

    public Task<RecipePhoto?> GetAsync(Guid recipeId, Guid userId, CancellationToken cancellationToken)
    {
        return repository.GetAsync(recipeId, userId, cancellationToken);
    }

    public Task<bool> SaveAsync(Guid recipeId, Guid userId, byte[] content, CancellationToken cancellationToken)
    {
        if (content.Length < 12 || content.Length > MaxBytes)
            throw new ValidationException("Проверьте размер фотографии. Максимум — 5 МБ.");

        var contentType = GetImageType(content);

        if (contentType is null)
            throw new ValidationException("Поддерживаются фотографии JPEG, PNG и WebP.");

        if (contentType == "image/jpeg" && !content.AsSpan().EndsWith(new byte[] { 255, 217 }))
            throw new ValidationException("Незавершённый JPEG.");

        if (contentType == "image/webp" && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(content.AsSpan(4)) != content.Length - 8)
            throw new ValidationException("Неверная длина WebP.");

        ValidateImage(content);

        var photo = new RecipePhoto
        {
            RecipeId = recipeId,
            Content = content,
            ContentType = contentType,
            UpdatedAt = DateTime.UtcNow
        };

        return repository.SaveAsync(photo, userId, cancellationToken);
    }

    private static void ValidateImage(byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        using var codec = SKCodec.Create(stream);
        if (codec is null)
            throw new ValidationException("Не удалось прочитать изображение.");

        if (codec.FrameCount > 1)
            throw new ValidationException("Анимированные фотографии не поддерживаются.");

        var width = codec.Info.Width;
        var height = codec.Info.Height;
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192 || (long)width * height > 16_000_000)
            throw new ValidationException("Максимум 8192 пикселя по стороне и 16 Мп на фото.");

        // Four bytes per pixel, at most 64,000,000 bytes for the decoded frame.
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap();
        if (!bitmap.TryAllocPixels(info) || codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new ValidationException("Не удалось декодировать фотографию.");
    }

    private static string? GetImageType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return "image/png";

        if (bytes.StartsWith(new byte[] { 255, 216, 255 }))
            return "image/jpeg";

        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";

        return null;
    }
}