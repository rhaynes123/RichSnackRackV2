using HotChocolate.Types;
using SnackRack.Pages.Features.Products;

namespace SnackRack.GraphQL;

/// <summary>
/// GraphQL schema shape for Product. Hides internal fields:
///   - DescriptionEmbedding: internal AI vector, not for API clients.
///   - Orders: not a sensible traversal from a product.
/// </summary>
public class ProductType : ObjectType<Product>
{
    protected override void Configure(IObjectTypeDescriptor<Product> descriptor)
    {
        descriptor.Ignore(p => p.DescriptionEmbedding);
        descriptor.Ignore(p => p.Orders);
    }
}
