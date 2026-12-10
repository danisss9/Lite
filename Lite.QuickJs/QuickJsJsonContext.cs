using System.Text.Json.Serialization;

namespace Lite.QuickJs;

[JsonSerializable(typeof(string))]
internal sealed partial class QuickJsJsonContext : JsonSerializerContext;
