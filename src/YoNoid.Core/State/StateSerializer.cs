using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.View;

namespace YoNoid.Core.State;

/// <summary>
/// Writes a <see cref="GameRun"/> to bytes and reads it back (N8 step 3, save states on disk). The same walk as
/// <see cref="StateCopy"/>: every instance field of every object, arrays, collections through their own fields,
/// delegates by method and target; what the copy shares is not written but named: the content and the classic data
/// (and what is reachable from them, by its place in a fixed walk), the background base, comparers and the compiler's
/// lambda singletons. Reading needs the same content and classic data, and the same code: <see cref="Fingerprint"/>
/// names the field layout of the game's types (a save with another fingerprint is rebuilt from its input log instead).
/// <para>Layout: type table, node table (each object, array and delegate once, so shared references and cycles stay as
/// they were), delegates (method and targets), then the contents of the objects and arrays. Reading makes every object
/// empty first, then the delegates, then fills the fields, so references can point anywhere.</para>
/// <para>A file only gets objects of the game's own types and plain collections of them, and delegates to the game's own
/// methods (<see cref="IsStateType"/>); anything else is refused.</para>
/// </summary>
public static class StateSerializer
{
    private const int FormatVersion = 1;

    private enum Ref : byte { Null, String, Node, Shared, BackgroundBase, Singleton, Comparer, Boxed }
    private enum Node : byte { Object, Array, Delegate }

    private static readonly Lazy<string> FingerprintValue = new(MakeFingerprint);

    /// <summary>
    /// The field layout of the game's code (every type of YoNoid.Core: its fields and their types, and the compiler's
    /// lambda methods a delegate may name), the runtime version (the layout of lists and dictionaries) and this format.
    /// </summary>
    public static string Fingerprint => FingerprintValue.Value;

    public static void Write(GameRun run, BinaryWriter w) => new Writer(run).Write(w);

    /// <summary>Reads a run written by <see cref="Write"/> with the same fingerprint, sharing this content and classic data.</summary>
    public static GameRun Read(BinaryReader r, GameContent content, ClassicData classic, IBackgroundBase? background) =>
        new Reader(content, classic, background).Read(r);

    private static string MakeFingerprint()
    {
        var text = new StringBuilder($"format {FormatVersion}; runtime {Environment.Version}\n");
        foreach (var type in typeof(GameRun).Assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            text.Append(type.FullName).Append('{');
            foreach (var f in StateCopy.AllFields(type)) text.Append(f.Name).Append(':').Append(f.FieldType).Append(';');
            foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                         .Where(m => m.Name.StartsWith('<')).Select(MethodKey).Order(StringComparer.Ordinal))
                text.Append(m).Append(';');
            text.Append("}\n");
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }

    private static string MethodKey(MethodInfo m) => $"{m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType))})";

    private static bool IsLambdaSingleton(Type type) => type.Name == "<>c" && type.IsDefined(typeof(CompilerGeneratedAttribute));

    private static bool IsComparer(Type type) => type.GetInterfaces().Any(i => i.IsGenericType
        && (i.GetGenericTypeDefinition() == typeof(IEqualityComparer<>) || i.GetGenericTypeDefinition() == typeof(IComparer<>)));

    private static readonly HashSet<Type> StateCollections =
    [
        typeof(List<>), typeof(Dictionary<,>), typeof(HashSet<>), typeof(Queue<>), typeof(Stack<>), typeof(SortedDictionary<,>), typeof(LinkedList<>), typeof(KeyValuePair<,>),
    ];

    /// <summary>The types a state can hold: the game's, primitive ones, and collections, tuples, arrays, actions and functions of those.</summary>
    private static bool IsStateType(Type type)
    {
        if (type.IsArray) return IsStateType(type.GetElementType()!);
        if (type.IsPointer || type.IsByRef || type.ContainsGenericParameters) return false;
        if (type.IsGenericType && !type.GetGenericArguments().All(IsStateType)) return false;
        if (type.Assembly == typeof(GameRun).Assembly) return true;
        if (type.IsPrimitive) return type != typeof(IntPtr) && type != typeof(UIntPtr);
        if (type == typeof(string) || type == typeof(decimal) || type == typeof(Action)) return true;
        if (!type.IsGenericType) return false;
        // (Dictionary's entries and the like are nested in their collection)
        var definition = type.GetGenericTypeDefinition();
        return StateCollections.Contains(definition) || (definition.DeclaringType is { } outer && StateCollections.Contains(outer))
            || definition == typeof(Nullable<>) || typeof(ITuple).IsAssignableFrom(type)
            || (type.Assembly == typeof(Action).Assembly && type.Namespace == "System" && type.IsSubclassOf(typeof(MulticastDelegate))
                && (type.Name.StartsWith("Action`", StringComparison.Ordinal) || type.Name.StartsWith("Func`", StringComparison.Ordinal)));
    }

    private static readonly ConditionalWeakTable<object, SharedIndex> SharedIndexes = new();

    /// <summary>Every object reachable from a shared root (content, classic data), numbered in a fixed walk order.</summary>
    private sealed class SharedIndex
    {
        public readonly List<object> Objects = [];
        public readonly Dictionary<object, int> Numbers = new(ReferenceEqualityComparer.Instance);

        public static SharedIndex Of(object root) => SharedIndexes.GetValue(root, r => new SharedIndex(r));

        private SharedIndex(object root)
        {
            var stack = new Stack<object>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var o = stack.Pop();
                var type = o.GetType();
                if (!type.IsValueType)
                {
                    if (o is string || Numbers.ContainsKey(o)) continue;
                    Numbers[o] = Objects.Count;
                    Objects.Add(o);
                }
                if (o is MemberInfo or Assembly or Module) continue;
                var next = new List<object>();
                if (o is Delegate d)
                {
                    foreach (var part in d.GetInvocationList()) if (part.Target != null) next.Add(part.Target);
                }
                else if (o is Array a)
                {
                    if (!StateCopy.IsPlain(type.GetElementType()!)) foreach (var e in a) if (e != null) next.Add(e);
                }
                else
                {
                    foreach (var f in StateCopy.AllFields(type))
                        if (!StateCopy.IsPlain(f.FieldType) && f.GetValue(o) is { } v) next.Add(v);
                }
                for (int i = next.Count - 1; i >= 0; i--) stack.Push(next[i]);   // first field walked first
            }
        }
    }

    private sealed class Writer
    {
        private readonly StateCopy _rules;
        private readonly SharedIndex[] _roots;
        private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);
        private readonly List<object> _nodes = [];
        private readonly Dictionary<Type, int> _typeIds = [];
        private readonly List<Type> _types = [];
        private readonly GameRun _run;

        public Writer(GameRun run)
        {
            _run = run;
            _rules = new StateCopy(run.Content, run.Classic);
            _roots = [SharedIndex.Of(run.Content), SharedIndex.Of(run.Classic)];
        }

        public void Write(BinaryWriter output)
        {
            var delegates = new BinaryWriter(new MemoryStream());
            var body = new BinaryWriter(new MemoryStream());
            AddNode(_run);
            for (int i = 0; i < _nodes.Count; i++)   // the list grows while contents are written
            {
                var o = _nodes[i];
                if (o is Delegate d) WriteDelegate(delegates, d);
                else if (o is Array a) WriteArray(body, a);
                else foreach (var f in StateCopy.AllFields(o.GetType())) WriteValue(body, f.FieldType, f.GetValue(o));
            }
            var head = new BinaryWriter(new MemoryStream());
            head.Write7BitEncodedInt(_nodes.Count);
            foreach (var o in _nodes)
            {
                var type = o.GetType();
                if (o is Delegate) { head.Write((byte)Node.Delegate); WriteType(head, type); }
                else if (o is Array a)
                {
                    head.Write((byte)Node.Array);
                    WriteType(head, type.GetElementType()!);
                    head.Write((byte)a.Rank);
                    for (int r = 0; r < a.Rank; r++) head.Write7BitEncodedInt(a.GetLength(r));
                }
                else { head.Write((byte)Node.Object); WriteType(head, type); }
            }
            output.Write7BitEncodedInt(_types.Count);
            foreach (var t in _types) output.Write(t.AssemblyQualifiedName!);
            foreach (var part in new[] { head, delegates, body })
            {
                var bytes = ((MemoryStream)part.BaseStream).ToArray();
                output.Write(bytes.Length);
                output.Write(bytes);
            }
        }

        private int AddNode(object o)
        {
            int id = _nodes.Count;
            _ids[o] = id;
            _nodes.Add(o);
            return id;
        }

        private void WriteType(BinaryWriter w, Type type)
        {
            if (!_typeIds.TryGetValue(type, out int id))
            {
                id = _types.Count;
                _typeIds[type] = id;
                _types.Add(type);
            }
            w.Write7BitEncodedInt(id);
        }

        private void WriteDelegate(BinaryWriter w, Delegate d)
        {
            var parts = d.GetInvocationList();
            w.Write7BitEncodedInt(parts.Length);
            foreach (var part in parts)
            {
                WriteType(w, part.Method.DeclaringType!);
                w.Write(MethodKey((MethodInfo)part.Method));
                w.Write(part.Method.IsStatic);
                WriteRef(w, part.Target);
            }
        }

        private void WriteArray(BinaryWriter w, Array a)
        {
            var element = a.GetType().GetElementType()!;
            if (element.IsPrimitive)
            {
                var bytes = new byte[Buffer.ByteLength(a)];
                Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
                w.Write(bytes);
                return;
            }
            if (a.Rank != 1) throw new NotSupportedException($"Save state: multi-dimensional array {a.GetType()}.");
            for (int i = 0; i < a.Length; i++) WriteValue(w, element, a.GetValue(i));
        }

        private void WriteValue(BinaryWriter w, Type type, object? value)
        {
            if (type.IsEnum)
            {
                type = Enum.GetUnderlyingType(type);
                value = Convert.ChangeType(value, type);
            }
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Boolean: w.Write((bool)value!); return;
                case TypeCode.Byte: w.Write((byte)value!); return;
                case TypeCode.SByte: w.Write((sbyte)value!); return;
                case TypeCode.Int16: w.Write((short)value!); return;
                case TypeCode.UInt16: w.Write((ushort)value!); return;
                case TypeCode.Int32: w.Write((int)value!); return;
                case TypeCode.UInt32: w.Write((uint)value!); return;
                case TypeCode.Int64: w.Write((long)value!); return;
                case TypeCode.UInt64: w.Write((ulong)value!); return;
                case TypeCode.Single: w.Write((float)value!); return;
                case TypeCode.Double: w.Write((double)value!); return;
                case TypeCode.Char: w.Write((ushort)(char)value!); return;
                case TypeCode.Decimal: w.Write((decimal)value!); return;
            }
            if (type == typeof(IntPtr) || type == typeof(UIntPtr) || type.IsPointer)
                throw new NotSupportedException($"Save state: a pointer-sized field of type {type}.");
            if (type.IsValueType)
            {
                if (Nullable.GetUnderlyingType(type) is { } inner)   // a boxed nullable is null or its value
                {
                    w.Write(value != null);
                    if (value != null) WriteValue(w, inner, value);
                    return;
                }
                foreach (var f in StateCopy.AllFields(type)) WriteValue(w, f.FieldType, f.GetValue(value));
                return;
            }
            WriteRef(w, value);
        }

        private void WriteRef(BinaryWriter w, object? o)
        {
            if (o == null) { w.Write((byte)Ref.Null); return; }
            if (o is string s) { w.Write((byte)Ref.String); w.Write(s); return; }
            var type = o.GetType();
            if (type.IsValueType)
            {
                w.Write((byte)Ref.Boxed);
                WriteType(w, type);
                WriteValue(w, type, o);
                return;
            }
            if (_ids.TryGetValue(o, out int id)) { w.Write((byte)Ref.Node); w.Write7BitEncodedInt(id); return; }
            if (o is IBackgroundBase) { w.Write((byte)Ref.BackgroundBase); return; }
            if (IsLambdaSingleton(type)) { w.Write((byte)Ref.Singleton); WriteType(w, type); return; }
            if (o is not Delegate && IsComparer(type)) { w.Write((byte)Ref.Comparer); WriteType(w, type); return; }
            for (int root = 0; root < _roots.Length; root++)
            {
                if (!_roots[root].Numbers.TryGetValue(o, out int number)) continue;
                w.Write((byte)Ref.Shared);
                w.Write((byte)root);
                w.Write7BitEncodedInt(number);
                WriteType(w, type);
                return;
            }
            if (o is not Delegate and not CheckpointSnapshot && _rules.IsShared(o)) throw new NotSupportedException($"Save state: a shared {type} that cannot be named.");
            if (o is MemberInfo or Assembly or Module) throw new NotSupportedException($"Save state: reflection object {type}.");
            if (type.Namespace is { } ns && (ns.StartsWith("System.Threading", StringComparison.Ordinal) || ns.StartsWith("System.IO", StringComparison.Ordinal)))
                throw new NotSupportedException($"Save state: {type} cannot be saved.");
            w.Write((byte)Ref.Node);
            w.Write7BitEncodedInt(AddNode(o));
        }
    }

    private sealed class Reader(GameContent content, ClassicData classic, IBackgroundBase? background)
    {
        private Type[] _types = [];
        private object?[] _nodes = [];

        public GameRun Read(BinaryReader input)
        {
            int typeCount = input.Read7BitEncodedInt();
            _types = new Type[typeCount];
            for (int i = 0; i < typeCount; i++)
            {
                string name = input.ReadString();
                _types[i] = Type.GetType(name) is { } type && (IsStateType(type) || IsComparer(type))
                    ? type : throw new InvalidDataException($"Save state: {name} is no type of the game's state.");
            }
            var head = Part(input);
            var delegates = Part(input);
            var body = Part(input);

            int count = head.Read7BitEncodedInt();
            _nodes = new object?[count];
            var kinds = new Node[count];
            var delegateTypes = new Type?[count];
            for (int i = 0; i < count; i++)
            {
                kinds[i] = (Node)head.ReadByte();
                var type = ReadStateType(head);
                switch (kinds[i])
                {
                    case Node.Object: _nodes[i] = RuntimeHelpers.GetUninitializedObject(type); break;
                    case Node.Array:
                        var lengths = new int[head.ReadByte()];
                        for (int r = 0; r < lengths.Length; r++) lengths[r] = head.Read7BitEncodedInt();
                        _nodes[i] = Array.CreateInstance(type, lengths);
                        break;
                    case Node.Delegate: delegateTypes[i] = type; break;
                    default: throw new InvalidDataException("Save state: bad node.");
                }
            }
            for (int i = 0; i < count; i++)
                if (kinds[i] == Node.Delegate) _nodes[i] = ReadDelegate(delegates, delegateTypes[i]!);
            for (int i = 0; i < count; i++)
            {
                var o = _nodes[i]!;
                if (kinds[i] == Node.Array) ReadArray(body, (Array)o);
                else if (kinds[i] == Node.Object)
                    foreach (var f in StateCopy.AllFields(o.GetType())) f.SetValue(o, ReadValue(body, f.FieldType));
            }
            if (body.BaseStream.Position != body.BaseStream.Length) throw new InvalidDataException("Save state: data left over.");
            return _nodes[0] as GameRun ?? throw new InvalidDataException("Save state: no game in it.");
        }

        private static BinaryReader Part(BinaryReader input)
        {
            int length = input.ReadInt32();
            var bytes = input.ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException("Save state: cut short.");
            return new BinaryReader(new MemoryStream(bytes));
        }

        private Type ReadType(BinaryReader r)
        {
            int id = r.Read7BitEncodedInt();
            if ((uint)id >= _types.Length) throw new InvalidDataException("Save state: bad type number.");
            return _types[id];
        }

        /// <summary>A type to make an object of (a comparer is only ever looked up: <see cref="FindComparer"/>).</summary>
        private Type ReadStateType(BinaryReader r) =>
            ReadType(r) is var type && IsStateType(type) ? type : throw new InvalidDataException($"Save state: {type} is no type of the game's state.");

        private Delegate ReadDelegate(BinaryReader r, Type delegateType)
        {
            Delegate? result = null;
            int parts = r.Read7BitEncodedInt();
            for (int p = 0; p < parts; p++)
            {
                var declaring = ReadType(r);
                if (declaring.Assembly != typeof(GameRun).Assembly) throw new InvalidDataException($"Save state: {declaring} is no type of the game's.");
                string key = r.ReadString();
                bool isStatic = r.ReadBoolean();
                var method = declaring.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => MethodKey(m) == key && m.IsStatic == isStatic)
                    ?? throw new InvalidDataException($"Save state: method {declaring}.{key} not found.");
                var target = ReadRef(r);
                if (target == null && !isStatic) throw new InvalidDataException($"Save state: a delegate to {key} without its object (delegate targets that are delegates are not supported).");
                var part = target == null ? Delegate.CreateDelegate(delegateType, method) : Delegate.CreateDelegate(delegateType, target, method);
                result = Delegate.Combine(result, part);
            }
            return result ?? throw new InvalidDataException("Save state: empty delegate.");
        }

        private void ReadArray(BinaryReader r, Array a)
        {
            var element = a.GetType().GetElementType()!;
            if (element.IsPrimitive)
            {
                int length = Buffer.ByteLength(a);
                var bytes = r.ReadBytes(length);
                if (bytes.Length != length) throw new EndOfStreamException("Save state: cut short.");
                Buffer.BlockCopy(bytes, 0, a, 0, length);
                return;
            }
            for (int i = 0; i < a.Length; i++) a.SetValue(ReadValue(r, element), i);
        }

        private object? ReadValue(BinaryReader r, Type type)
        {
            if (type.IsEnum)
            {
                var underlying = ReadValue(r, Enum.GetUnderlyingType(type))!;
                return Enum.ToObject(type, underlying);
            }
            switch (Type.GetTypeCode(type))
            {
                case TypeCode.Boolean: return r.ReadBoolean();
                case TypeCode.Byte: return r.ReadByte();
                case TypeCode.SByte: return r.ReadSByte();
                case TypeCode.Int16: return r.ReadInt16();
                case TypeCode.UInt16: return r.ReadUInt16();
                case TypeCode.Int32: return r.ReadInt32();
                case TypeCode.UInt32: return r.ReadUInt32();
                case TypeCode.Int64: return r.ReadInt64();
                case TypeCode.UInt64: return r.ReadUInt64();
                case TypeCode.Single: return r.ReadSingle();
                case TypeCode.Double: return r.ReadDouble();
                case TypeCode.Char: return (char)r.ReadUInt16();
                case TypeCode.Decimal: return r.ReadDecimal();
            }
            if (type.IsValueType)
            {
                if (Nullable.GetUnderlyingType(type) is { } inner) return r.ReadBoolean() ? ReadValue(r, inner) : null;
                var box = RuntimeHelpers.GetUninitializedObject(type);
                foreach (var f in StateCopy.AllFields(type)) f.SetValue(box, ReadValue(r, f.FieldType));
                return box;
            }
            return ReadRef(r);
        }

        private object? ReadRef(BinaryReader r)
        {
            switch ((Ref)r.ReadByte())
            {
                case Ref.Null: return null;
                case Ref.String: return r.ReadString();
                case Ref.Boxed: return ReadValue(r, ReadStateType(r));
                case Ref.Node:
                    int id = r.Read7BitEncodedInt();
                    if ((uint)id >= _nodes.Length) throw new InvalidDataException("Save state: bad reference.");
                    return _nodes[id] ?? throw new InvalidDataException("Save state: a reference to a delegate not made yet.");
                case Ref.BackgroundBase: return background;
                case Ref.Singleton:
                    var holder = ReadType(r);
                    return holder.GetField("<>9", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)
                        ?? throw new InvalidDataException($"Save state: lambda holder {holder} not found.");
                case Ref.Comparer: return FindComparer(ReadType(r));
                case Ref.Shared:
                    int root = r.ReadByte();
                    int number = r.Read7BitEncodedInt();
                    var expected = ReadType(r);
                    var index = SharedIndex.Of(root switch
                    {
                        0 => content,
                        1 => classic,
                        _ => throw new InvalidDataException("Save state: bad shared root."),
                    });
                    if ((uint)number >= index.Objects.Count || index.Objects[number].GetType() != expected)
                        throw new InvalidDataException($"Save state: shared {expected.Name} not found in this content.");
                    return index.Objects[number];
                default: throw new InvalidDataException("Save state: bad reference kind.");
            }
        }

        /// <summary>The runtime's own comparer of this type (the default ones, or a static instance the type keeps).</summary>
        private static object FindComparer(Type type)
        {
            foreach (var i in type.GetInterfaces().Where(i => i.IsGenericType))
            {
                var def = i.GetGenericTypeDefinition();
                var holder = def == typeof(IEqualityComparer<>) ? typeof(EqualityComparer<>) : def == typeof(IComparer<>) ? typeof(Comparer<>) : null;
                if (holder == null) continue;
                var candidate = holder.MakeGenericType(i.GetGenericArguments()).GetProperty("Default")!.GetValue(null);
                if (candidate?.GetType() == type) return candidate;
            }
            foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (f.FieldType == type && f.GetValue(null) is { } instance) return instance;
            foreach (var p in type.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (p.PropertyType == type && p.GetIndexParameters().Length == 0 && p.GetValue(null) is { } instance) return instance;
            if (!StateCopy.AllFields(type).Any()) return RuntimeHelpers.GetUninitializedObject(type);
            throw new InvalidDataException($"Save state: comparer {type} not found.");
        }
    }
}
