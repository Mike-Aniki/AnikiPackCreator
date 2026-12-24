using AnikiVisualPackCreator.Models;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Text.RegularExpressions;

namespace AnikiVisualPackCreator.Services;

public enum PackValidationOperation
{
    Export,
    Publish
}

public sealed class PackValidationResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public bool IsValid => Errors.Count == 0;
}

public static class PackValidationService
{
    private static readonly Regex VersionPattern = new(
        @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static PackValidationResult ValidateCommon(
        PackArchiveKind kind,
        string? packId,
        string? packName,
        string? author,
        string? version,
        string? description,
        string? communityPreviewPath,
        PackValidationOperation operation)
    {
        var result = new PackValidationResult();

        if (string.IsNullOrWhiteSpace(packName))
        {
            result.Errors.Add(Loc.Get("ValidationPackNameRequired"));
        }

        if (string.IsNullOrWhiteSpace(author))
        {
            result.Errors.Add(Loc.Get("ValidationAuthorRequired"));
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            result.Errors.Add(Loc.Get("ValidationVersionRequired"));
        }
        else if (!IsValidVersion(version))
        {
            result.Errors.Add(Loc.Get("ValidationInvalidVersion"));
        }

        if (!string.IsNullOrWhiteSpace(packName) && string.IsNullOrWhiteSpace(packId))
        {
            result.Errors.Add(Loc.Get("ValidationPackIdRequired"));
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            result.Errors.Add(Loc.Get("ValidationDescriptionRequired"));
        }
        else if (description.Length > 160)
        {
            result.Errors.Add(Loc.Get("ValidationDescriptionTooLong"));
        }

        if (string.IsNullOrWhiteSpace(communityPreviewPath))
        {
            result.Errors.Add(Loc.Get("ValidationPreviewRequired"));
        }
        else
        {
            try
            {
                CommunityPreviewService.ValidatePreviewFile(communityPreviewPath);
            }
            catch (Exception exception)
            {
                result.Errors.Add(exception.Message);
            }
        }

        return result;
    }

    public static void EnsureExportCommon(
        PackArchiveKind kind,
        string? packId,
        string? packName,
        string? author,
        string? version,
        string? description,
        string? communityPreviewPath)
    {
        var result = ValidateCommon(
            kind,
            packId,
            packName,
            author,
            version,
            description,
            communityPreviewPath,
            PackValidationOperation.Export);

        if (!result.IsValid)
        {
            throw new InvalidOperationException(FormatErrors(result));
        }
    }

    public static bool IsValidVersion(string? version)
    {
        return !string.IsNullOrWhiteSpace(version) && VersionPattern.IsMatch(version.Trim());
    }

    public static string NormalizeText(string? value) => (value ?? string.Empty).Trim();

    public static string GetKindDisplayName(PackArchiveKind kind)
    {
        return kind switch
        {
            PackArchiveKind.Visual => Loc.Get("TabVisualPack"),
            PackArchiveKind.Login => Loc.Get("TabLoginPack"),
            PackArchiveKind.Sound => Loc.Get("TabSoundPack"),
            PackArchiveKind.Color => Loc.Get("TabColorPack"),
            PackArchiveKind.Complete => Loc.Get("TabCompletePack"),
            _ => kind.ToString()
        };
    }

    public static string FormatErrors(PackValidationResult result)
    {
        return string.Join(Environment.NewLine, result.Errors.Select(error => $"• {error}"));
    }

    public static string FormatWarnings(PackValidationResult result)
    {
        return string.Join(Environment.NewLine, result.Warnings.Select(warning => $"• {warning}"));
    }
}
