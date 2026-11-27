using HotChocolate.Types;
using SnackRack.Pages.Features.Customers;

namespace SnackRack.GraphQL;

/// <summary>
/// GraphQL schema shape for Customer. Hides fields that enable fishing
/// across the Identity boundary (UserId) or create circular traversals (Orders).
/// </summary>
public class CustomerType : ObjectType<Customer>
{
    protected override void Configure(IObjectTypeDescriptor<Customer> descriptor)
    {
        descriptor.Ignore(c => c.UserId);
        descriptor.Ignore(c => c.Orders);
        descriptor.Ignore(c => c.CustomerTypeId);
    }
}
