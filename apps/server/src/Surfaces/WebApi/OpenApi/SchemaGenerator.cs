using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Fonoteca.WebApi.OpenApi;

/// <summary>
/// JSON Schema for the types the routes take and give, as System.Text.Json writes them: camel-case
/// names, an enum as its name only where it carries <see cref="JsonStringEnumConverter"/>. A class
/// or record becomes a component, so a type that holds itself ends.
/// </summary>
internal sealed class SchemaGenerator
{
    private readonly Dictionary<Type, string> _names = [];
    private readonly NullabilityInfoContext _nullability = new();

    public JsonObject Components { get; } = [];

    public JsonNode For(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return OrNull(For(underlying));
        }

        if (Scalar(type) is { } scalar)
        {
            return scalar;
        }

        if (type.IsEnum)
        {
            return Enumeration(type);
        }

        if (type.GetInterfaces().Append(type).FirstOrDefault(IsDictionary) is { } dictionary)
        {
            return new JsonObject { ["type"] = "object", ["additionalProperties"] = For(dictionary.GetGenericArguments()[1]) };
        }

        if (ElementOf(type) is { } element)
        {
            return new JsonObject { ["type"] = "array", ["items"] = For(element) };
        }

        return type == typeof(object) || type == typeof(JsonElement) ? new JsonObject() : Reference(type);
    }

    private static JsonObject? Scalar(Type type) =>
        type switch
        {
            _ when type == typeof(string) => Typed("string"),
            _ when type == typeof(bool) => Typed("boolean"),
            _ when type == typeof(int) || type == typeof(short) || type == typeof(byte) => Typed("integer", "int32"),
            _ when type == typeof(long) => Typed("integer", "int64"),
            _ when type == typeof(float) || type == typeof(double) || type == typeof(decimal) => Typed("number"),
            _ when type == typeof(Guid) => Typed("string", "uuid"),
            _ when type == typeof(DateTimeOffset) || type == typeof(DateTime) => Typed("string", "date-time"),
            _ when type == typeof(DateOnly) => Typed("string", "date"),
            _ when type == typeof(TimeSpan) => Typed("string", "duration"),
            _ when type == typeof(byte[]) => Typed("string", "byte"),
            _ => null,
        };

    private static JsonObject Typed(string type, string? format = null)
    {
        var node = new JsonObject { ["type"] = type };
        if (format is not null)
        {
            node["format"] = format;
        }

        return node;
    }

    private static JsonObject Enumeration(Type type) =>
        type.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType == typeof(JsonStringEnumConverter)
            ? new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. Enum.GetNames(type).Select(name => (JsonNode)JsonValue.Create(name)!)]) }
            : Typed("integer", "int32");

    private static bool IsDictionary(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() is var definition
        && (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>) || definition == typeof(Dictionary<,>));

    private static Type? ElementOf(Type type)
    {
        if (type.IsArray)
        {
            return type.GetElementType();
        }

        return type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type)
            ? type.GetInterfaces().Append(type).FirstOrDefault(each => each.IsGenericType && each.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0]
            : null;
    }

    private JsonObject Reference(Type type)
    {
        if (!_names.TryGetValue(type, out var name))
        {
            name = NameOf(type);
            _names[type] = name;
            Components[name] = Describe(type);
        }

        return new JsonObject { ["$ref"] = $"#/components/schemas/{name}" };
    }

    private string NameOf(Type type)
    {
        var name = type.Name.Split('`')[0];
        name = type.IsGenericType ? string.Concat(type.GetGenericArguments().Select(argument => argument.Name)) + name : name;
        name = type.DeclaringType is { } outer ? outer.Name + name : name;
        while (_names.ContainsValue(name))
        {
            name += "_";
        }

        return name;
    }

    private JsonObject Describe(Type type)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<JsonIgnoreAttribute>() is not null)
            {
                continue;
            }

            var name = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            var isNullable = Nullable.GetUnderlyingType(property.PropertyType) is not null
                || (!property.PropertyType.IsValueType && _nullability.Create(property).ReadState == NullabilityState.Nullable);
            var schema = For(property.PropertyType);
            properties[name] = isNullable ? OrNull(schema) : schema;
            if (!isNullable)
            {
                required.Add(name);
            }
        }

        var described = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0)
        {
            described["required"] = required;
        }

        return described;
    }

    private static JsonObject OrNull(JsonNode schema)
    {
        if (schema is JsonObject typed && typed["type"] is JsonValue kind && kind.TryGetValue<string>(out var name))
        {
            typed["type"] = new JsonArray(name, "null");
            return typed;
        }

        return new JsonObject { ["oneOf"] = new JsonArray(schema, new JsonObject { ["type"] = "null" }) };
    }
}
