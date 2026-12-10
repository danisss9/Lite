#nullable disable
namespace AngleSharp.Css.Values
{
    using AngleSharp.Css.Dom;
    using System;

    internal static class CssCalcHelpers
    {
        internal static ICssValue CreateMetric(ICssMetricValue template, Double result) => template switch
        {
            CssLengthValue => new CssLengthValue(result),
            CssPercentageValue => new CssPercentageValue(result),
            CssAngleValue => new CssAngleValue(result),
            CssTimeValue => new CssTimeValue(result),
            CssFrequencyValue => new CssFrequencyValue(result),
            CssResolutionValue => new CssResolutionValue(result),
            CssIntegerValue => new CssIntegerValue(result),
            CssNumberValue => new CssNumberValue(result),
            _ => null,
        };
    }
}
