namespace MinePortal.Models.Java;

public sealed record JavaCompatibilityResult(
    bool IsCompatible,
    string MinecraftVersionId,
    int RequiredMajorVersion,
    int? ActualMajorVersion,
    string? JavaPath,
    string Message);

public sealed class JavaCompatibilityException : InvalidOperationException
{
    public JavaCompatibilityException(JavaCompatibilityResult result)
        : base(result.Message)
    {
        Result = result;
    }

    public JavaCompatibilityResult Result { get; }

    public string MinecraftVersionId => Result.MinecraftVersionId;

    public int RequiredMajorVersion => Result.RequiredMajorVersion;
}
