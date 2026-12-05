using Elmahata.Domain.Catalog;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class AttributesKeyTests
{
    [Fact]
    public void Key_does_not_depend_on_the_order_of_the_values()
    {
        AttributesKey.Build([(2, 9), (1, 5)]).ShouldBe("1=5;2=9");
        AttributesKey.Build([(1, 5), (2, 9)]).ShouldBe("1=5;2=9");
    }

    [Fact]
    public void No_values_give_an_empty_key()
    {
        AttributesKey.Build([]).ShouldBeEmpty();
    }

    [Fact]
    public void Attribute_with_two_values_is_rejected()
    {
        Should.Throw<ArgumentException>(() => AttributesKey.Build([(1, 5), (1, 6)]));
    }
}
