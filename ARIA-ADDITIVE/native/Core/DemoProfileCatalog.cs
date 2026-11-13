namespace Aria.Additive.Core;

public static class DemoProfileCatalog
{
    public const string ManifestSha256 = "ca5f0b3c058bcf07e70b3e50f9b1c28a46bd18c93d26cdc50239ac5f602feed3";

    public static ProfileCatalog Create(string? root = null) =>
        new(root ?? Path.Combine(AppContext.BaseDirectory, "catalog"), ManifestSha256);
}
