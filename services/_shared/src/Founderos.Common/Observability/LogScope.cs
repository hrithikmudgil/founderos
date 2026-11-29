using System.Collections;

namespace Founderos.Common.Observability;

/// <summary>Log scope with named values that also prints readably (<c>CorrelationId:abc</c>) in the JSON <c>Message</c>.</summary>
internal sealed class LogScope(params KeyValuePair<string, object>[] values) : IReadOnlyList<KeyValuePair<string, object>>
{
    public KeyValuePair<string, object> this[int index] => values[index];

    public int Count => values.Length;

    public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object>>)values).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => string.Join(" ", values.Select(v => $"{v.Key}:{v.Value}"));
}
