using System.Text.Json.Serialization;

[JsonSerializable(typeof(string[][]), TypeInfoPropertyName = "StringArrayArray")]
internal partial class PreviewJson : JsonSerializerContext;
