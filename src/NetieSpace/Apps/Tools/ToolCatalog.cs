using System.Reflection;

namespace NetieSpace.Apps.Tools;

/// <summary>
/// One folder per app registers its own tools, so the PDF, Image and Video lanes never edit a shared list.
/// Implement this on a public parameterless class under Apps/Pdf, Apps/Image or Apps/Video.
/// </summary>
public interface IToolProvider
{
    NetieApp App { get; }
    IEnumerable<ToolDefinition> Tools();
}

/// <summary>Every tool in the family, discovered from the providers in this assembly.</summary>
public static class ToolCatalog
{
    private static readonly Lazy<IReadOnlyList<ToolDefinition>> Catalog = new(Discover);

    public static IReadOnlyList<ToolDefinition> All => Catalog.Value;

    public static IEnumerable<ToolDefinition> For(NetieApp app) => All.Where(t => t.App == app);

    public static ToolDefinition? Find(string id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<string> Categories(NetieApp app) =>
        For(app).Select(t => t.Category).Distinct().ToList();

    private static IReadOnlyList<ToolDefinition> Discover()
    {
        var tools = new List<ToolDefinition>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in typeof(ToolCatalog).Assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IToolProvider).IsAssignableFrom(type))
                continue;
            if (type.GetConstructor(Type.EmptyTypes) is null)
                continue;
            var provider = (IToolProvider)Activator.CreateInstance(type)!;
            foreach (var tool in provider.Tools())
            {
                // A duplicate id would silently shadow a tool in the grid: fail loudly instead.
                if (!seen.Add(tool.Id))
                    throw new InvalidOperationException($"Duplicate tool id '{tool.Id}' from {type.FullName}.");
                tools.Add(tool);
            }
        }
        return tools;
    }
}

/// <summary>How a tool's engine is delivered, so the licence gate and the availability reason can be honest.</summary>
public enum EngineDelivery
{
    /// <summary>Netie code or a library compiled into the app.</summary>
    InProcess,

    /// <summary>A separate executable the app launches (its licence does not infect the app).</summary>
    OutOfProcess,

    /// <summary>A Windows component already on the PC.</summary>
    System,

    /// <summary>Software the person installed themselves (Office, Tesseract).</summary>
    Installed,

    /// <summary>Sends content off this PC. Gated by the disclose-first path.</summary>
    Cloud
}

public sealed record ToolEngine(string Name, string License, EngineDelivery Delivery)
{
    public static readonly ToolEngine Netie = new("Netie", "Netie", EngineDelivery.InProcess);
    public static ToolEngine Library(string name, string license) => new(name, license, EngineDelivery.InProcess);
    public static ToolEngine Process(string name, string license) => new(name, license, EngineDelivery.OutOfProcess);
    public static ToolEngine Windows(string name) => new(name, "Windows", EngineDelivery.System);
    public static ToolEngine Installed(string name, string license) => new(name, license, EngineDelivery.Installed);
}

/// <summary>What a person is told before anything is downloaded. No engine installs itself on a click.</summary>
public sealed record InstallOffer(string EngineName, string Source, string Size, string Command);
