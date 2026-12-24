namespace AnikiVisualPackCreator.Models;

public sealed class PackRestoreResult
{
    public PackArchiveKind Kind { get; init; }
    public string ProjectPath { get; init; } = string.Empty;
    public string RestoreDirectory { get; init; } = string.Empty;
    // True when the project already existed: it was opened again, nothing was extracted
    public bool Reused { get; init; }
    public IReadOnlyList<string> ChildProjectPaths { get; init; } = Array.Empty<string>();
}
