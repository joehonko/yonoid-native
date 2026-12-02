using System.Reflection;
using System.Runtime.CompilerServices;
using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.View;

namespace YoNoid.Core.State;

/// <summary>
/// A deep copy of the running game (N8 step 2), the base of save states and rewind. It walks the object graph by
/// reflection: every instance field (readonly ones too) of every object, arrays, lists and dictionaries (through their
/// own fields), each object copied once so shared references stay shared. Delegates and events are re-created against
/// the copied objects (a lambda on the old flow calls the copied flow). Shared, never copied: strings, reflection
/// objects, the compiler's lambda singletons (<c>&lt;&gt;c</c>), comparers, the game content and the classic data and
/// everything reachable from them, and the pack a frame view builder lists the background against (presentation
/// data, read only). No <c>unsafe</c>; a type the walk cannot copy safely (threads, tasks, multi-dimensional arrays of
/// references) throws <see cref="NotSupportedException"/>, so new state that needs care shows up in the tests.
/// </summary>
public sealed class StateCopy
{
    private static readonly Func<object, object> ShallowClone = (Func<object, object>)Delegate.CreateDelegate(
        typeof(Func<object, object>), typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!);

    /// <summary>Per type: the fields a shallow clone does not finish (references other than strings, structs holding references).</summary>
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> DeepFields = new();
    private static readonly ConditionalWeakTable<Type, StrongBox<bool>> PlainTypes = new();
    private static readonly ConditionalWeakTable<Type, StrongBox<bool>> SharedTypes = new();
    private static readonly ConditionalWeakTable<Type, StrongBox<string?>> Unsupported = new();
    private static readonly ConditionalWeakTable<object, HashSet<object>> Reachable = new();

    private readonly HashSet<object>[] _shared;
    private readonly Dictionary<object, object> _copies = new(ReferenceEqualityComparer.Instance);

    /// <summary>A copier that shares <paramref name="shared"/> and everything reachable from them (worked out once per object).</summary>
    public StateCopy(params object?[] shared)
    {
        _shared = shared.Where(s => s != null).Select(s => Reachable.GetValue(s!, SharedSet)).ToArray();
    }

    /// <summary>Objects copied by the last <see cref="Copy{T}"/> (arrays included).</summary>
    public int LastObjects { get; private set; }

    /// <summary>A deep copy of the whole running game; its content and classic data are the same objects as the original's.</summary>
    public static GameRun Copy(GameRun run) => new StateCopy(run.Content, run.Classic).Copy<GameRun>(run);

    public T Copy<T>(T root) where T : class => Copy(root, null);

    /// <summary>
    /// A deep copy written into the objects of <paramref name="recycle"/> where they fit (N8 step 4): an older copy
    /// nobody uses any more (rewind's oldest). Objects are paired by their place in the two graphs (same field, same
    /// array index, same type, each used once); an object of the old copy that fits gets the new values, everything else
    /// is made new. The result is the same deep copy as without recycling, but a long history of copies stops making
    /// new long-lived objects (which the garbage collector has to move and later collect). <paramref name="recycle"/>
    /// must not be used afterwards.
    /// </summary>
    public T Copy<T>(T root, T? recycle) where T : class
    {
        _copies.Clear();
        _claimed.Clear();
        _made = 0;
        try
        {
            var copy = (T)Map(root, recycle)!;
            int objects = 0;
            foreach (var p in _copies) if (!ReferenceEquals(p.Key, p.Value)) objects++;
            LastObjects = objects;
            LastMade = _made;
            return copy;
        }
        finally
        {
            _copies.Clear();
            _claimed.Clear();
        }
    }

    /// <summary>Objects (arrays and delegates included) the last copy had to make new, not taken from the recycled copy.</summary>
    public int LastMade { get; private set; }
    private int _made;

    private Delegate Made(Delegate d)
    {
        _made++;
        return d;
    }

    /// <summary>Objects of the recycled copy already given new values in this copy (each is used once).</summary>
    private readonly HashSet<object> _claimed = new(ReferenceEqualityComparer.Instance);

    /// <summary>Takes <paramref name="old"/> (from the recycled copy) as the copy of an object of this type, when it fits.</summary>
    private bool Claim(object? old, Type type) => old != null && old.GetType() == type && !IsShared(old) && _claimed.Add(old);

    /// <summary>Per type: every instance field (to write one object's values into another of the same type).</summary>
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> EveryField = new();

    /// <summary>Whether the copy keeps this object itself (shared with the original) instead of copying it.</summary>
    public bool IsShared(object o)
    {
        if (SharedTypes.GetValue(o.GetType(), t => new StrongBox<bool>(SharedByType(t))).Value) return true;
        foreach (var set in _shared) if (set.Contains(o)) return true;
        // A delegate is immutable: one that only calls static methods or shared objects is kept as it is.
        if (o is not Delegate d) return false;
        if (d.HasSingleTarget) return d.Target == null || IsShared(d.Target);
        return d.GetInvocationList().All(p => p.Target == null || IsShared(p.Target));
    }

    private static bool SharedByType(Type type)
    {
        if (type == typeof(string) || typeof(MemberInfo).IsAssignableFrom(type) || typeof(Assembly).IsAssignableFrom(type) || typeof(Module).IsAssignableFrom(type)) return true;
        if (typeof(GameContent).IsAssignableFrom(type) || typeof(ClassicData).IsAssignableFrom(type) || typeof(IBackgroundBase).IsAssignableFrom(type)) return true;
        if (type == typeof(CheckpointSnapshot)) return true;   // N13: never changed once taken (rewind shares it; save files write it)
        if (type.Name == "<>c" && type.IsDefined(typeof(CompilerGeneratedAttribute))) return true;   // stateless lambda holder
        return type.GetInterfaces().Any(i => i.IsGenericType
            && (i.GetGenericTypeDefinition() == typeof(IEqualityComparer<>) || i.GetGenericTypeDefinition() == typeof(IComparer<>)));
    }

    /// <param name="old">The object at the same place in the recycled copy (or null): reused when it fits.</param>
    private object? Map(object? o, object? old = null)
    {
        if (o == null) return null;
        if (_copies.TryGetValue(o, out var done)) return done;
        var type = o.GetType();
        if (type.IsValueType) return CopyStruct(o, type, old);   // a boxed struct (in an object or interface field)
        if (IsShared(o))
        {
            _copies[o] = o;
            return o;
        }
        if (o is Delegate d) return CopyDelegate(d, old as Delegate);
        if (o is Array a) return CopyArray(a, type, old as Array);
        if (Unsupported.GetValue(type, t => new StrongBox<string?>(Problem(t))).Value is { } problem)
            throw new NotSupportedException($"State copy: {type} {problem}");
        if (!Claim(old, type))
        {
            var copy = ShallowClone(o);
            _made++;
            _copies[o] = copy;
            FixFields(copy, type, null);
            return copy;
        }
        // The old copy's object gets this object's values; what its reference fields held guides their copies.
        var fields = DeepFields.GetValue(type, FindDeepFields);
        var before = fields.Length == 0 ? null : new object?[fields.Length];
        for (int i = 0; i < fields.Length; i++) before![i] = fields[i].GetValue(old);
        foreach (var f in EveryField.GetValue(type, t => AllFields(t).ToArray())) f.SetValue(old, f.GetValue(o));
        _copies[o] = old!;
        FixFields(old!, type, before);
        return old;
    }

    /// <summary>
    /// The fields of a fresh shallow clone (or box, or recycled object given the original's values) still point at the
    /// original's objects: point them at copies. <paramref name="before"/>: what the recycled object's fields held.
    /// </summary>
    private void FixFields(object target, Type type, object?[]? before)
    {
        var fields = DeepFields.GetValue(type, FindDeepFields);
        for (int i = 0; i < fields.Length; i++)
        {
            var f = fields[i];
            object? value = f.GetValue(target);
            if (value == null) continue;
            object? old = before?[i];
            f.SetValue(target, f.FieldType.IsValueType ? CopyStruct(value, f.FieldType, old) : Map(value, old));
        }
    }

    private object CopyStruct(object boxed, Type type, object? old = null)
    {
        if (IsPlain(type)) return boxed;
        var copy = ShallowClone(boxed);   // a new box: its reference fields are mapped in place
        object?[]? before = null;
        if (old != null && old.GetType() == type)
        {
            var fields = DeepFields.GetValue(type, FindDeepFields);
            before = new object?[fields.Length];
            for (int i = 0; i < fields.Length; i++) before[i] = fields[i].GetValue(old);
        }
        FixFields(copy, type, before);
        return copy;
    }

    private Array CopyArray(Array a, Type type, Array? old)
    {
        var element = type.GetElementType()!;
        // An old array of the same type and length is filled in place; otherwise a new one, its elements still paired by index.
        bool reuse = old != null && old.Length == a.Length && Claim(old, type);
        var hints = old != null && old.GetType() == type && !IsShared(old) ? old : null;
        Array copy;
        if (reuse)
        {
            copy = old!;
            if (IsPlain(element)) Array.Copy(a, copy, a.Length);
        }
        else
        {
            copy = (Array)a.Clone();
            _made++;
        }
        _copies[a] = copy;
        if (IsPlain(element)) return copy;
        if (a.Rank != 1) throw new NotSupportedException($"State copy: multi-dimensional array {type} of references.");
        if (element.IsValueType)
        {
            for (int i = 0; i < a.Length; i++)
            {
                object? hint = hints != null && i < hints.Length ? hints.GetValue(i) : null;
                copy.SetValue(CopyStruct(a.GetValue(i)!, element, hint), i);
            }
        }
        else
        {
            var source = (object?[])a;   // arrays of references are covariant
            var objects = (object?[])copy;
            var oldObjects = (object?[]?)hints;
            for (int i = 0; i < objects.Length; i++)
            {
                object? hint = oldObjects != null && i < oldObjects.Length ? oldObjects[i] : null;   // read before it is overwritten (when filling in place)
                objects[i] = Map(source[i], hint);
            }
        }
        return copy;
    }

    private Delegate CopyDelegate(Delegate d, Delegate? old)
    {
        if (d.HasSingleTarget)
        {
            // The common case (a lambda or method group): no invocation list to build. A delegate of the old copy with the
            // same method and the same (copied) target is reused: delegates never change.
            var target = d.Target is { } t ? Map(t, old != null && old.HasSingleTarget && old.Method == d.Method ? old.Target : null)! : null;
            var single = target == null || ReferenceEquals(target, d.Target) ? d
                : old != null && old.GetType() == d.GetType() && old.HasSingleTarget && old.Method == d.Method && ReferenceEquals(old.Target, target) ? old
                : Made(Delegate.CreateDelegate(d.GetType(), target, d.Method));
            _copies[d] = single;
            return single;
        }
        Delegate? result = null;
        bool changed = false;
        foreach (var part in d.GetInvocationList())
        {
            var newPart = part;
            if (part.Target is { } target)
            {
                var newTarget = Map(target)!;
                if (!ReferenceEquals(newTarget, target))
                {
                    newPart = Delegate.CreateDelegate(part.GetType(), newTarget, part.Method);
                    changed = true;
                }
            }
            result = Delegate.Combine(result, newPart);
        }
        var copy = changed ? result! : d;
        _copies[d] = copy;
        return copy;
    }

    /// <summary>Why a type cannot be copied field by field, or null.</summary>
    private static string? Problem(Type type)
    {
        string? ns = type.Namespace;
        if (ns != null && (ns.StartsWith("System.Threading", StringComparison.Ordinal) || ns.StartsWith("System.IO", StringComparison.Ordinal)))
            return "cannot be copied (move it out of the game state or share it).";
        // Hash tables keep their keys' hash codes: keys hashed by identity would not be found again in the copy.
        if (type.IsGenericType && type.GetGenericTypeDefinition() is var d && (d == typeof(Dictionary<,>) || d == typeof(HashSet<>)))
        {
            var key = type.GetGenericArguments()[0];
            if (!key.IsValueType && key != typeof(string) && key.GetMethod(nameof(GetHashCode), Type.EmptyTypes)?.DeclaringType == typeof(object))
                return "is keyed by object identity, which a copy does not keep.";
        }
        return null;
    }

    /// <summary>Holds no references at all (primitives, enums, structs of those): copied by value as it is.</summary>
    internal static bool IsPlain(Type type)
    {
        if (type.IsPrimitive || type.IsEnum || type == typeof(decimal)) return true;
        if (!type.IsValueType) return false;
        return PlainTypes.GetValue(type, t => new StrongBox<bool>(AllFields(t).All(f => IsPlain(f.FieldType)))).Value;
    }

    private static FieldInfo[] FindDeepFields(Type type) =>
        AllFields(type).Where(f => f.FieldType != typeof(string) && !IsPlain(f.FieldType)).ToArray();

    internal static IEnumerable<FieldInfo> AllFields(Type type)
    {
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                yield return f;
    }

    /// <summary>Every object reachable from a shared root (the content, the classic data): they are shared too.</summary>
    private static HashSet<object> SharedSet(object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var o = stack.Pop();
            var type = o.GetType();
            if (!type.IsValueType && !seen.Add(o)) continue;
            if (o is string or MemberInfo or Assembly or Module) continue;
            if (o is Delegate d)
            {
                foreach (var part in d.GetInvocationList()) if (part.Target != null) stack.Push(part.Target);
                continue;
            }
            if (o is Array a)
            {
                if (IsPlain(type.GetElementType()!)) continue;
                foreach (var e in a) if (e != null) stack.Push(e);
                continue;
            }
            foreach (var f in DeepFields.GetValue(type, FindDeepFields))
                if (f.GetValue(o) is { } v) stack.Push(v);
        }
        return seen;
    }
}
