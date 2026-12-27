using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NetForge.Server.Platform.Filters;
using Shouldly;
using ValidationException = NetForge.Server.Platform.Errors.ValidationException;

namespace NetForge.Tests.Unit.Platform;

/// <summary>A refused field goes by the name the client sent it under, or no form finds the message for it.</summary>
public class ValidationFilterTests
{
    [Fact]
    public async Task Fields_are_named_as_in_the_json_at_every_level()
    {
        var refused = await Should.ThrowAsync<ValidationException>(() => InvokeAsync(
            new Order("", new Address(""), [new Line("A", 1), new Line("", 0)])));

        refused.Errors!.Keys.ShouldBe(
            ["displayName", "shipTo.postCode", "lines[1].sku", "lines[1].quantity"], ignoreOrder: true);
    }

    [Fact]
    public async Task Messages_about_one_field_stay_together_and_one_about_no_field_has_no_name()
    {
        var refused = await Should.ThrowAsync<ValidationException>(() => InvokeAsync(
            new Order("an order with too long a name", new Address("1"), [])));

        refused.Errors!["displayName"].Length.ShouldBe(2);
        refused.Errors![""].ShouldBe(["An order needs a line."]);
    }

    private static async Task InvokeAsync(Order order)
    {
        var services = new ServiceCollection().AddSingleton<IValidator<Order>, OrderValidator>().BuildServiceProvider();
        await new ValidationFilter(services).InvokeAsync(
            new DefaultEndpointFilterInvocationContext(new DefaultHttpContext(), order), _ => ValueTask.FromResult<object?>(null));
    }

    private sealed record Order(string DisplayName, Address ShipTo, IReadOnlyList<Line> Lines);

    private sealed record Address(string PostCode);

    private sealed record Line(string SKU, int Quantity);

    private sealed class OrderValidator : AbstractValidator<Order>
    {
        public OrderValidator()
        {
            RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(10).Must(name => !name.Contains("too long"));
            RuleFor(x => x.ShipTo.PostCode).NotEmpty();
            RuleForEach(x => x.Lines).ChildRules(line =>
            {
                line.RuleFor(l => l.SKU).NotEmpty();
                line.RuleFor(l => l.Quantity).GreaterThan(0);
            });
            RuleFor(x => x).Must(x => x.Lines.Count > 0).WithMessage("An order needs a line.");
        }
    }
}
