using System.Reflection;
using YoNoid.Core.State;

namespace YoNoid.Core.Tests.State;

/// <summary>
/// Compares two object graphs field by field (private and readonly fields, arrays, collection internals, delegate
/// targets): the check that a state copy holds everything the original holds. Objects both sides reference are
/// accepted only where the copier shares them on purpose (<see cref="StateCopy.IsShared"/>); any other object found
/// in both graphs means the copy and the original would change each other.
/// </summary>
public sealed class StateGraph(StateCopy rules)
{
    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _differences = [];
    private const int MaxDifferences = 20;

    public static List<string> Differences(StateCopy rules, object a, object b)
    {
        var graph = new StateGraph(rules);
        graph.Compare(a, b, a.GetType().Name);
        return graph._differences;
    }

    private void Note(string text)
    {
        if (_differences.Count < MaxDifferences) _differences.Add(text);
    }

    private void Compare(object? a, object? b, string path)
    {
        if (_differences.Count >= MaxDifferences) return;
        if (a == null || b == null)
        {
            if (a != b) Note($"{path}: {(a == null ? "null" : "set")} / {(b == null ? "null" : "set")}");
            return;
        }
        var type = a.GetType();
        if (type != b.GetType())
        {
            Note($"{path}: {type.Name} / {b.GetType().Name}");
            return;
        }
        if (type.IsPrimitive || type.IsEnum || a is string or decimal)
        {
            if (!a.Equals(b)) Note($"{path}: {a} / {b}");
            return;
        }
        if (!type.IsValueType)
        {
            if (ReferenceEquals(a, b))
            {
                if (!rules.IsShared(a)) Note($"{path}: the same {type.Name} object in both (not copied)");
                return;
            }
            if (!_seen.Add(a)) return;
        }
        if (a is MemberInfo)
        {
            Note($"{path}: different reflection objects");
            return;
        }
        if (a is Delegate da)
        {
            var la = da.GetInvocationList();
            var lb = ((Delegate)b).GetInvocationList();
            if (la.Length != lb.Length) { Note($"{path}: {la.Length} / {lb.Length} handlers"); return; }
            for (int i = 0; i < la.Length; i++)
            {
                if (la[i].Method != lb[i].Method) Note($"{path}[{i}]: {la[i].Method.Name} / {lb[i].Method.Name}");
                else Compare(la[i].Target, lb[i].Target, $"{path}[{i}].target");
            }
            return;
        }
        if (a is Array aa)
        {
            var ab = (Array)b;
            if (aa.Length != ab.Length) { Note($"{path}: length {aa.Length} / {ab.Length}"); return; }
            if (a is byte[] bytes)
            {
                var other = (byte[])b;
                for (int i = 0; i < bytes.Length; i++)
                    if (bytes[i] != other[i]) { Note($"{path}[{i}]: {bytes[i]:X2} / {other[i]:X2}"); return; }
                return;
            }
            if (aa.Rank != 1) throw new NotSupportedException($"{path}: multi-dimensional array");
            for (int i = 0; i < aa.Length; i++) Compare(aa.GetValue(i), ab.GetValue(i), $"{path}[{i}]");
            return;
        }
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Compare(f.GetValue(a), f.GetValue(b), $"{path}.{f.Name}");
    }
}
