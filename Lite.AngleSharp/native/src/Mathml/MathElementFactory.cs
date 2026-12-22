namespace AngleSharp.Mathml
{
    using AngleSharp.Dom;
    using AngleSharp.Mathml.Dom;
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Provides string to MathElement instance creation mappings.
    /// </summary>
    sealed class MathElementFactory : IElementFactory<Document, MathElement>
    {
        private delegate MathElement Creator(Document owner, String? prefix, String localName);

        private readonly Dictionary<String, Creator> creators = new(StringComparer.OrdinalIgnoreCase)
        {
            { TagNames.Mn, (document, prefix, name) => new MathNumberElement(document, prefix, name) },
            { TagNames.Mo, (document, prefix, name) => new MathOperatorElement(document, prefix, name) },
            { TagNames.Mi, (document, prefix, name) => new MathIdentifierElement(document, prefix, name) },
            { TagNames.Ms, (document, prefix, name) => new MathStringElement(document, prefix, name) },
            { TagNames.Mtext, (document, prefix, name) => new MathTextElement(document, prefix, name) },
            { TagNames.AnnotationXml, (document, prefix, name) => new MathAnnotationXmlElement(document, prefix, name) },
        };

        internal static readonly MathElementFactory Instance = new();

        /// <summary>
        /// Returns a specialized MathMLElement instance for the given tag.
        /// </summary>
        /// <param name="document">The document that owns the element.</param>
        /// <param name="localName">The given tag name.</param>
        /// <param name="prefix">The prefix of the element, if any.</param>
        /// <param name="flags">The optional flags, if any.</param>
        /// <returns>The specialized MathMLElement instance.</returns>
        public MathElement Create(Document document, String localName, String? prefix = null, NodeFlags flags = NodeFlags.None)
        {
            if (creators.TryGetValue(localName, out var creator))
            {
                // Patch 022: pass the caller's spelling through — the dictionary match is
                // case-insensitive but the element's localName must stay verbatim (DOM4: the
                // lowercasing/uppercasing rules are HTML-namespace-only).
                return creator.Invoke(document, prefix, localName);
            }

            return new MathElement(document, localName, prefix, flags);

        }
    }
}
