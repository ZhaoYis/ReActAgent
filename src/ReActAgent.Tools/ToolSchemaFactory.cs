using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReActAgent.Tools;

/// <summary>
/// 由参数类型生成 JSON Schema。
/// </summary>
/// <remarks>
/// 该实现面向"简单参数对象"场景：扁平的对象、标量字段与一维集合。
/// 复杂类型（嵌套泛型、字典、多态）不被支持，需要复杂结构时应手写 Schema。
/// </remarks>
public static class ToolSchemaFactory
{
    /// <summary>
    /// 属性名到 JSON 字段名的转换策略。
    /// </summary>
    /// <remarks>
    /// 必须与 <c>ToolBase</c> 反序列化参数时使用的命名策略保持一致，
    /// 否则 Schema 声明的参数名会与实际可用的字段名对不上。
    /// </remarks>
    private static readonly JsonNamingPolicy NamingPolicy = JsonNamingPolicy.CamelCase;

    /// <summary>
    /// 写入 Schema 时使用的 JSON 编码器配置。
    /// </summary>
    /// <remarks>
    /// 默认编码器会把非 ASCII 字符转义成 \uXXXX。Schema 是直接发给模型阅读的，
    /// 转义后的文本既不可读又额外消耗 token，因此关闭该转义。
    /// </remarks>
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// 由参数类型生成 JSON Schema。
    /// </summary>
    /// <typeparam name="TParameters">工具的参数类型。</typeparam>
    /// <returns>描述该参数类型的 JSON Schema。</returns>
    public static JsonElement CreateSchema<TParameters>() => CreateSchema(typeof(TParameters));

    /// <summary>
    /// 由参数类型生成 JSON Schema。
    /// </summary>
    /// <param name="type">工具的参数类型。</param>
    /// <returns>描述该参数类型的 JSON Schema。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> 为 <see langword="null"/> 时抛出。</exception>
    public static JsonElement CreateSchema(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "object");
            writer.WritePropertyName("properties");
            writer.WriteStartObject();

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                writer.WritePropertyName(NamingPolicy.ConvertName(property.Name));
                WritePropertySchema(writer, property);
            }

            writer.WriteEndObject();
            writer.WritePropertyName("required");
            writer.WriteStartArray();

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                if (IsRequired(property))
                {
                    writer.WriteStringValue(NamingPolicy.ConvertName(property.Name));
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    /// <summary>
    /// 判断参数属性是否必填。
    /// </summary>
    /// <param name="property">参数属性。</param>
    /// <returns>必填返回 <see langword="true"/>。</returns>
    /// <remarks>
    /// 判定规则：显式的 <c>[Required]</c> 特性优先；可空值类型与引用类型视为可选；
    /// 布尔值虽然是非空值类型，但 false 本身就是合理默认值，因此也视为可选。
    /// </remarks>
    private static bool IsRequired(PropertyInfo property)
    {
        if (property.GetCustomAttribute<RequiredAttribute>() is not null)
        {
            return true;
        }

        var type = property.PropertyType;

        if (Nullable.GetUnderlyingType(type) is not null)
        {
            return false;
        }

        if (!type.IsValueType)
        {
            return false;
        }

        return type != typeof(bool);
    }

    private static void WritePropertySchema(Utf8JsonWriter writer, PropertyInfo property)
    {
        writer.WriteStartObject();

        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        writer.WriteString("type", MapJsonType(type));

        var description = property.GetCustomAttribute<DescriptionAttribute>()?.Description;
        if (!string.IsNullOrWhiteSpace(description))
        {
            writer.WriteString("description", description);
        }

        if (type.IsEnum)
        {
            var values = Enum.GetNames(type);
            writer.WritePropertyName("enum");
            writer.WriteStartArray();
            foreach (var value in values)
            {
                writer.WriteStringValue(value);
            }

            writer.WriteEndArray();
        }

        // 只有"复合对象"才展开子属性；标量与集合不应携带 properties，
        // 否则会给模型发送一个空的 properties 对象，造成噪音。
        if (IsCompositeObject(type))
        {
            writer.WritePropertyName("properties");
            writer.WriteStartObject();

            foreach (var nested in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!nested.CanRead || nested.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                writer.WritePropertyName(NamingPolicy.ConvertName(nested.Name));
                WritePropertySchema(writer, nested);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// 判断类型是否为需要展开子属性的复合对象。
    /// </summary>
    /// <param name="type">CLR 类型。</param>
    /// <returns>是复合对象返回 <see langword="true"/>。</returns>
    private static bool IsCompositeObject(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)
            || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid)
            || type == typeof(byte[]))
        {
            return false;
        }

        if (typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
        {
            return false;
        }

        if (typeof(System.Collections.IDictionary).IsAssignableFrom(type))
        {
            return false;
        }

        return type.IsClass;
    }

    /// <summary>
    /// 把 CLR 类型映射为 JSON Schema 类型名。
    /// </summary>
    /// <param name="type">CLR 类型。</param>
    /// <returns>JSON Schema 类型名。</returns>
    private static string MapJsonType(Type type)
    {
        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) || type == typeof(DateTime) || type == typeof(DateTimeOffset))
        {
            return "string";
        }

        if (type == typeof(bool))
        {
            return "boolean";
        }

        if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short)
            || type == typeof(ushort) || type == typeof(int) || type == typeof(uint)
            || type == typeof(long) || type == typeof(ulong))
        {
            return "integer";
        }

        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
        {
            return "number";
        }

        if (type != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
        {
            return "array";
        }

        return "object";
    }
}
