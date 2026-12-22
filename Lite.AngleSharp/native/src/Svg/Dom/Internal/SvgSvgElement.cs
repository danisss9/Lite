namespace AngleSharp.Svg.Dom
{
    using AngleSharp.Dom;
    using System;

    /// <summary>
    /// Represents the svg element of the SVG DOM.
    /// </summary>
    sealed class SvgSvgElement : SvgElement, ISvgSvgElement
    {
        public SvgSvgElement(Document owner, String? prefix = null, String? localName = null)
            : base(owner, localName ?? TagNames.Svg, prefix)
        {
        }
    }
}
