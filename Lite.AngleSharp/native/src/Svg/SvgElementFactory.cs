namespace AngleSharp.Svg
{
    using AngleSharp.Dom;
    using AngleSharp.Svg.Dom;
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Provides string to SVGElement instance creation mappings.
    /// </summary>
    sealed class SvgElementFactory : IElementFactory<Document, SvgElement>
    {
        private delegate SvgElement Creator(Document owner, String? prefix, String localName);

        private readonly Dictionary<String, Creator> creators = new(StringComparer.OrdinalIgnoreCase)
        {
            { TagNames.Svg, (document, prefix, name) => new SvgSvgElement(document, prefix, name) },
            { TagNames.Circle, (document, prefix, name) => new SvgCircleElement(document, prefix, name) },
            { TagNames.Desc, (document, prefix, name) => new SvgDescElement(document, prefix, name) },
            { TagNames.ForeignObject, (document, prefix, name) => new SvgForeignObjectElement(document, prefix, name) },
            { TagNames.Title, (document, prefix, name) => new SvgTitleElement(document, prefix, name) },
            { TagNames.Style, (document, prefix, name) => new SvgStyleElement(document, prefix, name) },
        };

        internal static readonly SvgElementFactory Instance = new();

        /// <summary>
        /// Returns a specialized SVGElement instance for the given tag name.
        /// </summary>
        /// <param name="document">The document that owns the element.</param>
        /// <param name="localName">The given tag name.</param>
        /// <param name="prefix">The prefix of the element, if any.</param>
        /// <param name="flags">The optional flags, if any.</param>
        /// <returns>The specialized SVGElement instance.</returns>
        public SvgElement Create(Document document, String localName, String? prefix = null, NodeFlags flags = NodeFlags.None)
        {
            if (creators.TryGetValue(localName, out var creator))
            {
                // Patch 022: pass the caller's spelling through — the dictionary match is
                // case-insensitive but the element's localName must stay verbatim (DOM4: the
                // lowercasing/uppercasing rules are HTML-namespace-only).
                return creator.Invoke(document, prefix, localName);
            }

            return new SvgElement(document, localName, prefix, flags);
        }
    }
}
