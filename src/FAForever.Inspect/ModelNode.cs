using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using FAForever.FileFormats.Lua;

namespace FAForever.Inspect
{
    /// <summary>
    /// A part of a model that is read only when it is asked for, such as the body of a replay, which
    /// takes far longer to read than its header.
    /// </summary>
    internal sealed class DeferredValue(Func<object?> load)
    {
        private readonly Lazy<object?> _value = new Lazy<object?>(load);

        public bool IsLoaded => _value.IsValueCreated;

        public object? Value => _value.Value;
    }

    /// <summary>
    /// How the inspector sees a value of a model: one of a few shapes, whatever its C# type. Records and
    /// other objects are mappings of their public properties, Lua tables mappings of their keys,
    /// collections sequences, and numbers, text, vectors and the like scalars.
    /// </summary>
    internal abstract record ModelNode
    {
        /// <summary>
        /// A value shown on one line. <see cref="JsonValue"/> is what the JSON output writes: null, a
        /// string, a boolean, a number, or an array of numbers (a vector) or of such arrays (a matrix).
        /// </summary>
        public sealed record Scalar(string Text, object? JsonValue) : ModelNode;

        /// <summary>
        /// Raw bytes, such as a DDS texture or a mask, shown as their length and first bytes.
        /// </summary>
        public sealed record Bytes(byte[] Data) : ModelNode;

        /// <summary>
        /// A part not read yet; navigating into it reads it.
        /// </summary>
        public sealed record Deferred(DeferredValue Value) : ModelNode;

        /// <summary>
        /// Named entries: the properties of an object or the keys of a table. <see cref="TypeName"/> is
        /// the name of the object's type when it is one of several kinds (an input of a replay), else null.
        /// </summary>
        public sealed record Mapping(IReadOnlyList<KeyValuePair<string, object?>> Entries, string? TypeName) : ModelNode;

        /// <summary>
        /// The elements of a list or array. <see cref="ElementTypeName"/> names their type, such as
        /// <c>ushort</c>; <see cref="IsNumeric"/> says they are all numbers, which a long sequence is
        /// summarised by (count, minimum, maximum).
        /// </summary>
        public sealed record Sequence(IList Items, string ElementTypeName, bool IsNumeric) : ModelNode;

        private static readonly Dictionary<Type, PropertyInfo[]> PropertiesByType = new Dictionary<Type, PropertyInfo[]>();

        /// <summary>
        /// Sees a value as a node. Deferred values that are loaded already are seen as their value.
        /// </summary>
        public static ModelNode Of(object? value)
        {
            switch (value)
            {
                case null:
                    return new Scalar("null", null);
                case DeferredValue deferred:
                    return deferred.IsLoaded ? Of(deferred.Value) : new Deferred(deferred);
                case string text:
                    return new Scalar(JsonSerializer.Serialize(text, InspectorJson.Options), text);
                case char character:
                    return Of(character.ToString());
                case bool boolean:
                    return new Scalar(boolean ? "true" : "false", boolean);
                case Enum enumValue:
                    return new Scalar(enumValue.ToString(), enumValue.ToString());
                case float or double or decimal or byte or sbyte or short or ushort or int or uint or long or ulong:
                    return new Scalar(FormatNumber(value), value);
                case Vector2 v:
                    return Vector([v.X, v.Y]);
                case Vector3 v:
                    return Vector([v.X, v.Y, v.Z]);
                case Vector4 v:
                    return Vector([v.X, v.Y, v.Z, v.W]);
                case Quaternion q:
                    return Vector([q.X, q.Y, q.Z, q.W]);
                case Matrix4x4 m:
                    return Matrix(m);
                case Exception exception:
                    return Of($"{exception.GetType().Name}: {exception.Message}");
                case DateTime or DateTimeOffset or TimeSpan or Guid:
                    return Of(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
                case LuaData.Nil:
                    return new Scalar("nil", null);
                case LuaData.Bool luaBool:
                    return Of(luaBool.Value);
                case LuaData.Number luaNumber:
                    return Of(luaNumber.Value);
                case LuaData.String luaString:
                    return Of(luaString.Value);
                case LuaData.Table table:
                    return new Mapping(table.Value.Select(entry => new KeyValuePair<string, object?>(entry.Key, entry.Value)).ToList(), null);
                case byte[] bytes:
                    return new Bytes(bytes);
                case IDictionary dictionary:
                    return new Mapping(DictionaryEntries(dictionary), null);
                case IEnumerable enumerable:
                    return SequenceOf(enumerable);
                case not null when IsMemory(value.GetType()):
                    // ReadOnlyMemory<T> (the entity ids of a command) is no collection; its elements are.
                    return Of(value.GetType().GetMethod("ToArray", Type.EmptyTypes)!.Invoke(value, null));
                default:
                    return MappingOf(value);
            }
        }

        /// <summary>
        /// The name a property is shown and selected by: camel case, as in JSON.
        /// </summary>
        public static string FieldName(string propertyName) => JsonNamingPolicy.CamelCase.ConvertName(propertyName);

        /// <summary>
        /// The text of a scalar without the quotes of a string, for comparing with a filter's value.
        /// </summary>
        public static string PlainText(Scalar scalar) => scalar.JsonValue as string ?? scalar.Text;

        public static string FormatNumber(object number) => number switch
        {
            float f => f.ToString(CultureInfo.InvariantCulture),
            double d => d.ToString(CultureInfo.InvariantCulture),
            _ => Convert.ToString(number, CultureInfo.InvariantCulture) ?? "",
        };

        private static Scalar Vector(float[] components) =>
            new Scalar("[" + string.Join(", ", components.Select(c => FormatNumber(c))) + "]", components);

        private static Scalar Matrix(Matrix4x4 m)
        {
            float[][] rows =
            [
                [m.M11, m.M12, m.M13, m.M14],
                [m.M21, m.M22, m.M23, m.M24],
                [m.M31, m.M32, m.M33, m.M34],
                [m.M41, m.M42, m.M43, m.M44],
            ];
            string text = "[" + string.Join(", ", rows.Select(row => "[" + string.Join(", ", row.Select(c => FormatNumber(c))) + "]")) + "]";
            return new Scalar(text, rows);
        }

        private static List<KeyValuePair<string, object?>> DictionaryEntries(IDictionary dictionary)
        {
            List<KeyValuePair<string, object?>> entries = new List<KeyValuePair<string, object?>>();
            IDictionaryEnumerator enumerator = dictionary.GetEnumerator();
            while (enumerator.MoveNext())
            {
                string key = Convert.ToString(enumerator.Key, CultureInfo.InvariantCulture) ?? "";
                entries.Add(new KeyValuePair<string, object?>(key, enumerator.Value));
            }
            return entries;
        }

        private static bool IsMemory(Type type) =>
            type.IsGenericType
            && (type.GetGenericTypeDefinition() == typeof(ReadOnlyMemory<>) || type.GetGenericTypeDefinition() == typeof(Memory<>));

        private static Sequence SequenceOf(IEnumerable enumerable)
        {
            IList items = enumerable as IList ?? enumerable.Cast<object?>().ToList();
            Type? elementType = ElementType(enumerable.GetType());
            bool isNumeric = elementType is not null && IsNumericType(elementType);
            return new Sequence(items, elementType is null ? "object" : FriendlyTypeName(elementType), isNumeric);
        }

        private static Type? ElementType(Type collectionType)
        {
            if (collectionType.IsArray)
            {
                return collectionType.GetElementType();
            }
            return collectionType.GetInterfaces()
                .Append(collectionType)
                .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(type => type.GetGenericArguments()[0])
                .FirstOrDefault();
        }

        private static bool IsNumericType(Type type) =>
            type == typeof(float) || type == typeof(double) || type == typeof(decimal)
            || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

        private static Mapping MappingOf(object value)
        {
            Type type = value.GetType();
            List<KeyValuePair<string, object?>> entries = new List<KeyValuePair<string, object?>>();
            foreach (PropertyInfo property in Properties(type))
            {
                object? propertyValue;
                try
                {
                    propertyValue = property.GetValue(value);
                }
                catch (TargetInvocationException failure)
                {
                    propertyValue = failure.InnerException ?? failure;
                }
                entries.Add(new KeyValuePair<string, object?>(FieldName(property.Name), propertyValue));
            }

            // The libraries write a value of several kinds as a record with its kinds nested in it
            // (ReplayInput.IssueCommand, CommandTarget.Position); the kind is the nested type's name.
            bool isOneOfSeveralKinds = type.DeclaringType is Type outer && outer.IsAssignableFrom(type);
            return new Mapping(entries, isOneOfSeveralKinds ? type.Name : null);
        }

        /// <summary>
        /// The public instance properties of a type, those of its base types first, in declaration order:
        /// a replay input shows its tick and source before its own fields.
        /// </summary>
        private static PropertyInfo[] Properties(Type type)
        {
            if (PropertiesByType.TryGetValue(type, out PropertyInfo[]? cached))
            {
                return cached;
            }

            List<Type> chain = new List<Type>();
            for (Type? current = type; current is not null && current != typeof(object); current = current.BaseType)
            {
                chain.Insert(0, current);
            }

            List<PropertyInfo> properties = new List<PropertyInfo>();
            HashSet<string> names = new HashSet<string>();
            foreach (Type declaring in chain)
            {
                foreach (PropertyInfo property in declaring.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    // A span cannot be boxed, so a property of a ref struct type cannot be read by reflection.
                    if (property.GetIndexParameters().Length == 0
                        && property.CanRead
                        && !property.PropertyType.IsByRefLike
                        && names.Add(property.Name))
                    {
                        properties.Add(property);
                    }
                }
            }

            PropertyInfo[] result = properties.ToArray();
            PropertiesByType[type] = result;
            return result;
        }

        private static string FriendlyTypeName(Type type) => type switch
        {
            _ when type == typeof(byte) => "byte",
            _ when type == typeof(sbyte) => "sbyte",
            _ when type == typeof(short) => "short",
            _ when type == typeof(ushort) => "ushort",
            _ when type == typeof(int) => "int",
            _ when type == typeof(uint) => "uint",
            _ when type == typeof(long) => "long",
            _ when type == typeof(ulong) => "ulong",
            _ when type == typeof(float) => "float",
            _ when type == typeof(double) => "double",
            _ when type == typeof(string) => "string",
            _ when type == typeof(byte[]) => "byte[]",
            _ => type.Name,
        };
    }
}
