using YoNoid.Core.Content;

namespace YoNoid.Assets.Pack;

/// <summary>
/// The original's data that is not readable content yet (decision 0007, item 8), as raw files of the generated pack:
/// <c>classic/prgN.bin</c> (the 8 program banks of 16 KB) and <c>classic/chr.bin</c> (all graphics). Made by the
/// converter from the user's ROM; like the rest of the generated pack, never committed.
/// </summary>
public static class ClassicFiles
{
    public const string Chr = "classic/chr.bin";
    public static string Program(int bank) => $"classic/prg{bank}.bin";

    public static void Write(ClassicData data, PackBuilder pack)
    {
        for (int b = 0; b < ClassicData.BankCount; b++) pack.Add(Program(b), data.ProgramBank(b));
        pack.Add(Chr, data.Chr);
    }

    public static bool Has(PackStack stack) => stack.Has(Chr) && Enumerable.Range(0, ClassicData.BankCount).All(b => stack.Has(Program(b)));

    public static ClassicData Load(PackStack stack)
    {
        byte[] Read(string path) => File.ReadAllBytes((stack.Owner(path) ?? throw new FileNotFoundException($"No pack holds {path}.")).PathOf(path));
        return new ClassicData([.. Enumerable.Range(0, ClassicData.BankCount).Select(b => Read(Program(b)))], Read(Chr));
    }
}
