namespace AngleSharp.Svg.Dom
{
    using AngleSharp.Dom;
    using System;

    /// <summary>
    /// Represents the circle element of the SVG DOM.
    /// </summary>
    sealed class SvgCircleElement : SvgElement, ISvgCircleElement
    {
        public SvgCircleElement(Document owner, String? prefix = null, String? localName = null)
            : base(owner, localName ?? TagNames.Circle, prefix)
        {
        }
    }
}
