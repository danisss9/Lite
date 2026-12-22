namespace Lite.Network;

/// <summary>A document navigation, including the request data needed by form submissions.</summary>
/// <remarks>
/// <para>
/// <see cref="BodyBytes"/> carries a pre-encoded request body: the form writers produce the
/// selected submission encoding's bytes (REC §4.10.22.5 selection, §4.10.22.6/§4.10.22.7
/// serialisation) and the parser sends those bytes verbatim. <see cref="Body"/> is the string
/// case, which the sender UTF-8-encodes — correct only when the submission encoding is UTF-8.
/// When both are set, the bytes win.
/// </para>
/// <para>
/// Custody note (S1 batch 12, `docs/html5-phase/rulings-batch-12.md` §4): this file sits in
/// S6's <c>Lite/Network/**</c>, but the eight-agent plan's first-batch table assigns S1 the
/// navigation-byte-body capability ("<c>NavigationRequest</c> bytes in <c>Parser.cs</c>"), which
/// presupposes a bytes slot no agent had added. The slot is additive (default <c>null</c>) so
/// every existing caller is source- and behavior-identical; flagged for S6 review at integration
/// (merge order is S1-first, so S6 rebases onto this, not vice versa).
/// </para>
/// </remarks>
internal readonly record struct NavigationRequest(
    string Url, string Method = "GET", string? Body = null, string? ContentType = null,
    byte[]? BodyBytes = null);
