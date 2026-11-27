namespace SnackRack.GraphQL;

/// <summary>
/// Root GraphQL Query type. Resolvers are added as methods here or via
/// [QueryType] extension classes. Keep this class thin — it should only
/// delegate to existing commands/queries under SnackRack.Pages.Features.*.
/// </summary>
public class Query
{
    public string Hello() => "Hello from SnackRack GraphQL.";
}
