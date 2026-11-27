using System.Security.Claims;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Types;
using SnackRack.Data;
using SnackRack.Pages.Features.Orders;

namespace SnackRack.GraphQL;

/// <summary>
/// GraphQL mutation surface. Resolvers delegate to the existing
/// Add/Submit/Cancel command classes and map the command's enum outcome
/// to a GraphQL union-typed payload so clients can pattern-match on
/// success vs. the known failure reasons without fishing in `errors[]`.
/// </summary>
public class Mutation
{
    [Authorize]
    public async Task<AddItemToOrderPayload> AddItemToOrderAsync(
        AddItemToOrderInput input,
        [Service] AddItemToOrderCommand command,
        CancellationToken ct)
    {
        var orderId = input.OrderId ?? Guid.CreateVersion7();
        var items = await command.ExecuteAsync(orderId, input.ProductId, customer: null);
        return new AddItemToOrderPayload(orderId, items);
    }

    [Authorize]
    public async Task<ISubmitOrderPayload> SubmitOrderAsync(
        SubmitOrderInput input,
        ClaimsPrincipal user,
        [Service] SubmitOrderCommand command)
    {
        var result = await command.ExecuteAsync(input.OrderId, user);
        return result.Outcome switch
        {
            SubmitOutcome.Succeeded => new OrderSubmitted(result.OrderId!.Value),
            SubmitOutcome.NeedsCustomerInfo => new NeedsCustomerInfo(result.OrderId!.Value),
            SubmitOutcome.NotFound => new OrderNotFound(),
            SubmitOutcome.InvalidStatus => new InvalidOrderStatus(),
            SubmitOutcome.Failed => new OrderSubmitFailed(result.Error ?? "unknown"),
            _ => throw new InvalidOperationException($"Unhandled SubmitOutcome: {result.Outcome}")
        };
    }

    [Authorize]
    public async Task<ICancelOrderPayload> CancelOrderAsync(
        CancelOrderInput input,
        [Service] CancelOrderCommand command)
    {
        var result = await command.ExecuteAsync(input.OrderId);
        return result.Outcome switch
        {
            CancelOutcome.Succeeded => new OrderCancelled(result.OrderId!.Value),
            CancelOutcome.NotFound => new OrderNotFound(),
            CancelOutcome.InvalidStatus => new InvalidOrderStatus(),
            CancelOutcome.Failed => new OrderCancelFailed(result.Error ?? "unknown"),
            _ => throw new InvalidOperationException($"Unhandled CancelOutcome: {result.Outcome}")
        };
    }
}

public record AddItemToOrderInput(Guid? OrderId, Guid ProductId);
public record AddItemToOrderPayload(Guid OrderId, IReadOnlyList<OrderItem> Items);

public record SubmitOrderInput(Guid OrderId);
public record CancelOrderInput(Guid OrderId);

[UnionType("SubmitOrderPayload")]
public interface ISubmitOrderPayload { }

[UnionType("CancelOrderPayload")]
public interface ICancelOrderPayload { }

public record OrderSubmitted(Guid OrderId) : ISubmitOrderPayload;
public record OrderCancelled(Guid OrderId) : ICancelOrderPayload;
public record NeedsCustomerInfo(Guid OrderId) : ISubmitOrderPayload;
public record OrderNotFound(string Message = "Order not found.") : ISubmitOrderPayload, ICancelOrderPayload;
public record InvalidOrderStatus(string Message = "Order is not in a state that allows this action.") : ISubmitOrderPayload, ICancelOrderPayload;
public record OrderSubmitFailed(string Reason) : ISubmitOrderPayload;
public record OrderCancelFailed(string Reason) : ICancelOrderPayload;
