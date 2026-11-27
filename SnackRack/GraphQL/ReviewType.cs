using HotChocolate.Types;
using SnackRack.Pages.Features.Products;

namespace SnackRack.GraphQL;

/// <summary>
/// GraphQL schema shape for Review. Hides the full Identity User (password hash
/// etc.) and surfaces a single safe `authorDisplayName` field computed from
/// UserName / Email.
/// </summary>
public class ReviewType : ObjectType<Review>
{
    protected override void Configure(IObjectTypeDescriptor<Review> descriptor)
    {
        descriptor.Ignore(r => r.User);

        descriptor.Field("authorDisplayName")
            .Type<StringType>()
            .Resolve(ctx =>
            {
                var r = ctx.Parent<Review>();
                return r.User?.UserName ?? r.User?.Email ?? "anonymous";
            });
    }
}
