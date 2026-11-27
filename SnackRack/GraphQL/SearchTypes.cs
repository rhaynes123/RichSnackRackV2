using HotChocolate.Types;
using SnackRack.Pages.Features.Products;

namespace SnackRack.GraphQL;

[UnionType("SemanticSearchPayload")]
public interface ISemanticSearchPayload { }

public record ProductsFound(IReadOnlyList<Product> Products) : ISemanticSearchPayload;

public record SemanticUnavailable(string Reason) : ISemanticSearchPayload;
