// A small dependency-free JSON reader/writer plus a reflection based object mapper.
//
// The document model is a plain object graph (no dictionaries, no dynamic), so the mapper works
// off public properties. Conventions:
//   * a property is written when it has a setter, or when it is a read-only IList<T> (the
//     collections of the model are created once and filled in place);
//   * read-only scalars (counts, derived names) are neither written nor read;
//   * [JsonIgnore] excludes a property completely;
//   * byte[] is written as base64, enums as their name, Guid in registry form;
//   * DrawObject subclasses carry a "type" discriminator so the abstract base can be restored.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace ScxStorage.Json
{
    /// <summary>Excludes a property from the JSON representation.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class JsonIgnoreAttribute : Attribute
    {
    }

    public enum JsonKind
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object,
    }

    /// <summary>A JSON value. Numbers keep their exact integer or floating representation.</summary>
    public sealed class JsonValue
    {
        public JsonKind Kind { get; private set; }

        /// <summary>true/false for <see cref="JsonKind.Bool"/>.</summary>
        public bool BoolValue { get; private set; }

        /// <summary>String payload for <see cref="JsonKind.String"/>.</summary>
        public string StringValue { get; private set; }

        /// <summary>Number payload: boxed long, ulong or double.</summary>
        public object NumberValue { get; private set; }

        public List<JsonValue> Items { get; private set; }

        public List<KeyValuePair<string, JsonValue>> Members { get; private set; }

        private JsonValue()
        {
        }

        public static JsonValue Null() => new JsonValue { Kind = JsonKind.Null };

        public static JsonValue Bool(bool value) => new JsonValue { Kind = JsonKind.Bool, BoolValue = value };

        public static JsonValue String(string value) =>
            new JsonValue { Kind = JsonKind.String, StringValue = value ?? string.Empty };

        public static JsonValue Number(object value) =>
            new JsonValue { Kind = JsonKind.Number, NumberValue = value };

        public static JsonValue Array() => new JsonValue { Kind = JsonKind.Array, Items = new List<JsonValue>() };

        public static JsonValue Object() => new JsonValue
        {
            Kind = JsonKind.Object,
            Members = new List<KeyValuePair<string, JsonValue>>(),
        };

        public JsonValue Add(JsonValue item)
        {
            Items.Add(item);
            return this;
        }

        public JsonValue Add(string name, JsonValue value)
        {
            Members.Add(new KeyValuePair<string, JsonValue>(name, value));
            return this;
        }

        /// <summary>Member lookup, case insensitive; null when absent.</summary>
        public JsonValue this[string name]
        {
            get
            {
                if (Members == null) return null;
                foreach (KeyValuePair<string, JsonValue> member in Members)
                    if (string.Equals(member.Key, name, StringComparison.OrdinalIgnoreCase)) return member.Value;
                return null;
            }
        }

        // ---------------------------------------------------------------- text form

        public string ToJson(bool indented = false)
        {
            var text = new StringBuilder();
            Write(text, this, indented, 0);
            return text.ToString();
        }

        private static void Write(StringBuilder text, JsonValue value, bool indented, int depth)
        {
            switch (value.Kind)
            {
                case JsonKind.Null:
                    text.Append("null");
                    break;
                case JsonKind.Bool:
                    text.Append(value.BoolValue ? "true" : "false");
                    break;
                case JsonKind.Number:
                    text.Append(FormatNumber(value.NumberValue));
                    break;
                case JsonKind.String:
                    WriteString(text, value.StringValue);
                    break;
                case JsonKind.Array:
                {
                    if (value.Items.Count == 0)
                    {
                        text.Append("[]");
                        break;
                    }
                    text.Append('[');
                    for (int i = 0; i < value.Items.Count; i++)
                    {
                        if (i > 0) text.Append(',');
                        NewLine(text, indented, depth + 1);
                        Write(text, value.Items[i], indented, depth + 1);
                    }
                    NewLine(text, indented, depth);
                    text.Append(']');
                    break;
                }
                case JsonKind.Object:
                {
                    if (value.Members.Count == 0)
                    {
                        text.Append("{}");
                        break;
                    }
                    text.Append('{');
                    for (int i = 0; i < value.Members.Count; i++)
                    {
                        if (i > 0) text.Append(',');
                        NewLine(text, indented, depth + 1);
                        WriteString(text, value.Members[i].Key);
                        text.Append(':');
                        if (indented) text.Append(' ');
                        Write(text, value.Members[i].Value, indented, depth + 1);
                    }
                    NewLine(text, indented, depth);
                    text.Append('}');
                    break;
                }
            }
        }

        private static void NewLine(StringBuilder text, bool indented, int depth)
        {
            if (!indented) return;
            text.Append('\n');
            text.Append(' ', depth * 2);
        }

        private static string FormatNumber(object number)
        {
            if (number is double d)
                return d.ToString("R", CultureInfo.InvariantCulture);
            if (number is float f)
                return f.ToString("R", CultureInfo.InvariantCulture);
            if (number is ulong u)
                return u.ToString(CultureInfo.InvariantCulture);
            return Convert.ToInt64(number, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        }

        private static void WriteString(StringBuilder text, string value)
        {
            text.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\b': text.Append("\\b"); break;
                    case '\f': text.Append("\\f"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < 0x20 || c == '\u2028' || c == '\u2029')
                            text.Append("\\u").Append(((int)c).ToString("x4"));
                        else text.Append(c);
                        break;
                }
            }
            text.Append('"');
        }

        public static JsonValue Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            int position = 0;
            JsonValue value = ParseValue(text, ref position);
            SkipWhitespace(text, ref position);
            if (position != text.Length)
                throw new FormatException("trailing characters at offset " + position);
            return value;
        }

        private static JsonValue ParseValue(string text, ref int position)
        {
            SkipWhitespace(text, ref position);
            if (position >= text.Length) throw new FormatException("unexpected end of JSON");
            char c = text[position];
            switch (c)
            {
                case '{': return ParseObject(text, ref position);
                case '[': return ParseArray(text, ref position);
                case '"': return String(ParseString(text, ref position));
                case 't':
                    Expect(text, ref position, "true");
                    return Bool(true);
                case 'f':
                    Expect(text, ref position, "false");
                    return Bool(false);
                case 'n':
                    Expect(text, ref position, "null");
                    return Null();
                default:
                    return ParseNumber(text, ref position);
            }
        }

        private static JsonValue ParseObject(string text, ref int position)
        {
            var value = Object();
            position++; // '{'
            SkipWhitespace(text, ref position);
            if (position < text.Length && text[position] == '}') { position++; return value; }
            while (true)
            {
                SkipWhitespace(text, ref position);
                string name = ParseString(text, ref position);
                SkipWhitespace(text, ref position);
                if (position >= text.Length || text[position] != ':')
                    throw new FormatException("expected ':' at offset " + position);
                position++;
                value.Add(name, ParseValue(text, ref position));
                SkipWhitespace(text, ref position);
                if (position >= text.Length) throw new FormatException("unterminated object");
                if (text[position] == ',') { position++; continue; }
                if (text[position] == '}') { position++; return value; }
                throw new FormatException("expected ',' or '}' at offset " + position);
            }
        }

        private static JsonValue ParseArray(string text, ref int position)
        {
            var value = Array();
            position++; // '['
            SkipWhitespace(text, ref position);
            if (position < text.Length && text[position] == ']') { position++; return value; }
            while (true)
            {
                value.Add(ParseValue(text, ref position));
                SkipWhitespace(text, ref position);
                if (position >= text.Length) throw new FormatException("unterminated array");
                if (text[position] == ',') { position++; continue; }
                if (text[position] == ']') { position++; return value; }
                throw new FormatException("expected ',' or ']' at offset " + position);
            }
        }

        private static string ParseString(string text, ref int position)
        {
            if (position >= text.Length || text[position] != '"')
                throw new FormatException("expected a string at offset " + position);
            position++;
            var value = new StringBuilder();
            while (true)
            {
                if (position >= text.Length) throw new FormatException("unterminated string");
                char c = text[position++];
                if (c == '"') return value.ToString();
                if (c != '\\')
                {
                    value.Append(c);
                    continue;
                }
                if (position >= text.Length) throw new FormatException("unterminated escape");
                char escape = text[position++];
                switch (escape)
                {
                    case '"': value.Append('"'); break;
                    case '\\': value.Append('\\'); break;
                    case '/': value.Append('/'); break;
                    case 'b': value.Append('\b'); break;
                    case 'f': value.Append('\f'); break;
                    case 'n': value.Append('\n'); break;
                    case 'r': value.Append('\r'); break;
                    case 't': value.Append('\t'); break;
                    case 'u':
                        if (position + 4 > text.Length) throw new FormatException("bad \\u escape");
                        value.Append((char)int.Parse(text.Substring(position, 4), NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture));
                        position += 4;
                        break;
                    default:
                        throw new FormatException("unknown escape \\" + escape);
                }
            }
        }

        private static JsonValue ParseNumber(string text, ref int position)
        {
            int start = position;
            if (position < text.Length && (text[position] == '-' || text[position] == '+')) position++;
            bool floating = false;
            while (position < text.Length)
            {
                char c = text[position];
                if (char.IsDigit(c)) { position++; continue; }
                if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { floating = true; position++; continue; }
                break;
            }
            string token = text.Substring(start, position - start);
            if (token.Length == 0) throw new FormatException("expected a number at offset " + start);

            if (!floating)
            {
                if (token[0] == '-')
                {
                    long signed;
                    if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out signed))
                        return Number(signed);
                }
                else
                {
                    ulong unsigned;
                    if (ulong.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out unsigned))
                        return Number(unsigned);
                }
            }
            return Number(double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        private static void Expect(string text, ref int position, string token)
        {
            if (position + token.Length > text.Length ||
                string.CompareOrdinal(text, position, token, 0, token.Length) != 0)
                throw new FormatException("expected '" + token + "' at offset " + position);
            position += token.Length;
        }

        private static void SkipWhitespace(string text, ref int position)
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
        }
    }

    /// <summary>Maps the document model to and from <see cref="JsonValue"/>.</summary>
    public static class JsonMapper
    {
        public static JsonValue ToJson(object value)
        {
            return Write(value);
        }

        public static T FromJson<T>(JsonValue value)
        {
            return (T)Read(value, typeof(T));
        }

        private static JsonValue Write(object value)
        {
            if (value == null) return JsonValue.Null();
            if (value is string s) return JsonValue.String(s);
            if (value is bool b) return JsonValue.Bool(b);
            if (value is byte by) return JsonValue.Number((ulong)by);
            if (value is sbyte sb) return JsonValue.Number((long)sb);
            if (value is short sh) return JsonValue.Number((long)sh);
            if (value is ushort us) return JsonValue.Number((ulong)us);
            if (value is int i) return JsonValue.Number((long)i);
            if (value is uint ui) return JsonValue.Number((ulong)ui);
            if (value is long l) return JsonValue.Number(l);
            if (value is ulong ul) return JsonValue.Number(ul);
            if (value is float f) return JsonValue.Number((double)f);
            if (value is double d) return JsonValue.Number(d);
            if (value is decimal m) return JsonValue.Number((double)m);
            if (value is Enum) return JsonValue.String(value.ToString());
            if (value is Guid guid) return JsonValue.String(guid.ToString("D"));
            if (value is byte[] bytes) return JsonValue.String(Convert.ToBase64String(bytes));
            if (value is DateTime dateTime) return JsonValue.String(dateTime.ToString("o", CultureInfo.InvariantCulture));

            if (value is IEnumerable enumerable)
            {
                JsonValue array = JsonValue.Array();
                foreach (object item in enumerable) array.Add(Write(item));
                return array;
            }

            JsonValue result = JsonValue.Object();
            Type type = value.GetType();
            if (NeedsDiscriminator(type)) result.Add("$type", JsonValue.String(type.Name));
            foreach (PropertyInfo property in Properties(type))
                result.Add(property.Name, Write(property.GetValue(value, null)));
            return result;
        }

        /// <summary>True for the abstract bases of the model, whose concrete class travels in "$type".</summary>
        private static bool NeedsDiscriminator(Type type)
        {
            return typeof(ScxStorage.Mimic.DrawObject).IsAssignableFrom(type)
                   || typeof(ScxStorage.Mimic.GdiAttribute).IsAssignableFrom(type)
                   || typeof(ScxStorage.Mimic.PickItem).IsAssignableFrom(type)
                   || typeof(ScxStorage.Storage.DocFile).IsAssignableFrom(type)
                   || typeof(ScxStorage.Docs.IDocBody).IsAssignableFrom(type)
                   || typeof(ScxStorage.Docs.LogicTextRun).IsAssignableFrom(type);
        }

        private static object Read(JsonValue value, Type type)
        {
            Type nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null)
                return value == null || value.Kind == JsonKind.Null ? null : Read(value, nullable);

            if (value == null || value.Kind == JsonKind.Null) return null;

            if (type == typeof(string)) return value.StringValue;
            if (type == typeof(byte[])) return Convert.FromBase64String(value.StringValue);
            if (type == typeof(Guid)) return new Guid(value.StringValue);
            if (type == typeof(bool)) return value.BoolValue;
            if (type.IsEnum) return Enum.Parse(type, value.Kind == JsonKind.Number
                ? Convert.ToInt64(value.NumberValue, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
                : value.StringValue, true);

            if (type == typeof(byte)) return Convert.ToByte(NumberOf(value));
            if (type == typeof(sbyte)) return Convert.ToSByte(NumberOf(value));
            if (type == typeof(short)) return Convert.ToInt16(NumberOf(value));
            if (type == typeof(ushort)) return Convert.ToUInt16(NumberOf(value));
            if (type == typeof(int)) return Convert.ToInt32(NumberOf(value));
            if (type == typeof(uint)) return Convert.ToUInt32(NumberOf(value));
            if (type == typeof(long)) return Convert.ToInt64(NumberOf(value));
            if (type == typeof(ulong)) return Convert.ToUInt64(NumberOf(value));
            if (type == typeof(float)) return Convert.ToSingle(NumberOf(value), CultureInfo.InvariantCulture);
            if (type == typeof(double)) return ToDouble(NumberOf(value));
            if (type == typeof(decimal)) return Convert.ToDecimal(NumberOf(value), CultureInfo.InvariantCulture);
            if (type == typeof(DateTime)) return DateTime.Parse(value.StringValue, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind);

            if (type.IsArray)
            {
                Type element = type.GetElementType();
                Array array = Array.CreateInstance(element, value.Items.Count);
                for (int i = 0; i < value.Items.Count; i++) array.SetValue(Read(value.Items[i], element), i);
                return array;
            }

            Type listInterface = ListInterface(type);
            if (listInterface != null)
            {
                Type element = listInterface.GetGenericArguments()[0];
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element));
                if (value.Kind == JsonKind.Array)
                    foreach (JsonValue item in value.Items) list.Add(Read(item, element));
                return list;
            }

            object instance;
            if (type.IsAbstract || type.IsInterface)
            {
                JsonValue discriminator = value["$type"];
                if (discriminator == null)
                    throw new FormatException("cannot instantiate abstract " + type.Name + " without a ''");
                Type concrete = type.Assembly.GetTypes().FirstOrDefault(t =>
                    t.Name == discriminator.StringValue && type.IsAssignableFrom(t));
                if (concrete == null)
                    throw new FormatException("unknown object type '" + discriminator.StringValue + "'");
                instance = Activator.CreateInstance(concrete);
            }
            else
            {
                instance = Activator.CreateInstance(type);
            }

            foreach (PropertyInfo property in Properties(instance.GetType()))
            {
                JsonValue member = value[property.Name];
                if (member == null) continue;
                if (property.GetSetMethod() != null)
                {
                    property.SetValue(instance, Read(member, property.PropertyType), null);
                    continue;
                }
                var target = property.GetValue(instance, null) as IList;
                if (target == null) continue;
                Type element = property.PropertyType.IsGenericType
                    ? property.PropertyType.GetGenericArguments()[0]
                    : typeof(object);
                if (member.Kind != JsonKind.Array) continue;
                target.Clear();
                foreach (JsonValue item in member.Items) target.Add(Read(item, element));
            }
            return instance;
        }

        private static object NumberOf(JsonValue value)
        {
            if (value.Kind == JsonKind.Number) return value.NumberValue;
            if (value.Kind == JsonKind.Bool) return value.BoolValue ? 1 : 0;
            return value.StringValue;
        }

        private static double ToDouble(object number)
        {
            return number is double d ? d : Convert.ToDouble(number, CultureInfo.InvariantCulture);
        }

        private static Type ListInterface(Type type)
        {
            if (!type.IsGenericType) return null;
            Type definition = type.GetGenericTypeDefinition();
            if (definition == typeof(List<>)) return type;
            if (definition == typeof(IList<>)) return type;
            return null;
        }

        private static IEnumerable<PropertyInfo> Properties(Type type)
        {
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0)
                .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() == null)
                .Where(p => p.GetSetMethod() != null ||
                            (p.GetGetMethod() != null && IsCollection(p.PropertyType)))
                .OrderBy(p => p.MetadataToken);
        }

        private static bool IsCollection(Type type)
        {
            return type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(byte[]);
        }
    }
}



