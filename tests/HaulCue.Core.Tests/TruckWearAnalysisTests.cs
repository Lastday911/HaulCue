namespace HaulCue.Core.Tests;

public sealed class TruckWearAnalysisTests
{
    [Theory]
    [InlineData(TruckWearComponent.Engine, .6, .2, .3, .4, .5)]
    [InlineData(TruckWearComponent.Transmission, .1, .6, .3, .4, .5)]
    [InlineData(TruckWearComponent.Cabin, .1, .2, .6, .4, .5)]
    [InlineData(TruckWearComponent.Chassis, .1, .2, .3, .6, .5)]
    [InlineData(TruckWearComponent.Wheels, .1, .2, .3, .4, .6)]
    public void Highest_reading_keeps_the_actual_component_and_raw_ratio(
        TruckWearComponent component, double engine, double transmission, double cabin, double chassis, double wheels)
    {
        Assert.Equal(new TruckWearReading(component, .6),
            TruckWearAnalysis.GetHighest(new(engine, transmission, cabin, chassis, wheels)));
    }

    [Fact]
    public void Ties_use_engine_transmission_cabin_chassis_wheels_order_before_rounding()
    {
        Assert.Equal(new TruckWearReading(TruckWearComponent.Engine, .5), TruckWearAnalysis.GetHighest(new(.5, .5, .5, .5, .5)));
        Assert.Equal(new TruckWearReading(TruckWearComponent.Transmission, .5), TruckWearAnalysis.GetHighest(new(null, .5, .5, .5, .5)));
        Assert.Equal(new TruckWearReading(TruckWearComponent.Cabin, .5), TruckWearAnalysis.GetHighest(new(null, null, .5, .5, .5)));
        Assert.Equal(new TruckWearReading(TruckWearComponent.Chassis, .5), TruckWearAnalysis.GetHighest(new(null, null, null, .5, .5)));
        Assert.Equal(new TruckWearReading(TruckWearComponent.Transmission, .504), TruckWearAnalysis.GetHighest(new(.501, .504)));
    }

    [Fact]
    public void Unknown_and_invalid_components_do_not_hide_a_valid_reading()
    {
        Assert.Null(TruckWearAnalysis.GetHighest(null));
        Assert.Null(TruckWearAnalysis.GetHighest(new(double.NaN, double.PositiveInfinity, -1, 2, null)));
        Assert.Equal(new TruckWearReading(TruckWearComponent.Wheels, 0),
            TruckWearAnalysis.GetHighest(new(double.NaN, double.PositiveInfinity, -1, 2, 0)));
    }
}
