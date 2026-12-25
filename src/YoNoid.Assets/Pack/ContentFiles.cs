using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using YoNoid.Core.Content;

namespace YoNoid.Assets.Pack;

/// <summary>
/// The game content in a pack (decision 0007, pack format "Content"): <c>content/kinds.json</c>, <c>content/scripts.json</c>
/// with one text file per script and path (<see cref="ScriptText"/>), <c>content/game.json</c> (object, game and player
/// tables, common ids, starting objects) and <c>content/screens/screenNN.json</c>. A layer replaces any of these files
/// by path; the top-most pack that has a file wins.
/// </summary>
public static class ContentFiles
{
    public const string Kinds = "content/kinds.json", Scripts = "content/scripts.json", Game = "content/game.json";
    /// <summary>The restart points (N13, decision 0012): <c>{ "checkpoints": [ { "level", "part", "camera", "dropX" } ] }</c>.</summary>
    public const string Checkpoints = "content/checkpoints.json";

    /// <summary>The file of <see cref="Checkpoints"/>.</summary>
    public sealed class CheckpointsFile
    {
        public List<CheckpointDef> Checkpoints { get; set; } = [];
    }

    /// <summary>Writes the restart points (the converter's table, or a layer's own).</summary>
    public static void WriteCheckpoints(IEnumerable<CheckpointDef> checkpoints, PackBuilder pack) =>
        pack.Add(Checkpoints, ToJson(new CheckpointsFile { Checkpoints = [.. checkpoints] }));

    public static string ScreenPath(int screen) => $"content/screens/screen{screen:D2}.json";
    public static string ScriptFile(int id) => $"content/scripts/s{id:x2}.txt";
    public static string PathFile(int id) => $"content/paths/p{id:x2}.txt";

    public static readonly JsonSerializerOptions Json = new(PackJson.Options)
    {
        Converters = { new JsonStringEnumConverter(), new ContentBytesConverter() },
    };

    /// <summary>The script index: per script its text file, rules and original address; the same for paths.</summary>
    public sealed class ScriptIndex
    {
        public List<ScriptEntry> Scripts { get; set; } = [];
        public List<PathEntry> Paths { get; set; } = [];
    }

    public sealed class ScriptEntry
    {
        public int Id { get; set; }
        public string File { get; set; } = "";
        public ScriptRules Rules { get; set; }
        public int ClassicAddress { get; set; }
    }

    public sealed class PathEntry
    {
        public int Id { get; set; }
        public string File { get; set; } = "";
        public int ClassicAddress { get; set; }
    }

    /// <summary>The tables of <c>content/game.json</c>.</summary>
    public sealed class GameFile
    {
        public required ObjectData Objects { get; set; }
        public required CommonIds Common { get; set; }
        public required GameTables Game { get; set; }
        public required PlayerData Player { get; set; }
        public required SortedDictionary<int, StartObject[]> StartObjects { get; set; }
    }

    public static void Write(GameContent content, PackBuilder pack)
    {
        pack.Add(Kinds, ToJson(content.Kinds));
        var index = new ScriptIndex();
        foreach (var s in content.Scripts)
        {
            if (s == null) continue;
            string file = ScriptFile(s.Id);
            pack.Add(file, Encoding.UTF8.GetBytes($"# script ${s.Id:X2}\n" + ScriptText.Disassemble(s.Bytes)));
            index.Scripts.Add(new ScriptEntry { Id = s.Id, File = file, Rules = s.Rules, ClassicAddress = s.ClassicAddress });
        }
        foreach (var p in content.Paths)
        {
            if (p == null) continue;
            string file = PathFile(p.Id);
            pack.Add(file, Encoding.UTF8.GetBytes($"# path ${p.Id:X2}\n" + ScriptText.DisassemblePath(p.Bytes)));
            index.Paths.Add(new PathEntry { Id = p.Id, File = file, ClassicAddress = p.ClassicAddress });
        }
        pack.Add(Scripts, ToJson(index));
        pack.Add(Game, ToJson(new GameFile
        {
            Objects = content.Objects, Common = content.Common, Game = content.Game, Player = content.Player,
            StartObjects = new(content.StartObjects),
        }));
        foreach (var screen in content.Screens)
            if (screen != null) pack.Add(ScreenPath(screen.Number), ToJson(screen));
        SceneFiles.Write(content, pack);
        pack.Counts["kinds"] = content.Kinds.Length;
        pack.Counts["scripts"] = index.Scripts.Count;
        pack.Counts["paths"] = index.Paths.Count;
    }

    /// <summary>
    /// A fingerprint of the files the content is loaded from (each file's hash in the top-most pack that has it): the
    /// content files and the levels' files. It changes when a layer edits content (the game then starts again, F10).
    /// </summary>
    /// <remarks>
    /// The restart points (<see cref="Checkpoints"/>) are left out: they matter only with the checkpoints rule, and a
    /// save of such a game adds <see cref="CheckpointSignature"/> (so saves made without it load across a new base pack).
    /// The files of N20 (<see cref="IsSceneFile"/>) count only in a layer: the base pack's always hold the original's data,
    /// which was raw <c>classic/</c> files before, so saves made before N20 still load.
    /// </remarks>
    public static string Signature(PackStack stack)
    {
        // Every pack counts (additions add up across layers), with each content or level file it holds.
        return string.Join(";", stack.TopDown.SelectMany(p => p.Manifest.Files
            .Where(f => f.Key != Checkpoints && (p != stack.Base || !IsSceneFile(f.Key)))
            .Where(f => f.Key.StartsWith("content/", StringComparison.Ordinal) || (f.Key.StartsWith("levels/", StringComparison.Ordinal) && !f.Key.EndsWith(".png", StringComparison.Ordinal)))
            .OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => $"{p.Directory}|{f.Key}={f.Value}")));
    }

    /// <summary>The content files N20 made from the raw <c>classic/</c> data: screen jobs, colours, texts, demos, scenes, sound.</summary>
    public static bool IsSceneFile(string path) => ScenePaths.Any(f => path == f) || path.StartsWith("content/sounds/", StringComparison.Ordinal);

    private static readonly string[] ScenePaths =
    [
        "content/screen-jobs.txt", "content/colours.json", "content/messages.txt", "content/demos.txt",
        "content/scenes.json", "content/contest.json", "content/minigame.json", "content/sound.json",
    ];

    /// <summary>The restart points' file as the stack has it (pack and hash), or "none".</summary>
    public static string CheckpointSignature(PackStack stack) =>
        stack.Owner(Checkpoints) is { } owner ? $"{owner.Directory}|{Checkpoints}={owner.Manifest.Files[Checkpoints]}" : "none";

    /// <summary>The signature a save records: the content's, with the restart points when the game uses them.</summary>
    public static string SaveSignature(string content, string checkpoints, bool usesCheckpoints) =>
        usesCheckpoints ? $"{content};checkpoints:{checkpoints}" : content;

    /// <summary>True when the stack holds game content (packs made before N7 step 6 do not).</summary>
    public static bool Has(PackStack stack) => stack.Has(Kinds);

    /// <summary>Loads the game content from a stack of packs (each file from the top-most pack that has it).</summary>
    /// <remarks><paramref name="notes"/> collects what the loader adjusted (level objects moved to the nearest 8 px step).</remarks>
    public static GameContent Load(PackStack stack, List<string>? notes = null)
    {
        string Text(string path) => File.ReadAllText((stack.Owner(path) ?? throw new FileNotFoundException($"No pack holds {path}.")).PathOf(path));
        T Read<T>(string path) => JsonSerializer.Deserialize<T>(Text(path), Json) ?? throw new InvalidDataException($"{path} is empty.");

        var kinds = Read<KindDef[]>(Kinds);
        for (int k = 0; k < kinds.Length; k++)
            if (kinds[k].Id != k) throw new InvalidDataException($"{Kinds}: entry {k} has id {kinds[k].Id}.");

        var index = Read<ScriptIndex>(Scripts);
        var scripts = new ScriptDef?[0x100];
        foreach (var e in index.Scripts)
            scripts[e.Id] = new ScriptDef { Id = e.Id, Bytes = Assemble(e.File, Text(e.File), t => stack.Owner(e.File) == stack.Base ? ScriptText.Assemble(t) : AssembleNew(t)), ClassicAddress = e.ClassicAddress, Rules = e.Rules };
        var paths = new PathDef?[0x80];
        foreach (var e in index.Paths)
            paths[e.Id] = new PathDef { Id = e.Id, Bytes = Assemble(e.File, Text(e.File), ScriptText.AssemblePath), ClassicAddress = e.ClassicAddress };

        var game = Read<GameFile>(Game);
        var screens = new ScreenDef?[0x20];
        for (int n = 0; n < screens.Length; n++)
            if (stack.Has(ScreenPath(n))) screens[n] = Read<ScreenDef>(ScreenPath(n));

        // New content (step 9): every pack's additions, base first.
        var pictureNames = new Dictionary<int, string>();
        var names = new Dictionary<string, (char Type, int Id)>(StringComparer.Ordinal);
        var additions = stack.TopDown.Reverse().Where(p => p.Has(ContentAdditions.File))
            .Select(p => (Pack: p, Add: JsonSerializer.Deserialize<ContentAdditions>(File.ReadAllText(p.PathOf(ContentAdditions.File)), Json)
                ?? throw new InvalidDataException($"{p.Directory}: {ContentAdditions.File} is empty.")))
            .ToList();
        if (additions.Count > 0) kinds = AddContent(additions, kinds, scripts, pictureNames, names);

        // Levels edited in Tiled (step 8): each level's map (blocks and objects) is applied onto its screen, with the
        // additions' placements. The base pack's own maps give back exactly the original's bytes.
        var levelFiles = new Dictionary<int, LevelFile>();
        for (int level = 1; level <= 15; level++)
        {
            string path = AssetPack.LevelPath(level);
            if (!stack.Has(path)) continue;
            var file = JsonSerializer.Deserialize<LevelFile>(Text(path), PackJson.Options) ?? throw new InvalidDataException($"{path} is empty.");
            levelFiles[level] = file;
            if (!stack.Has(file.Map) || screens.ElementAtOrDefault(file.Screen) is not { } screen) continue;
            string tmj = Text(file.Map);
            var (columns, rows, blocks) = TiledMap.Read(tmj);
            var objects = TiledObjects.Read(tmj);
            foreach (var (_, add) in additions)
                foreach (var p in add.Placements.Where(p => p.Level == level))
                    objects.Add(new TiledObject(p.X, p.Y, -1, null) { KindName = p.Kind.ValueKind == JsonValueKind.String ? p.Kind.GetString() : null, KindNumber = p.Kind.ValueKind == JsonValueKind.Number ? p.Kind.GetInt32() : null });
            objects = [.. objects.Select(o => o.KindName == null && o.KindNumber == null ? o : o with { Kind = o.KindNumber ?? KindByName(names, o.KindName!, $"level {level}") })];
            screens[file.Screen] = LevelEdits.Apply(screen, file, columns, rows, blocks, objects, notes);
        }

        return new GameContent
        {
            Kinds = kinds, Scripts = scripts, Paths = paths, Screens = screens,
            Objects = game.Objects, Common = game.Common, Game = game.Game, Player = game.Player,
            StartObjects = new Dictionary<int, StartObject[]>(game.StartObjects),
            PictureNames = pictureNames,
            Jobs = SceneFiles.LoadJobs(stack), Colours = SceneFiles.LoadColours(stack), Messages = SceneFiles.LoadMessages(stack), Demos = SceneFiles.LoadDemos(stack), Scenes = SceneFiles.LoadScenes(stack),
            Contest = SceneFiles.LoadContest(stack), Minigame = SceneFiles.LoadMinigame(stack), Sound = SceneFiles.LoadSound(stack),
            Checkpoints = stack.Has(Checkpoints) ? LoadCheckpoints(stack, Read<CheckpointsFile>(Checkpoints), levelFiles, notes) : [],
        };
    }

    /// <summary>
    /// The restart points, checked against the levels (N13, decision 0012). A level whose map comes from a pack above
    /// the one holding the restart points (edited after them) keeps none: its points may stand in a wall now. Points
    /// are ordered as the level reaches them (part, then camera X up or, in the vertical level, camera Y down).
    /// </summary>
    private static List<CheckpointDef> LoadCheckpoints(PackStack stack, CheckpointsFile file, Dictionary<int, LevelFile> levels, List<string>? notes)
    {
        var top = stack.TopDown.ToList();
        int pointsAt = top.IndexOf(stack.Owner(Checkpoints)!);
        var list = new List<CheckpointDef>();
        foreach (var c in file.Checkpoints)
        {
            string where = $"{Checkpoints}: level {c.Level}";
            if (!levels.TryGetValue(c.Level, out var level) || c.Level is < 1 or > 14) throw new InvalidDataException($"{where}: no such level");
            if (c.Part is < 0 or > 1) throw new InvalidDataException($"{where}: part {c.Part} (0 = the level's map, 1 = behind its area change)");
            if (c.Part == 1 && c.Level != 9) throw new InvalidDataException($"{where}: only level 9 has a part behind an area change");
            if (c.DropX != 0 && c.DropX is < 16 or > 240) throw new InvalidDataException($"{where}: drop x {c.DropX} is outside 16-240");
            if (c.DropY != 0 && c.DropY is < 8 or > 200) throw new InvalidDataException($"{where}: drop y {c.DropY} is outside 8-200");
            if (level.Vertical && c.Camera % 240 != 0) throw new InvalidDataException($"{where}: camera Y {c.Camera} is not a whole page (a multiple of 240)");
            // The vertical level: 8 block rows (256 px) a page in the map, 240 px shown; its camera counts pages of 240.
            int last = c.Part == 1 ? 0 : level.Vertical ? (level.Rows / 8 - 1) * 240 : (level.Columns - 8) * 32;
            if (c.Camera < 0 || (c.Part == 0 && c.Camera > last)) throw new InvalidDataException($"{where}: camera {c.Camera} is outside 0-{last}");
            int mapAt = top.IndexOf(stack.Owner(level.Map) ?? stack.Owner(AssetPack.LevelPath(c.Level))!);
            if (mapAt < pointsAt)
            {
                notes?.Add($"level {c.Level}: its map was edited after the restart points, so it has none (a layer can bring its own {Checkpoints})");
                continue;
            }
            list.Add(c);
        }
        return [.. list.OrderBy(c => c.Level).ThenBy(c => c.Part).ThenBy(c => levels[c.Level].Vertical ? -c.Camera : c.Camera)];
    }

    private static int KindByName(Dictionary<string, (char Type, int Id)> names, string name, string where) =>
        names.TryGetValue(name, out var n) && n.Type == 'k' ? n.Id : throw new InvalidDataException($"{where}: no kind named {name}");

    /// <summary>Gives the additions' pictures, scripts and kinds their numbers, then builds them (see <see cref="ContentAdditions"/>).</summary>
    private static KindDef[] AddContent(List<(AssetPack Pack, ContentAdditions Add)> additions, KindDef[] kinds, ScriptDef?[] scripts,
        Dictionary<int, string> pictureNames, Dictionary<string, (char Type, int Id)> names)
    {
        int nextKind = kinds.Length, nextScript = Array.FindLastIndex(scripts, s => s != null) + 1, nextPicture = 0x100;
        void Name(string name, char type, int id, string pack)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Contains(' ')) throw new InvalidDataException($"{pack}: bad name \"{name}\"");
            if (!names.TryAdd(name, (type, id))) throw new InvalidDataException($"{pack}: the name {name} is used twice");
        }
        foreach (var (pack, add) in additions)
        {
            foreach (var p in add.Pictures)
            {
                Name(p.Name, 'p', nextPicture, pack.Directory);
                pictureNames[nextPicture] = p.Name;
                nextPicture += 4;
            }
            foreach (var s in add.Scripts)
            {
                if (nextScript > 0xFE) throw new InvalidDataException($"{pack.Directory}: no free script number for {s.Name} (the last is $FE)");
                Name(s.Name, 's', nextScript++, pack.Directory);
            }
            foreach (var k in add.Kinds)
            {
                if (nextKind > 0xFF) throw new InvalidDataException($"{pack.Directory}: no free kind number for {k.Name} (the last is $FF)");
                Name(k.Name, 'k', nextKind++, pack.Directory);
            }
        }

        // In script text a name gives its number; a picture name (group, or group.n) the number inside its page.
        int? Resolve(string word)
        {
            int dot = word.LastIndexOf('.');
            if (names.TryGetValue(word, out var n)) return n.Type == 'p' ? n.Id & 0xFF : n.Id;
            if (dot > 0 && int.TryParse(word[(dot + 1)..], out int sub) && sub is >= 0 and < 4
                && names.TryGetValue(word[..dot], out var g) && g.Type == 'p') return (g.Id + sub) & 0xFF;
            return null;
        }
        int Ref(JsonElement e, char type, string what)
        {
            if (e.ValueKind == JsonValueKind.Number) return e.GetInt32();
            string name = e.ValueKind == JsonValueKind.String ? e.GetString()! : throw new InvalidDataException($"{what}: a number or a name is needed");
            if (names.TryGetValue(name, out var n) && n.Type == type) return n.Id;
            int dot = name.LastIndexOf('.');
            if (type == 'p' && dot > 0 && int.TryParse(name[(dot + 1)..], out int sub) && sub is >= 0 and < 4 && names.TryGetValue(name[..dot], out var g) && g.Type == 'p')
                return g.Id + sub;
            throw new InvalidDataException($"{what}: no {(type == 'k' ? "kind" : type == 's' ? "script" : "picture")} named {name}");
        }

        var list = kinds.ToList();
        foreach (var (pack, add) in additions)
        {
            foreach (var s in add.Scripts)
            {
                if (!pack.Has(s.File)) throw new InvalidDataException($"{pack.Directory}: script {s.Name}: {s.File} is not in the pack");
                int id = names[s.Name].Id;
                scripts[id] = new ScriptDef { Id = id, Name = s.Name, Bytes = Assemble(s.File, File.ReadAllText(pack.PathOf(s.File)), t => AssembleNew(t, Resolve)), Rules = s.Rules };
            }
            foreach (var k in add.Kinds)
            {
                string what = $"{pack.Directory}: kind {k.Name}";
                list.Add(new KindDef
                {
                    Id = names[k.Name].Id, Name = k.Name,
                    StartScript = Ref(k.StartScript, 's', what), DefeatScript = Ref(k.DefeatScript, 's', what), Picture = Ref(k.Picture, 'p', what),
                    DropKind = k.DropKind is { } d ? Ref(d, 'k', what) : null, PartnerKind = k.PartnerKind is { } q ? Ref(q, 'k', what) : null,
                    Score = k.Score, Properties = k.Properties, Animation = k.Animation, Toughness = k.Toughness,
                    HalfWidth = k.HalfWidth, Height = k.Height, TopHalfWidth = k.TopHalfWidth,
                    Nearby = k.Nearby, NearbyX = k.NearbyX, NearbyY = k.NearbyY, Rules = k.Rules,
                });
            }
        }
        return [.. list];
    }

    /// <summary>A layer's script: one that runs on past its last command would stop the game when an object gets there.</summary>
    private static byte[] AssembleNew(string text, Func<string, int?>? names = null)
    {
        var bytes = ScriptText.Assemble(text, names);
        return ScriptText.RunsOff(bytes) < 0 ? bytes
            : throw new FormatException("the script runs on past its end; it must close with restart, start-over, vanish, emit or goto.");
    }

    private static byte[] Assemble(string file, string text, Func<string, byte[]> assemble)
    {
        try { return assemble(text); }
        catch (FormatException e) { throw new InvalidDataException($"{file}: {e.Message}", e); }
    }

    private static byte[] ToJson<T>(T value) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Json) + "\n");
}

/// <summary>Byte arrays in content JSON: short ones (tables) as number lists, long ones (map windows) as base64; both read back.</summary>
public sealed class ContentBytesConverter : JsonConverter<byte[]>
{
    public const int ListUpTo = 64;

    public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return reader.GetBytesFromBase64();
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected a list of bytes or base64.");
        var bytes = new List<byte>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) bytes.Add(reader.GetByte());
        return bytes.ToArray();
    }

    public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options)
    {
        if (value.Length > ListUpTo)
        {
            writer.WriteBase64StringValue(value);
            return;
        }
        writer.WriteStartArray();
        foreach (byte b in value) writer.WriteNumberValue(b);
        writer.WriteEndArray();
    }
}

/// <summary>
/// New content in a layer (N7 step 9): <c>content/additions.json</c>. Every pack of the stack that has one adds to the
/// content, base first, layers in order. Names identify new content (<c>enemy.hopper</c>); numbers are given at load,
/// in that order: kinds from the first free kind number ($BE in the original, up to $FF), scripts from the first free
/// script number (up to $FE), picture groups of four from $100. Kind and script numbers stay bytes because the
/// original's formats store them in bytes (level lists, script arguments).
/// </summary>
public sealed class ContentAdditions
{
    public const string File = "content/additions.json";

    /// <summary>Picture groups: each name gets four pictures, shown with the pack images <c>name.0</c>-<c>name.3</c>.</summary>
    public List<PictureAddition> Pictures { get; set; } = [];
    public List<ScriptAddition> Scripts { get; set; } = [];
    public List<KindAddition> Kinds { get; set; } = [];
    /// <summary>Objects placed in levels on top of their Tiled maps (a free trigger column each).</summary>
    public List<Placement> Placements { get; set; } = [];

    public sealed class PictureAddition
    {
        public string Name { get; set; } = "";
    }

    public sealed class ScriptAddition
    {
        public string Name { get; set; } = "";
        /// <summary>The script's text file in the same pack.</summary>
        public string File { get; set; } = "";
        public ScriptRules Rules { get; set; }
    }

    /// <summary>A kind: the fields of <see cref="KindDef"/>; scripts, picture, drop and partner as a number or a name.</summary>
    public sealed class KindAddition
    {
        public string Name { get; set; } = "";
        public JsonElement StartScript { get; set; }
        public JsonElement DefeatScript { get; set; }
        public JsonElement Picture { get; set; }
        public JsonElement? DropKind { get; set; }
        public JsonElement? PartnerKind { get; set; }
        public byte Score { get; set; }
        public byte Properties { get; set; }
        public byte Animation { get; set; } = 0xFF;
        public byte Toughness { get; set; }
        public byte HalfWidth { get; set; }
        public byte Height { get; set; }
        public byte TopHalfWidth { get; set; }
        public byte Nearby { get; set; }
        public byte NearbyX { get; set; }
        public byte NearbyY { get; set; }
        public KindRules Rules { get; set; }
    }

    /// <summary>An object placed in a level: position as in the Tiled map (<see cref="LevelEdits"/>), kind by number or name.</summary>
    public sealed class Placement
    {
        public int Level { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public JsonElement Kind { get; set; }
    }
}
