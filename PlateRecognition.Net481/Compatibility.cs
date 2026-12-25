using System.Text;

namespace System.Runtime.CompilerServices
{
    /// <summary>.NET Framework 4.8.1 编译所需，供 init-only 属性使用。</summary>
    internal static class IsExternalInit
    {
    }
}

namespace System
{
    /// <summary>.NET Framework 兼容层：提供忽略大小写的三参数字符串替换。</summary>
    internal static class NetFrameworkStringExtensions
    {
        public static string Replace(this string source, string oldValue, string newValue, StringComparison comparisonType)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            if (oldValue is null) throw new ArgumentNullException(nameof(oldValue));
            if (oldValue.Length == 0) throw new ArgumentException("待替换文本不能为空。", nameof(oldValue));

            var index = source.IndexOf(oldValue, comparisonType);
            if (index < 0) return source;

            var result = new StringBuilder(source.Length + Math.Max(0, newValue.Length - oldValue.Length));
            var start = 0;
            while (index >= 0)
            {
                result.Append(source, start, index - start).Append(newValue);
                start = index + oldValue.Length;
                index = source.IndexOf(oldValue, start, comparisonType);
            }
            result.Append(source, start, source.Length - start);
            return result.ToString();
        }
    }
}
