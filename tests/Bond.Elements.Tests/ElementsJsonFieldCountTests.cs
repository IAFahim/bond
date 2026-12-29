using System;
using System.Globalization;
using Xunit;

namespace Bond.Elements.Tests
{
    public sealed class ElementsJsonFieldCountTests
    {
        static string Field(string count) =>
            "{\"grid\":{\"power\":6,\"x\":0,\"z\":0,\"size\":32}," +
            "\"fields\":[{\"name\":\"tile\",\"group\":\"floor\",\"material\":\"grass\"," +
            "\"from\":[10.5,-2.25],\"count\":" + count +
            ",\"step\":0.5,\"y\":0.25,\"half\":[0.25,0.05,0.25]}]}";

        [Theory]
        [InlineData("[1.5,2]")]
        [InlineData("[2,1.5]")]
        [InlineData("[-1,2]")]
        [InlineData("[2,-1]")]
        [InlineData("[2147483648,0]")]
        [InlineData("[-2147483649,0]")]
        [InlineData("[1e309,0]")]
        public void InvalidRectangleCountsAreRejectedBeforeExpansion(string count)
        {
            var error = Assert.Throws<FormatException>(() => ElementsJson.Scene(Field(count)));
            Assert.Contains("count", error.Message);
        }

        [Theory]
        [InlineData("[0,2]")]
        [InlineData("[2,0]")]
        [InlineData("[0,0]")]
        public void ZeroRectangleCountRemainsAnEmptyField(string count)
        {
            Assert.Empty(ElementsJson.Scene(Field(count)).Things);
        }

        [Theory]
        [InlineData("[2,3]")]
        [InlineData("[2.0,3e0]")]
        public void ValidCountsExpandInStableRowOrder(string count)
        {
            var things = ElementsJson.Scene(Field(count)).Things;
            Assert.Equal(6, things.Count);
            for (int z = 0; z < 3; z++)
                for (int x = 0; x < 2; x++)
                {
                    var thing = things[z * 2 + x];
                    Assert.Equal("tile." + x.ToString(CultureInfo.InvariantCulture) + "." + z.ToString(CultureInfo.InvariantCulture), thing.Name);
                    Assert.Equal("floor", thing.Group);
                    Assert.Equal("grass", thing.Material);
                    Assert.Equal(10.5f + 0.5f * x, thing.Position.x);
                    Assert.Equal(0.25f, thing.Position.y);
                    Assert.Equal(-2.25f + 0.5f * z, thing.Position.z);
                }
        }
    }
}
