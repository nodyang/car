using System.Collections;
using System.ComponentModel.DataAnnotations;

namespace PlateRecognition.Net481.Models;

/// <summary>
/// .NET Framework 4.8.1 的 MinLengthAttribute / MaxLengthAttribute 只接受数组，
/// 对 List&lt;T&gt; 会抛 InvalidCastException。本属性按 ICollection.Count 校验所有集合。
/// </summary>
public abstract class CollectionLengthAttribute : ValidationAttribute
{
    private readonly int _length;

    protected CollectionLengthAttribute(int length)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        _length = length;
    }

    protected abstract string Comparison { get; }

    public override bool IsValid(object? value)
    {
        if (value is null) return true;

        int count;
        if (value is ICollection collection)
        {
            count = collection.Count;
        }
        else if (value is IEnumerable enumerable)
        {
            count = 0;
            foreach (var _ in enumerable)
            {
                count = checked(count + 1);
            }
        }
        else
        {
            return false;
        }

        return Comparison == "min" ? count >= _length : count <= _length;
    }

    public override string FormatErrorMessage(string name)
        => $"字段 {name} 的元素数量必须{Comparison switch { "min" => "不少于", _ => "不多于" }} {_length}。";
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class CollectionMinLengthAttribute : CollectionLengthAttribute
{
    public CollectionMinLengthAttribute(int length) : base(length)
    {
    }

    protected override string Comparison => "min";
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public sealed class CollectionMaxLengthAttribute : CollectionLengthAttribute
{
    public CollectionMaxLengthAttribute(int length) : base(length)
    {
    }

    protected override string Comparison => "max";
}
