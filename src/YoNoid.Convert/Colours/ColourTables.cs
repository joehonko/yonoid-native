namespace YoNoid.Converter.Colours;

/// <summary>
/// The colour tables of the "modernised sprite colours" (N8 step 7, decided with the user from the step 7a sample):
/// one per character, the player first, then the enemies in order of appearance. Shades are slot x 4 + value of the
/// frame images; pictures not listed (items, effects) keep the original colours. Each table's colours were approved
/// by the user; keep the approved level of difference from the original (brighter, parts told apart) for new ones.
/// </summary>
public static class ColourTables
{
    /// <summary>The table that colours a frame (the first that covers it), or null; <paramref name="spriteBank"/> gives a level's sprite bank.</summary>
    public static ColourTable? For(YoNoid.Assets.Pack.FrameKey key, Func<int, int> spriteBank, IReadOnlyList<ColourTable>? tables = null) =>
        (tables ?? All).FirstOrDefault(t => t.Covers(key, spriteBank));

    /// <summary>A level's sprite bank from the base pack's level files (-1 for a level it does not hold).</summary>
    public static Func<int, int> SpriteBanks(YoNoid.Assets.Pack.AssetPack basePack)
    {
        var banks = basePack.LevelNumbers.ToDictionary(n => n, n => basePack.LoadLevelFile(n).SpriteBank);
        return level => banks.GetValueOrDefault(level, -1);
    }

    public static IReadOnlyList<ColourTable> All { get; } =
    [
        new("noid skateboard", 3, Skateboard, [.. NoidBody(0), .. YoyoRules], Face(0)),
        // Levels 8 and 14: hanging from a propeller (rotor and pole above the head, the motor behind him in slot 1).
        new("noid propeller", 8, ["ls06.c*", "ls06.d*"], Propeller, Face(0.12)),
        new("noid propeller 14", 14, ["ls0c.c0", "ls0c.c1", "ls0c.c2", "ls0c.c3", "ls0c.c4", "ls0c.c5", "ls0c.c6", "ls0c.d*"], Propeller, Face(0.12)),
        // Level 4: on the pogo stick (N9, user 2026-10-24: these were left out; in level 4's bank fx.0b 0f 1b 1f are pogo
        // poses too, so this table comes before his walking one). In all of them the stick starts at pixel row 41 whatever
        // the picture's height; Noid above it (his hands low beside him: no sneakers, his body counted down to 80%); the yo-yo
        // he throws there has pictures of its own (fx.70-72, red in slot 0).
        new("noid pogo", 4, ["ls02.c4", "ls02.c5", "ls02.d4", "ls02.d5", "fx.0b", "fx.0f", "fx.1b", "fx.1f"], [.. PogoRules(41), .. NoidBody(0, 0.8)], Face(0.2, 0.57), levels: [4]),
        // N17: in level 7 the circus curtain is the original's suit red (contrast survey); a cooler, brighter suit there.
        // Level 6 shares level 7's sprite bank, so it gets this suit too.
        new("noid circus", 7, Walking, [.. NoidBody(0, suit: 0xF82848), .. YoyoRules], Face(0), levels: [7]),
        new("noid", 1, Walking, [.. NoidBody(0), .. YoyoRules], Face(0)),
        new("yo-yo pogo", 4, ["fx.70", "fx.71", "fx.72"],
        [
            new(1, "yoyo light", 0xD8ECFF, Flat: true),
            new(2, "yoyo", 0x2E6CD8),
            new(3, "yoyo edge", 0x0E1E40, Flat: true),
        ], levels: [4]),
        // The thrown yo-yo, to match the one in his hand.
        new("yo-yo", 1, ["fx.20", "fx.21", "fx.54", "fx.55"], YoyoRules),
        // fx.68-6b take their pieces from the level's sprite bank: the sailor in levels 1 and 9 (bank 25), other characters elsewhere.
        new("harpoon sailor", 1, ["fx.68", "fx.69", "fx.6a", "fx.6b"],
        [
            // Purple (14): cap at the top, cheeks (small spots on the face), shoes at the bottom, shirt between.
            new(14, "cheeks", 0xF08C86, p => p.BlobSize <= 3 && !p.BlobTouchesEmpty),
            new(14, "cap", 0x5C3AA8, p => p.Row < 0.3),
            new(14, "shoes", 0x4A2C3A, p => p.Row > 0.82),
            new(14, "shirt", 0x9C6ADC),
            // Tan (13): skin, trousers below the waist.
            new(13, "trousers", 0xC9A060, p => p.Row > 0.6),
            new(13, "skin", 0xF4C49A),
            // Black (15): the harpoon (long thin line: wooden shaft, steel tip outside the body), else outline.
            // Near-black steel, flat, like the original black point: a mid grey blended with the brown walls and silver with
            // the white and blue sea (user, 2026-10-18); only a dark point reads on all of level 1.
            new(15, "tip", 0x141A26, p => p.OutsideBody && p.InHarpoonBand, Flat: true),
            new(15, "shaft", 0x7A4A24, p => p.InLongRun),
            new(15, "eyes", 0x24182C, p => !p.BlobTouchesEmpty, Flat: true),
            new(15, "outline", 0x1C1424, Flat: true),
        ], levels: [1]),
        // Kind 157, the grey creature on the docks (the original's plain grey made a warm grey-brown, lighter muzzle and
        // belly, pink feet).
        new("dock creature", 1, ["ls00.9c", "ls00.9d", "ls00.9e", "ls00.9f"],
        [
            new(5, "feet", 0xF2B4AA, p => p.Row > 0.85),
            new(5, "eye whites", 0xFFFFFF, p => p.Touches(n => n.Value == 7 && !n.BlobTouchesEmpty) && p.Row < 0.75, Flat: true),
            new(5, "muzzle", 0xEADCCB),
            new(6, "fur", 0x9C8878),
            new(7, "eyes", 0x161018, p => !p.BlobTouchesEmpty, Flat: true),
            new(7, "outline", 0x2C2026, Flat: true),
        ], levels: [1]),
        new("seagull", 1, ["ls00.a0", "ls00.a1", "ls00.a2", "ls00.a3"],
        [
            new(9, "feathers", 0xF6F6F0),
            new(10, "wing", 0x7A90AE),
            new(11, "eye", 0x101418, p => !p.BlobTouchesEmpty, Flat: true),
            new(11, "outline", 0x222A36, Flat: true),
        ], levels: [1]),

        // ---- N9 batch 1: levels 2 and 3. A set's pictures change with the sprite bank like the fixed ones (ls00.9c is
        // the dock creature in level 1, something else in level 2), so every table from here on names its levels.
        // Many characters here are one light colour and white: their parts are told apart by segments (the areas
        // between the outlines), placed by their box in the drawn area.

        // Level 2 (ice): hockey player (kind 89), a polar bear in red; slot 3 white (13), ice blue (14), black (15). Walking with the stick
        // up (94-97), swinging (98-9b).
        new("hockey player", 2, ["ls00.94", "ls00.95", "ls00.96", "ls00.97", "ls00.98", "ls00.99", "ls00.9a", "ls00.9b"],
        [
            // The stick: the long narrow area from the top, beside the head.
            .. Two("stick", 0xD8A060, 0xA8703C, p => p.SegmentTop < 0.1 && p.SegmentRight - p.SegmentLeft < 0.28),
            .. Two("helmet", 0xE8343A, 0xB0202C, p => p.InAnchor),
            // Teeth and highlights: tiny areas.
            new(13, "teeth", 0xFFFFFF, p => p.SegmentSize <= 4, Flat: true),
            new(14, "teeth shade", 0xD4DCE8, p => p.SegmentSize <= 4, Flat: true),
            // The face: areas under the helmet (either facing), down to the chin; a polar bear, white fur (user, 2026-10-23).
            .. Two("face", 0xFAF8F2, 0xCCD4E0, p => p.SegmentUnderAnchor && p.SegmentTop <= 0.40 && p.SegmentBottom <= 0.52),
            .. Two("jersey", 0xE8343A, 0xC8242E, p => p.SegmentTop >= 0.38 && p.SegmentBottom <= 0.68 && p.SegmentSize >= 40),
            // Paws: white fur like the face, so the wooden stick shows where he holds it (user, 2026-10-24).
            .. Two("paws", 0xFAF8F2, 0xCCD4E0, p => p.SegmentBottom <= 0.68),
            .. Two("trousers", 0x34489C, 0x24346E, p => p.SegmentTop >= 0.6 && p.SegmentBottom <= 0.9 && p.SegmentSize >= 60),
            // Below the trousers each skate is a boot (mostly ice blue) and a blade (mostly white) of its own; the kicked-back
            // foot sits higher than the standing one, so they are told apart by shade, not by row (user, 2026-10-24).
            .. Two("blades", 0xE4ECF6, 0xA8B6C8, p => p.SegmentMain == 13),
            .. Two("boots", 0x3A3A44, 0x26262E),
            new(15, "lines", 0x14141E, Flat: true),
        ], p => p.SegmentTop < 0.15 && p.SegmentRight - p.SegmentLeft >= 0.28, levels: [2], anchorBySegment: true),
        // Kind 87, the eskimo: slot 2 white (9), orange (10), black (11). The parka is one big area (hood, coat,
        // boots); the fur rim, the face and the mittens are areas of their own.
        new("eskimo", 2, ["ls00.88", "ls00.89", "ls00.8a", "ls00.8b"],
        [
            new(9, "boots", 0x5A3A2A, p => p.SegmentSize >= 100 && p.Row > 0.86),
            new(10, "boots", 0x5A3A2A, p => p.SegmentSize >= 100 && p.Row > 0.86),
            .. Two("parka", 0xF4A050, 0xD86A22, light: 9, dark: 10, when: p => p.SegmentSize >= 100),
            .. Two("mittens", 0x7A4A2E, 0x5A341E, light: 9, dark: 10, when: p => p.SegmentSize <= 8),
            // The fur rim around the face: the area that reaches furthest up of the inner ones.
            .. Two("fur", 0xF6EEDC, 0xC8B08A, light: 9, dark: 10, when: p => p.SegmentTop < 0.17),
            .. Two("face", 0xF4C8A0, 0xD8946A, light: 9, dark: 10),
            new(11, "lines", 0x24140E, Flat: true),
        ], levels: [2]),
        // Kind 156 in levels 2 and 3 (fx.68-6b with banks 29 and 26, the same drawing): a hooded bandit holding two
        // blades across his belt.
        new("ice bandit", 2, ["fx.68", "fx.69", "fx.6a", "fx.6b"],
        [
            .. Two("blades", 0xEEF4FA, 0xA4B4C8, p => p.SegmentTop >= 0.54 && p.SegmentBottom <= 0.69),
            .. Two("hood", 0x4A4AA8, 0x30307A, p => p.SegmentTop < 0.1 || (p.SegmentTop < 0.33 && p.SegmentSize <= 6)),
            .. Two("coat", 0x5C6CC8, 0x3E4A9A, p => p.SegmentSize >= 30 && p.SegmentTop >= 0.35 && p.SegmentBottom <= 0.6),
            .. Two("face", 0xF4C8A0, 0xD8946A, p => p.SegmentTop >= 0.28 && p.SegmentBottom <= 0.53),
            .. Two("trousers", 0x6E7890, 0x4C5468, p => p.SegmentTop >= 0.69 && p.SegmentBottom < 0.92),
            .. Two("boots", 0x5A3A2A, 0x3E281C, p => p.SegmentTop >= 0.85),
            .. Two("coat", 0x5C6CC8, 0x3E4A9A),
            new(15, "lines", 0x14141E, Flat: true),
        ], levels: [2, 3]),
        // Level 2's ice: icicles hanging from a block (84, 148, 149; a little rock in slot 1), the ice boulder (85), ice
        // cubes (86, 90, 91); snow mounds (98).
        new("ice", 2, ["ls00.80", "ls00.82", "ls00.84", "ls00.8c", "ls00.8e"],
        [
            new(13, "ice light", 0xF2FCFF),
            new(14, "ice", 0x7EC8F2),
            new(15, "ice lines", 0x123458, Flat: true),
            new(5, "rock light", 0xC8D4E0),
            new(6, "rock", 0x7A8898),
            new(7, "rock lines", 0x1C2430, Flat: true),
        ], levels: [2]),
        new("snow", 2, ["ls00.90", "ls00.92"],
        [
            new(13, "snow", 0xFFFFFF),
            new(14, "snow shade", 0xB4CCEC),
            new(15, "snow lines", 0x2A3C5C, Flat: true),
        ], levels: [2]),

        // Level 3: kind 33, a white bird carrying a round sack; slot 1 white (5), pale yellow (6), black (7).
        new("stork", 3, ["ls02.a4", "ls02.a5", "ls02.a6", "ls02.a7"],
        [
            new(6, "feet", 0xF08A30, p => p.SegmentTop > 0.5 && p.SegmentLeft > 0.75),
            new(6, "sack", 0xD8B06A, p => p.Column < 0.5 && p.Row > 0.2),
            new(5, "sack light", 0xF2DCA8, p => p.Column < 0.5 && p.Row > 0.25 && p.Touches(n => n.Value == 6 && n.Column < 0.5)),
            new(6, "feather shade", 0xB4C0D4),
            new(5, "feathers", 0xFFFFFF),
            new(7, "eye", 0x101018, p => !p.BlobTouchesEmpty, Flat: true),
            new(7, "lines", 0x1C1C2A, Flat: true),
        ], levels: [3]),
        // Kind 34, a red devil clown on a unicycle with a striped pole; slot 3 white (13), red (14), black (15).
        new("unicycle clown", 3, ["ls02.94", "ls02.95", "ls02.96", "ls02.97"],
        [
            new(14, "hat", 0x3C5CD8, p => p.SegmentBottom <= 0.2),
            new(13, "pompom", 0xFFD84A, p => p.SegmentBottom <= 0.15 && p.SegmentLeft > 0.8),
            new(13, "wheel", 0xD0D8E4, p => p.Row >= 0.66),
            new(13, "pole white", 0xFFFFFF, p => p.SegmentTop >= 0.38 && p.SegmentBottom <= 0.42 && p.SegmentLeft < 0.4),
            new(14, "pole red", 0xE8343A, p => p.SegmentTop >= 0.38 && p.SegmentBottom <= 0.42 && p.SegmentLeft < 0.4),
            new(14, "nose", 0xFF3A30, p => p.SegmentBottom <= 0.25 && p.SegmentRight < 0.45),
            new(14, "mouth", 0xB01428, p => p.SegmentTop < 0.25 && p.SegmentBottom <= 0.36 && p.SegmentRight < 0.7),
            new(13, "face", 0xFFF8EE, p => p.SegmentTop < 0.3 && p.SegmentRight < 0.7),
            new(13, "gloves", 0xFFFFFF),
            new(14, "devil", 0xE02A2A),
            new(15, "lines", 0x1A0A10, Flat: true),
        ], levels: [3]),
        // Kind 26, a football player with a propeller cap; slot 2 skin (9), purple (10), black (11).
        new("football player", 3, ["ls02.88", "ls02.89", "ls02.8a", "ls02.8b"],
        [
            // Crouching: helmet, face, big shoulder pads, an arm across the front, purple legs.
            .. Two("propeller", 0xFFE070, 0xF0B020, light: 9, dark: 10, when: p => p.SegmentBottom < 0.2),
            .. Two("helmet", 0xFFF0A8, 0xE8B830, light: 9, dark: 10, when: p => p.SegmentMain == 10 && p.SegmentBottom <= 0.36 && p.SegmentSize >= 6),
            new(9, "highlight", 0xB898F8, p => p.SegmentMain == 10),
            new(9, "skin", 0xF4C49A),
            new(10, "legs", 0x5C2CB8, p => p.SegmentTop >= 0.7),
            new(10, "jersey", 0x7B3FE4),
            new(11, "lines", 0x1A1028, Flat: true),
        ], levels: [3]),
        // Kind 27, his football (the spark and the smoke cloud after it are effects and keep their colours).
        new("football", 3, ["ls02.8c", "ls02.8e"],
        [
            new(9, "laces", 0xFFFFFF, Flat: true),
            new(10, "leather", 0x9A5428),
            new(11, "lines", 0x24140C, Flat: true),
        ], levels: [3]),

        // ---- N9 batch 2: levels 4 to 6.
        // Level 4: kind 156 (fx.68-6b with bank 23), a girl with hair buns playing a horn; slot 3 pale yellow (13), pink
        // (14), black (15). The hair is solid black; the horn's bell is black at the left, its tube small pale areas.
        new("horn player", 4, ["fx.68", "fx.69", "fx.6a", "fx.6b"],
        [
            new(15, "horn bell", 0xB07A22, p => p.Column < 0.2 && p.Row >= 0.48 && p.Row <= 0.78),
            new(15, "hair", 0x3A2418, p => p.Row < 0.3),
            new(13, "horn", 0xF8D870, p => p.SegmentTop >= 0.55 && p.SegmentBottom <= 0.68 && p.SegmentSize <= 8),
            new(13, "skin", 0xF4C8A0),
            new(14, "shoes", 0x8A2A4A, p => p.SegmentTop >= 0.85),
            new(14, "dress", 0xE8407A),
            new(15, "lines", 0x1A1018, Flat: true),
        ], levels: [4]),
        // Kind 24, balloons (slot 2: highlight 9, balloon 10, string and outline 11).
        new("balloon", 4, ["ls02.80", "ls02.81", "ls02.82", "ls02.83"],
        [
            new(9, "shine", 0xFFE0E0, Flat: true),
            new(10, "balloon", 0xE82E3A),
            new(11, "string", 0x3A1014, Flat: true),
        ], levels: [4]),
        // Kind 17, a bust of an old man in a pith helmet, arms crossed, on a spring and a box (jack-in-the-box); slot 1
        // white (5), grey (6), black (7).
        new("jack-in-the-box", 4, ["ls02.c0", "ls02.c1", "ls02.c2"],
        [
            .. Two("box", 0xF05050, 0xA82030, light: 5, dark: 6, when: p => p.Row >= 0.64 && (p.Row < 0.68 || p.Row > 0.83)),
            .. Two("spring", 0xE4EAF2, 0x8A96A6, light: 5, dark: 6, when: p => p.Row >= 0.68),
            .. Two("helmet", 0xF0E0A8, 0xC0A060, light: 5, dark: 6, when: p => p.SegmentBottom <= 0.25),
            .. Two("face", 0xF4C8A0, 0xD49A70, light: 5, dark: 6, when: p => p.SegmentMain == 5 && p.SegmentBottom <= 0.34),
            new(5, "gloves", 0xFFFFFF, p => p.SegmentMain == 5),
            .. Two("coat", 0x8A9AE0, 0x3E4EA0, light: 5, dark: 6),
            new(7, "lines", 0x141420, Flat: true),
        ], levels: [4]),
        // Kind 155, the pogo stick standing alone (slot 0, Noid's: white, red, black), in the colours of the one he rides.
        new("pogo stick", 4, ["ls02.bc"], PogoRules(0), levels: [4]),
        // Kind 35, a bearded fire breather with a torch at the picture's edge (36 is his fireball); slot 2 skin (9),
        // salmon (10), black (11).
        new("fire breather", 4, ["ls02.ac", "ls02.ad", "ls02.ae", "ls02.af", "ls02.b0", "ls02.b1", "ls02.b2", "ls02.b3"],
        [
            .. Two("flame", 0xFFE060, 0xFF7A1E, light: 9, dark: 10, when: p => p.SegmentLeft <= 0.02 || p.SegmentRight >= 0.98),
            .. Two("hair", 0xE86040, 0xB8281C, light: 9, dark: 10, when: p => p.SegmentBottom <= 0.25),
            .. Two("trousers", 0x7A8CD8, 0x34489C, light: 9, dark: 10, when: p => p.SegmentTop >= 0.66 && p.SegmentSize >= 30),
            new(10, "vest", 0xD83A2A),
            new(9, "skin", 0xF4C49A),
            new(11, "lines", 0x1C0C08, Flat: true),
        ], levels: [4]),
        new("fireball", 4, ["ls02.b4", "ls02.b6"],
        [
            new(9, "fire light", 0xFFE468),
            new(10, "fire", 0xFF7A20),
            new(11, "fire edge", 0x7A1808, Flat: true),
        ], levels: [4]),
        // Kinds 153 and 154, half grapefruits to stand on: the cut face on top, the rind below.
        new("grapefruit", 4, ["ls02.b8", "ls02.ba"],
        [
            .. Two("flesh", 0xFFB4A8, 0xF0606E, light: 9, dark: 10, when: p => p.SegmentBottom <= 0.4),
            .. Two("rind", 0xFFD878, 0xF0A030, light: 9, dark: 10),
            new(11, "lines", 0x3A1A0C, Flat: true),
        ], levels: [4]),
        // Kind 41, springs (pistons; levels 4, 7, 9 and 13, the same drawing in their banks), and kind 25, the iron ball.
        new("springs", 4, ["fx.25", "fx.50"],
        [
            new(5, "steel light", 0xF0F4F8),
            new(6, "steel", 0x8C98A8),
            new(7, "steel lines", 0x1C2028, Flat: true),
        ], levels: [4, 7, 9, 13]),
        new("iron ball", 4, ["ls02.84"],
        [
            new(5, "iron light", 0xC8CCD4),
            new(6, "iron", 0x5E6670),
            new(7, "iron lines", 0x101216, Flat: true),
        ], levels: [4]),

        // Level 5 (the mine): slot 2 pale yellow (9), lilac (10), black (11); slot 3 orange (13), red (14), black (15).
        new("water drop", 5, ["ls04.88", "ls04.89"],
        [
            new(9, "water light", 0xA8D0F0),
            new(10, "water", 0x3C8CE0),
            new(11, "water edge", 0x0C2448, Flat: true),
        ], levels: [5]),
        // Kinds 65 and 138, jumping fish: a blue back, a yellow belly and fins.
        new("fish", 5, ["ls04.80", "ls04.81", "ls04.82", "ls04.c4", "ls04.c5", "ls04.c8", "ls04.c9", "ls04.ca", "ls04.cb"],
        [
            new(9, "belly", 0xFFE070),
            new(10, "back", 0x2F8FD8),
            new(11, "lines", 0x0C1A30, Flat: true),
        ], levels: [5]),
        // Kind 66, fire columns and drops.
        new("fire column", 5, ["ls04.84", "ls04.85", "ls04.86", "ls04.87"],
        [
            new(13, "fire light", 0xFFD040),
            new(14, "fire", 0xF04A18),
            new(15, "fire edge", 0x5A1004, Flat: true),
        ], levels: [5]),
        // Kind 70, a bucket (slot 2) with a grey rat in it (slot 1: white 5, grey 6, black 7).
        new("bucket rat", 5, ["ls04.9c", "ls04.9d", "ls04.9e", "ls04.9f"],
        [
            new(9, "bucket light", 0xE0E8F0),
            new(10, "bucket", 0x7A8CA8),
            new(11, "bucket lines", 0x141A24, Flat: true),
            new(5, "fur light", 0xE0D0C4),
            new(6, "fur", 0x8C7A6C),
            new(7, "rat lines", 0x1C1410, Flat: true),
        ], levels: [5]),
        // Kinds 71-73, hot-sauce bottles.
        new("hot sauce", 5, ["ls04.a0", "ls04.a2"],
        [
            new(13, "label", 0xF8B830),
            new(14, "sauce", 0xD01818),
            new(15, "glass lines", 0x2A0808, Flat: true),
        ], levels: [5]),
        // Kinds 68 and 168, a miner with a lamp on his helmet and a pickaxe (69 is the thrown pickaxe).
        new("miner", 5, ["ls04.8c", "ls04.8d", "ls04.8e", "ls04.8f", "ls04.90", "ls04.91"],
        [
            new(9, "lamp", 0xFFF4A8, p => p.SegmentBottom <= 0.2),
            new(9, "boots", 0x6A4428, p => p.SegmentTop >= 0.82),
            new(9, "skin", 0xF4C49A),
            new(10, "hard hat", 0xE8B818, p => p.SegmentBottom <= 0.22),
            new(10, "overalls", 0x3E60C0),
            new(11, "lines", 0x14100C, Flat: true),
        ], levels: [5]),
        new("pickaxe", 5, ["ls04.94", "ls04.95"],
        [
            new(13, "wood light", 0xD09858),
            new(14, "wood", 0x9A6030),
            new(15, "steel", 0x4A525E),
        ], levels: [5]),
        // Kinds 48 and 49, wooden crates.
        new("crate", 5, ["ls04.98", "ls04.99", "ls04.9a", "ls04.9b"],
        [
            new(13, "wood light", 0xE2A458),
            new(14, "wood", 0x94521E),
            new(15, "wood lines", 0x2A1408, Flat: true),
        ], levels: [5]),
        // Kind 156 (fx.68-6b with bank 28): a fireman, red helmet with a gold badge, tan coat, holding a hose.
        new("fireman", 5, ["fx.68", "fx.69", "fx.6a", "fx.6b"],
        [
            new(14, "helmet", 0xE02020, p => p.SegmentBottom <= 0.25),
            new(13, "badge", 0xF8D040, p => p.SegmentBottom <= 0.2),
            new(13, "hose", 0xD0D8E0, p => p.SegmentTop >= 0.58 && p.SegmentBottom <= 0.69 && p.SegmentSize <= 8),
            new(13, "skin", 0xF4C49A, p => p.SegmentBottom <= 0.7),
            new(13, "trousers", 0xD8A850),
            new(14, "boots", 0x2A2A30, p => p.SegmentTop >= 0.82),
            new(14, "coat", 0xB07A28),
            new(15, "lines", 0x1A0E08, Flat: true),
        ], levels: [5]),

        // Level 6: slot 1 white (5), grey (6), black (7); slot 2 white (9), tan (10), black (11); slot 3 light green (13),
        // green (14), black (15). The spark and the smoke (kind 57) and the door (28) keep their colours.
        new("grate", 6, ["ls04.a4", "ls04.a6"],
        [
            new(5, "steel light", 0xE4EAF0),
            new(6, "steel", 0x7C8898),
            new(7, "steel lines", 0x1C2028, Flat: true),
        ], levels: [6]),
        // Kinds 61 and 76, a round mouse; 78, an ant; 77, a little creature in a nappy.
        new("mouse", 6, ["ls04.a8", "ls04.a9", "ls04.aa", "ls04.ab"],
        [
            new(9, "muzzle", 0xFFF6EC),
            new(10, "fur", 0xC89868),
            new(11, "lines", 0x24160C, Flat: true),
        ], levels: [6]),
        new("ant", 6, ["ls04.b4", "ls04.b5", "ls04.b6", "ls04.b7"],
        [
            new(9, "light", 0xF2E2C8),
            new(10, "shell", 0xB07040),
            new(11, "lines", 0x24140A, Flat: true),
        ], levels: [6]),
        new("nappy creature", 6, ["ls04.ac", "ls04.ad"],
        [
            new(9, "nappy", 0xFFFFFF),
            new(10, "skin", 0xF2BE94),
            new(11, "lines", 0x24140C, Flat: true),
        ], levels: [6]),
        // Kind 82, a frog.
        new("frog", 6, ["ls04.b0", "ls04.b1", "ls04.b2", "ls04.b3"],
        [
            new(13, "belly", 0xB8F070),
            new(14, "skin", 0x2EA02E),
            new(15, "lines", 0x0C2008, Flat: true),
        ], levels: [6]),
        // Kinds 79 and 102, iron balls.
        new("iron ball 6", 6, ["ls04.b8", "ls04.ba"],
        [
            new(5, "iron light", 0xC8CCD4),
            new(6, "iron", 0x5E6670),
            new(7, "iron lines", 0x101216, Flat: true),
        ], levels: [6]),
        // Kind 156 in levels 6 and 7 (fx.68-6b with bank 31): a strongman with a cap and a dumbbell; the same colours in
        // both levels whatever their palettes.
        new("strongman", 6, ["fx.68", "fx.69", "fx.6a", "fx.6b"],
        [
            new(14, "cap", 0x2850B0, p => p.SegmentBottom <= 0.22),
            .. Two("weights", 0x9AA4B4, 0x4A5260, p => p.SegmentRight <= 0.22 || p.SegmentLeft >= 0.78),
            new(13, "bar", 0xD0D8E0, p => p.SegmentTop >= 0.58 && p.SegmentBottom <= 0.69 && p.SegmentSize <= 8),
            new(13, "skin", 0xF4C49A, p => p.SegmentBottom <= 0.7),
            new(13, "trousers", 0x3A4A7A),
            new(14, "shoes", 0x4A2E1E, p => p.SegmentTop >= 0.82),
            new(14, "shirt", 0xD83030),
            new(15, "lines", 0x140C0C, Flat: true),
        ], levels: [6, 7]),

        // ---- N9 batch 3: levels 7 to 9.
        // Level 7: slot 2 white (9), pink (10), black (11); slot 3 pale yellow (13), olive (14), black (15).
        // Kinds 97, 146 and 169, a pink horse with a saddle (facing left): a merry-go-round horse of the circus level (user,
        // 2026-10-24: keep it colourful): a white coat, a hot-pink mane and tail (the small pink areas), a red saddle with
        // gold trim, gold hooves.
        new("carousel horse", 7, ["ls06.80"],
        [
            new(9, "hooves", 0xE8B830, p => p.SegmentTop >= 0.85),
            .. Two("saddle", 0xF0C848, 0xC83030, light: 9, dark: 10, when: p => p.SegmentMain == 9 && p.SegmentSize >= 8 && p.SegmentTop >= 0.35 && p.SegmentBottom <= 0.6),
            new(9, "muzzle", 0xFFC8E0),
            new(10, "mane", 0xE04898, p => p.SegmentSize <= 12),
            new(10, "coat", 0xF6F0FA),
            new(11, "lines", 0x3A1A2A, Flat: true),
        ], levels: [7]),
        // Kind 96, peppermint candies rolling.
        new("peppermint", 7, ["ls06.84", "ls06.85"],
        [
            new(9, "candy white", 0xFFFFFF),
            new(10, "candy red", 0xE81E64),
            new(11, "candy lines", 0x3A0C10, Flat: true),
        ], levels: [7]),
        // Kind 95, a gorilla with a round shield: dark fur, a tan face and hands, a bronze shield.
        new("gorilla", 7, ["ls06.88", "ls06.89", "ls06.8a"],
        [
            // The shield: held low in front (reaching the bottom) or seen edge-on at his side when he faces us.
            .. Two("shield", 0xE0B048, 0x9A6A24, p => p.SegmentMain == 13 && p.SegmentSize >= 25 && (p.SegmentBottom >= 0.85 || p.SegmentLeft >= 0.65)),
            new(13, "face", 0xB89A7A),
            new(14, "fur", 0x4A3C34),
            new(15, "lines", 0x120E0C, Flat: true),
        ], levels: [7]),

        // Level 8: slot 1 white (5), grey (6), black (7); slot 2 white (9), red (10), black (11); slot 3 white (13), orange (14).
        new("falling bomb", 8, ["ls06.9c"],
        [
            new(5, "bomb shine", 0xB8BEC8),
            new(6, "bomb grey", 0x6A7280),
            new(7, "bomb", 0x20242C),
        ], levels: [8]),
        // Kind 104, a red balloon (its burst keeps its colours).
        new("red balloon", 8, ["ls06.98"],
        [
            new(9, "shine", 0xFFE0E0, Flat: true),
            new(10, "balloon", 0xE82E3A),
            new(11, "string", 0x3A1014, Flat: true),
        ], levels: [8]),
        // Kinds 103, 143-145 and 147, spiked mines.
        new("mine", 8, ["ls06.94", "ls06.96"],
        [
            new(5, "spike shine", 0xB8BEC8),
            new(6, "spikes", 0xA0A8B4),
            new(7, "mine", 0x262A32),
        ], levels: [8]),
        // Kind 110, an orange plane with a pilot; 107, flying squirrels.
        new("plane", 8, ["ls06.b0", "ls06.b1"],
        [
            new(13, "cream", 0xFFF4E0),
            new(14, "paint", 0xD83A2A),
            new(15, "lines", 0x1C0C08, Flat: true),
        ], levels: [8]),
        new("flying squirrel", 8, ["ls06.a8", "ls06.a9", "ls06.aa", "ls06.ab"],
        [
            new(13, "belly", 0xF4E4C8),
            new(14, "fur", 0xB8783A),
            new(15, "lines", 0x1C1008, Flat: true),
        ], levels: [8]),
        // Kind 109, the propeller pole Noid grabs: the metal of his propeller pictures.
        new("propeller pole", 8, ["ls06.a4", "ls06.a5", "ls06.a6", "ls06.a7"],
        [
            new(5, "metal light", 0xE8ECF0, Flat: true),
            new(6, "metal", 0x8C96A4),
            new(7, "metal dark", 0x1E2228, Flat: true),
        ], levels: [8]),

        // Level 9: slot 1 white (5), grey (6), black (7); slot 2 pale pink (9), purple (10); slot 3 peach (13), olive (14).
        new("drum", 9, ["ls08.8c"],
        [
            new(5, "steel light", 0xE8EEF4),
            new(6, "steel", 0x5E6A7C),
            new(7, "steel lines", 0x1C2028, Flat: true),
        ], levels: [9]),
        // Kind 43, purple bats; 18, olive bats: two kinds of bat, purple-grey and brown.
        new("purple bat", 9, ["ls08.a0", "ls08.a1", "ls08.a2", "ls08.a3"],
        [
            new(9, "wing light", 0xC8A0D8),
            new(10, "bat", 0x5A3A78),
            new(11, "lines", 0x140C1C, Flat: true),
        ], levels: [9]),
        new("brown bat", 9, ["ls08.88", "ls08.89", "ls08.8a", "ls08.8b"],
        [
            new(13, "wing light", 0xE0B080),
            new(14, "bat", 0x6A4A2A),
            new(15, "lines", 0x140C08, Flat: true),
        ], levels: [9]),
        // Kind 150, an ogre: green cap and vest, skin arms and face, dark trousers (solid black in the original), boots.
        new("ogre", 9, ["ls08.98", "ls08.99", "ls08.9a", "ls08.9b"],
        [
            new(13, "boots", 0x6A4428, p => p.SegmentTop >= 0.7),
            new(13, "skin", 0xE8B090),
            new(14, "vest", 0x3E6A2C),
            new(15, "trousers", 0x24304A, p => p.Row >= 0.65 && !p.TouchesEmpty),
            new(15, "lines", 0x140C08, Flat: true),
        ], levels: [9]),
        // Kind 20, a rat hanging from a balloon (balloon slot 2, rat slot 1 as the bucket rat of level 5).
        new("balloon rat", 9, ["ls08.94", "ls08.95", "ls08.96", "ls08.97"],
        [
            new(9, "shine", 0xFFE0E0, Flat: true),
            new(10, "balloon", 0xE82E3A),
            new(11, "string", 0x3A1014, Flat: true),
            new(5, "fur light", 0xE0D0C4),
            new(6, "fur", 0x8C7A6C),
            new(7, "rat lines", 0x1C1410, Flat: true),
        ], levels: [9]),
        // Kind 23, china cups and a pot; 22, a skull.
        new("china", 9, ["ls08.90", "ls08.91", "ls08.92", "ls08.93"],
        [
            new(5, "china", 0xFFFFFF),
            new(6, "china blue", 0x5A7AC8),
            new(7, "china lines", 0x141828, Flat: true),
        ], levels: [9]),
        new("skull", 9, ["ls08.9c"],
        [
            new(5, "bone", 0xF4ECD8),
            new(6, "bone shade", 0xB8A888),
            new(7, "bone lines", 0x1A1410, Flat: true),
        ], levels: [9]),

        // ---- N9 batch 4: levels 10 to 12.
        // Level 10: slot 1 white (5), grey (6), black (7); slot 2 skin (9), magenta (10), black (11); slot 3 pale yellow
        // (13), lilac (14), black (15).
        // Kinds 50, 130 and 131, a punk: a lime mohawk, dark sunglasses, red tank top, skin, dark jeans (the original's solid black inside
        // the outline), black boots.
        new("punk", 10, ["ls08.a4", "ls08.a5", "ls08.a6", "ls08.a7", "ls08.a8", "ls08.a9", "ls08.aa", "ls08.ab", "ls08.ac", "ls08.ae", "ls08.b0", "ls08.b2", "ls08.b4"],
        [
            new(10, "mohawk", 0x50D840, p => p.SegmentTop <= 0.15),
            new(10, "sunglasses", 0x20242C, p => p.SegmentBottom <= 0.35),
            new(10, "boots", 0x2A2A30, p => p.SegmentTop >= 0.78),
            new(10, "tank top", 0xD02040),
            new(9, "skin", 0xF4C49A),
            new(11, "jeans", 0x283048, p => p.Row >= 0.7 && !p.TouchesEmpty),
            new(11, "lines", 0x140C0C, Flat: true),
        ], levels: [10]),
        // Kind 60, a worker in a flat cap with a sack over his shoulder and a shovel.
        new("worker", 10, ["ls08.d8", "ls08.da"],
        [
            new(14, "cap", 0x6A4A30, p => p.SegmentBottom <= 0.18),
            new(14, "shovel", 0x9AA4B4, p => p.SegmentTop >= 0.78),
            new(13, "sack", 0xC8A060, p => p.SegmentLeft >= 0.65 && p.SegmentTop < 0.45),
            new(13, "handle", 0xA87038, p => p.SegmentTop >= 0.44),
            new(13, "skin", 0xF4C49A),
            new(14, "jacket", 0x4E5E8A),
            new(15, "lines", 0x140E0A, Flat: true),
        ], levels: [10]),
        // Kinds 53, 63 and 64, a crowned man holding a stone block (slot 1): gold crown, purple robe, skin, brown boots.
        new("king", 10, ["ls08.c4", "ls08.c5", "ls08.c6", "ls08.c7", "ls08.c8", "ls08.c9", "ls08.ca"],
        [
            // The crown: its own area at the top, or the top rows where it joins the face.
            new(13, "crown", 0xF0C030, p => p.Row <= 0.18 || (p.SegmentBottom <= 0.25 && p.SegmentSize >= 15)),
            new(13, "boots", 0x6A4428, p => p.SegmentTop >= 0.78),
            new(13, "skin", 0xF4C49A),
            new(14, "robe", 0x6A3AC8),
            new(15, "lines", 0x140C18, Flat: true),
            new(5, "stone light", 0xD8D4CC),
            new(6, "stone", 0x8A867E),
            new(7, "stone lines", 0x1C1A16, Flat: true),
        ], levels: [10]),
        // Kind 55, thrown bottles (green glass); 62, a trash can (galvanised metal; user 2026-10-24); 58, 188 and 189, a
        // brick and its pieces.
        new("bottle", 10, ["ls08.b8", "ls08.b9", "ls08.ba"],
        [
            new(5, "glass shine", 0xD8FFE0),
            new(6, "glass", 0x3A9A50),
            new(7, "glass lines", 0x0C2A14, Flat: true),
        ], levels: [10]),
        new("trash can", 10, ["ls08.dc", "ls08.dd"],
        [
            new(5, "metal light", 0xE8EEF4),
            new(6, "metal", 0x8C98A8),
            new(7, "metal lines", 0x1C2028, Flat: true),
        ], levels: [10]),
        new("brick", 10, ["ls08.d0", "ls08.c0", "ls08.c1", "ls08.c2", "ls08.c3"],
        [
            new(5, "mortar", 0xE8C0A8),
            new(6, "brick", 0xB04A34),
            new(7, "brick lines", 0x2A0E08, Flat: true),
        ], levels: [10]),

        // Levels 11 and 12 (the same sprite bank, other palettes: the same colours in both). Level 11: slot 2 light green
        // (9), green (10); slot 3 pale yellow (13), orange (14). Level 12: slot 2 white (9), blue (10).
        new("wooden crate", 11, ["ls0a.84", "ls0a.85"],
        [
            new(13, "wood light", 0xE2A458),
            new(14, "wood", 0x94521E),
            new(15, "wood lines", 0x2A1408, Flat: true),
        ], levels: [11, 12]),
        new("steel crate", 11, ["ls0a.86", "ls0a.87"],
        [
            new(5, "steel light", 0xE8EEF4),
            new(6, "steel", 0x8C98A8),
            new(7, "steel lines", 0x1C2028, Flat: true),
        ], levels: [11, 12]),
        // Kind 13, dumpsters (green in level 11, blue in level 12 originally; green in both).
        new("dumpster", 11, ["ls0a.98", "ls0a.9a"],
        [
            new(9, "paint light", 0x5CC060),
            new(10, "paint", 0x2A7A34),
            new(11, "lines", 0x0C200E, Flat: true),
        ], levels: [11, 12]),
        // Kind 14, a worm; 12, a grasshopper; 11, a snail.
        new("worm", 11, ["ls0a.94", "ls0a.95", "ls0a.96", "ls0a.97"],
        [
            new(13, "worm light", 0xFFC8D0),
            new(14, "worm", 0xE07890),
            new(15, "lines", 0x2A0C14, Flat: true),
        ], levels: [11, 12]),
        new("grasshopper", 11, ["ls0a.88", "ls0a.89", "ls0a.8a", "ls0a.8b"],
        [
            new(9, "light", 0x8CE050),
            new(10, "green", 0x2E8A2A),
            new(11, "lines", 0x0C200A, Flat: true),
        ], levels: [11, 12]),
        new("snail", 11, ["ls0a.90", "ls0a.91", "ls0a.92", "ls0a.93"],
        [
            new(13, "body", 0xE8D8B0),
            new(14, "shell", 0xB8682C),
            new(15, "lines", 0x24140A, Flat: true),
        ], levels: [11, 12]),
        // Kind 10, a welder: a steel welding mask with a bright visor, a wrench, orange overalls, brown gloves.
        new("welder", 11, ["ls0a.9c", "ls0a.9d", "ls0a.9e", "ls0a.9f"],
        [
            .. Two("mask", 0x8A98A8, 0x3A4656, p => p.SegmentBottom <= 0.42 && p.SegmentSize >= 20),
            new(13, "visor", 0x9AD8F0, p => p.SegmentBottom <= 0.42 && p.SegmentLeft < 0.7),
            new(13, "wrench", 0xC8D0DC, p => p.SegmentTop < 0.4),
            new(13, "gloves", 0x8A5A30, p => p.SegmentSize <= 14),
            .. Two("overalls", 0xF08A30, 0xC05A18),
            new(15, "lines", 0x140C08, Flat: true),
        ], levels: [11, 12]),
        // Level 12: electric clamps and machines (slot 2), lightning (slot 1), sparks (slot 2).
        new("electric parts", 12, ["ls0a.a0", "ls0a.a1", "ls0a.a2", "ls0a.a3"],
        [
            new(9, "steel light", 0xE8F0FF),
            new(10, "blue steel", 0x3A6AD8),
            new(11, "lines", 0x0C1430, Flat: true),
        ], levels: [12]),
        new("lightning", 12, ["ls0a.80", "ls0a.81"],
        [
            new(5, "bolt", 0xFFFFC0, Flat: true),
            new(6, "bolt glow", 0xF0D040, Flat: true),
            new(7, "bolt edge", 0x5A3A08, Flat: true),
        ], levels: [12]),
        new("spark", 12, ["ls0a.8c", "ls0a.8d"],
        [
            new(9, "spark light", 0xE0F8FF, Flat: true),
            new(10, "spark", 0x20A0F0),
            new(11, "spark edge", 0x08203A, Flat: true),
        ], levels: [12]),

        // ---- N9 batch 5: levels 13 and 14.
        // Level 13 (the factory): slot 0 white (1), red (2), black (3); slot 1 white (5), grey (6); slot 2 white (9), green
        // (10); slot 3 skin (13), blue (14), black (15).
        // Kinds 116-118, a daisy (slot 2: white petals, a centre, leaves) in a terracotta pot (slot 0).
        new("flower pot", 13, ["ls0c.cc", "ls0c.cd", "ls0c.ce", "ls0c.cf"],
        [
            new(10, "flower centre", 0xF8C830, p => p.SegmentBottom <= 0.32),
            new(10, "leaves", 0x3AA040),
            new(9, "petals", 0xFFFFFF),
            new(11, "flower lines", 0x0C200A, Flat: true),
            new(1, "pot light", 0xF0A070),
            new(2, "pot", 0xC8582C),
            new(3, "pot lines", 0x2A0E06, Flat: true),
        ], levels: [13]),
        // Kind 111, a press machine with a gear (green paint, steel); 112, brass gears; 113, green barrels.
        new("press machine", 13, ["ls0c.80", "ls0c.81", "ls0c.82", "ls0c.83"],
        [
            new(9, "steel", 0xE0E6EC),
            new(10, "paint", 0x3A8A48),
            new(11, "lines", 0x0C1A10, Flat: true),
        ], levels: [13]),
        new("gear", 13, ["ls0c.84", "ls0c.85", "ls0c.86", "ls0c.87"],
        [
            new(9, "brass light", 0xFFE8A0),
            new(10, "brass", 0xC8902C),
            new(11, "brass lines", 0x2A1C08, Flat: true),
        ], levels: [13]),
        new("barrel", 13, ["ls0c.88", "ls0c.89", "ls0c.8a", "ls0c.8b"],
        [
            new(9, "rims", 0xDDEFE0),
            new(10, "paint", 0x2E8A3C),
            new(11, "lines", 0x0C200E, Flat: true),
        ], levels: [13]),
        // Kinds 115 and 132, a conveyor table (steel).
        new("conveyor", 13, ["ls0c.90", "ls0c.91"],
        [
            new(5, "steel light", 0xE8ECF0),
            new(6, "steel", 0x6A7480),
            new(7, "steel lines", 0x1C2028, Flat: true),
        ], levels: [13]),
        // Kind 114, a policeman: navy cap with a gold badge, blue shirt, navy trousers (the original's solid black inside
        // the outline), black shoes, a black baton.
        new("policeman", 13, ["ls0c.8c", "ls0c.8d", "ls0c.bc", "ls0c.bd"],
        [
            new(13, "badge", 0xF0C030, p => p.SegmentBottom <= 0.18),
            new(13, "skin", 0xF4C49A),
            new(14, "baton", 0x2A2A30, p => p.SegmentBottom <= 0.3 && p.SegmentRight - p.SegmentLeft < 0.1),
            new(14, "shoes", 0x1A1A20, p => p.SegmentTop >= 0.85),
            new(14, "shirt", 0x3A5AC8),
            new(15, "cap", 0x1E2A5A, p => p.Row <= 0.2 && !p.TouchesEmpty),
            new(15, "trousers", 0x1E2A5A, p => p.Row >= 0.55 && p.Row < 0.85 && !p.TouchesEmpty),
            new(15, "lines", 0x0C0C14, Flat: true),
        ], levels: [13]),

        // Level 14 (the sky): slot 1 white (5), grey (6); slot 2 skin (9), lilac (10); slot 3 pale yellow (13), green (14).
        // Kind 127, bouncing balls: a green one (slot 3) and a pink one (slot 2).
        new("green ball", 14, ["ls0c.b8"],
        [
            new(13, "ball light", 0xE8F870),
            new(14, "ball", 0x7AC820),
            new(15, "lines", 0x142008, Flat: true),
        ], levels: [14]),
        new("pink ball", 14, ["ls0c.b9"],
        [
            new(9, "ball light", 0xFFB8D8),
            new(10, "ball", 0xE0508C),
            new(11, "lines", 0x2A0814, Flat: true),
        ], levels: [14]),
        // Kinds 119 and 178-181, soap bubbles (their pop keeps its colours); 145, mines as in level 8; 126, fans.
        new("bubble", 14, ["ls0c.98", "ls0c.99", "ls0c.c8", "ls0c.ca"],
        [
            new(5, "bubble shine", 0xC8E4FF),
            new(6, "bubble", 0x98CCEE),
            new(7, "bubble edge", 0x2A4A6A, Flat: true),
        ], levels: [14]),
        new("mine 14", 14, ["ls0c.94", "ls0c.96"],
        [
            new(5, "spike shine", 0xB8BEC8),
            new(6, "spikes", 0xA0A8B4),
            new(7, "mine", 0x262A32),
        ], levels: [14]),
        new("fan", 14, ["ls0c.b4", "ls0c.b5"],
        [
            new(5, "steel light", 0xE8ECF0),
            new(6, "steel", 0x8C98A8),
            new(7, "steel lines", 0x1C2028, Flat: true),
        ], levels: [14]),
        // Kind 122, a stout man flying with a round propeller backpack: steel propeller, red pack, skin, blue overalls.
        new("propeller man", 14, ["ls0c.a0", "ls0c.a1", "ls0c.a2", "ls0c.a3"],
        [
            .. Two("propeller", 0xE8ECF0, 0x8C96A4, light: 9, dark: 10, when: p => p.SegmentBottom <= 0.12),
            .. Two("backpack", 0xF07060, 0xA82020, light: 9, dark: 10, when: p => p.SegmentLeft >= 0.45 && p.SegmentTop <= 0.36 && p.SegmentSize >= 30),
            new(9, "skin", 0xF4C49A),
            new(10, "overalls", 0x3A4AB0),
            new(11, "lines", 0x140C10, Flat: true),
        ], levels: [14]),
        // Kind 121, a spiky-haired goblin with a propeller motor: steel propeller and motor, pale green skin, a brown tunic.
        new("propeller goblin", 14, ["ls0c.a4", "ls0c.a5", "ls0c.a6", "ls0c.a7"],
        [
            .. Two("propeller", 0xB8BEC8, 0x8C96A4, p => p.SegmentBottom <= 0.05 || (p.SegmentBottom <= 0.35 && p.SegmentLeft >= 0.6)),
            new(13, "skin", 0xB8E070),
            new(14, "tunic", 0x8A4A28),
            new(15, "lines", 0x10140A, Flat: true),
        ], levels: [14]),

        // ---- N9 batch 6: the pizza contest (picture set ls10 with sprite banks 17, 19 and 30, screen palette 25; the
        // same drawings in all three). Noid's eating poses (ls10.90-9f, slot 0) are drawn without a black outline on the
        // dark contest screen: pale yellow (1) face, red (2) suit, white (3) eyes, gloves, emblem and shoes. His rival is
        // the same drawing in slot 3 (ls10.a0-af) in a colour the level picks (pink in level 1, olive in level 3, ...): a
        // full-colour picture cannot follow that (the renderer would only tint it), so the rival keeps the original
        // colours, as do the cursor box and pointing hand (ls10.80 81) and the steam (ls10.b0 b1).
        new("noid contest", 1, ["ls10.9*"],
        [
            new(2, "suit", 0xE4282C),
            new(1, "face", 0xF8C4A0),
            new(3, "sneakers", 0xB4C4DC, p => p.Row > 0.9),
            new(3, "white", 0xFFFFFF),
        ], spriteBanks: [17, 19, 30], previewScreen: 25),
        // The pizzas (slot 0, stacks and slices): golden crust and cheese, tomato red, creamy highlights.
        new("pizza", 1, ["ls10.88", "ls10.89", "ls10.8a", "ls10.8b", "ls10.b2", "ls10.b3", "ls10.b4", "ls10.b5", "ls10.b6", "ls10.b8"],
        [
            new(1, "crust", 0xF4C860),
            new(2, "tomato", 0xD8342A),
            new(3, "cheese", 0xFFF4D0),
        ], spriteBanks: [17, 19, 30], previewScreen: 25),
    ];

    /// <summary>
    /// The pogo stick from pixel row <paramref name="from"/> of the image down, the one Noid takes from the jack-in-the-box,
    /// in its colours (user, 2026-10-24): the spring coils and the pole (small or narrow areas in the middle) steel, the
    /// handlebar with its grips and the base red, the same in every frame.
    /// </summary>
    private static ColourRule[] PogoRules(int from)
    {
        bool Steel(PixelInfo p) => p.SegmentLeft >= 0.35 && p.SegmentRight <= 0.65 && (p.SegmentSize <= 6 || p.SegmentRight - p.SegmentLeft < 0.12);
        return
        [
            .. Two("pogo steel", 0xE4EAF2, 0x8A96A6, light: 1, dark: 2, when: p => p.Y >= from && Steel(p)),
            .. Two("pogo red", 0xF05050, 0xA82030, light: 1, dark: 2, when: p => p.Y >= from),
            new(3, "pogo lines", 0x181820, p => p.Y >= from, Flat: true),
        ];
    }

    /// <summary>A part drawn in two shades of one slot (light and dark value: by default slot 3's white 13 and colour 14).</summary>
    private static ColourRule[] Two(string part, int lightRgb, int darkRgb, Func<PixelInfo, bool>? when = null) =>
        Two(part, lightRgb, darkRgb, 13, 14, when);

    private static ColourRule[] Two(string part, int lightRgb, int darkRgb, int light, int dark, Func<PixelInfo, bool>? when = null) =>
        [new(light, part, lightRgb, when), new(dark, part, darkRgb, when)];

    /// <summary>Noid on foot (and the level start's walk-in); the empty-looking pictures between are pieces drawn with other banks.</summary>
    private static string[] Walking => ["fx.0*", "fx.1*", "fx.66", "fx.67", "fx.76", "fx.77"];

    /// <summary>Level 3: on the skateboard (the board shares his shades, so it takes his white and outline).</summary>
    private static string[] Skateboard => ["fx.59", "fx.5a", "fx.5b", "fx.5c", "fx.5d", "fx.5e", "fx.5f", "ls02.c8", "ls02.c9", "ls02.ca", "ls02.cb"];

    /// <summary>
    /// Noid's face: the largest white patch whose top lies in the upper half of his body (below the rotor when he hangs
    /// from the propeller). The eyes and mouth are placed relative to it, so every pose and facing gets the same face.
    /// </summary>
    private static Func<PixelInfo, bool> Face(double top, double bottom = 1) =>
        p => p.Value == 1 && p.BlobTop >= top && p.BlobTop < top + 0.5 * (bottom - top) && p.BlobSize >= 6;

    /// <summary>
    /// At the face, counted in pixels from the muzzle's box: the eyes up to 5 pixels above it and 3 to each side; the chin
    /// straight under it, down to 10 rows below the muzzle's top (N17: in every pose the head ends there, whether or not
    /// the chin is part of the muzzle's patch; below it come the gloves).
    /// </summary>
    private static bool AtFace(PixelInfo p) =>
        InHeadBox(p) && (p.Y <= p.AnchorBottom || (p.X >= p.AnchorLeft && p.X <= p.AnchorRight));

    private static bool InHeadBox(PixelInfo p) =>
        p.HasAnchor && p.Y >= p.AnchorTop - 5 && p.Y <= p.AnchorTop + 10 && p.X >= p.AnchorLeft - 3 && p.X <= p.AnchorRight + 3;

    /// <summary>
    /// N17: a white patch that lies wholly in the head (cheek, lip, chin: at most a pixel beside the muzzle, starting above
    /// its 8th row); any other is a glove, all of it (a hand or a finger held at the mouth).
    /// </summary>
    private static bool FacePatch(PixelInfo p) => p.InAnchor || (p.HasAnchor
        && p.BlobMembers.All(m => InHeadBox(m) && m.X >= m.AnchorLeft - 1 && m.X <= m.AnchorRight + 1)
        && p.BlobMembers.Min(m => m.Y) < p.AnchorTop + 8);

    /// <summary>The eye zone: above the muzzle, or in its top rows.</summary>
    private static bool EyeZone(PixelInfo p) => AtFace(p) && p.Y <= p.AnchorTop + (p.AnchorBottom - p.AnchorTop) * 0.3;

    /// <summary>White of an eye: above the muzzle, or the eye part of a muzzle patch the eye joins.</summary>
    private static bool EyeWhite(PixelInfo p) => EyeZone(p) && (p.Y < p.AnchorTop || (p.Y == p.AnchorTop && !p.InAnchor) || JoinedEye(p));

    /// <summary>
    /// N17: on the pogo stick the eye and the muzzle are one white patch. Its top row is the eye, and so is the part of
    /// the second row that hangs from it (the snout beside it has the head's outline above). With an eye of its own
    /// above the muzzle (a patch of 4 or more pixels) the muzzle has no eye white.
    /// </summary>
    private static bool JoinedEye(PixelInfo p)
    {
        if (!p.InAnchor || p.Y > p.AnchorTop + 1
            || p.FramePixels.Any(m => m.Value == 1 && !m.InAnchor && m.BlobSize >= 4 && EyeZone(m) && m.Y < m.AnchorTop)) return false;
        if (p.Y == p.AnchorTop) return true;
        foreach (int side in (int[])[0, 1])   // along the row, left then right
            for (PixelInfo? n = p; n is { InAnchor: true }; n = n.Neighbours[side])
                if (n.Neighbours[2] is { InAnchor: true }) return true;
        return false;
    }

    /// <summary>
    /// Noid hurt (fx.0c, 1c facing left, 0d, 1d right): a drawing of its own, eyes wide open and bigger than the snout, so
    /// the anchor is the eyes. Rules here count rows from their top.
    /// </summary>
    private static bool Hurt(PixelInfo p) => p.HasAnchor && p.Picture is "fx.0c" or "fx.0d" or "fx.1c" or "fx.1d";

    /// <summary>Hurt: snout, lip, jaw and chin are the white patches from 4 to 15 rows below the eyes' top, on the side he faces (the raised glove is on the other).</summary>
    private static bool HurtFace(PixelInfo p) => Hurt(p) && p.Value == 1 && !p.InAnchor
        && p.BlobMembers.Min(m => m.Y) is var first && first >= p.AnchorTop + 4 && first <= p.AnchorTop + 14
        && p.BlobMembers.All(m => m.Y <= m.AnchorTop + 15 && (p.Picture.EndsWith('c') ? m.X <= m.AnchorRight : m.X >= m.AnchorLeft));

    /// <summary>A black pixel with white on at least two sides: a pupil in the eye zone, the mouth below it.</summary>
    private static bool Feature(PixelInfo? n) => n is { Value: 3 } && n.Neighbours.Count(m => m?.Value == 1) >= 2;

    /// <summary>
    /// Noid's suit, face, gloves, sneakers and lines (slot 0; approved 2026-10-18 after a second try: a brighter suit,
    /// dark-red lines inside it, skin face, grey-blue sneakers; face made consistent over all frames 2026-10-18).
    /// <paramref name="top"/> is where his head starts in the drawn area (0 on foot; below the rotor on the propeller),
    /// <paramref name="bottom"/> where his feet end (1, or above the pogo stick in level 4); <paramref name="suit"/> the
    /// suit's red (N17: a cooler, brighter red where the level behind him is the same red).
    /// </summary>
    private static ColourRule[] NoidBody(double top, double bottom = 1, int suit = 0xE4282C)
    {
        double R(double row) => top + row * (bottom - top);
        return
        [
            // Red (2): the suit, a brighter cartoon red.
            new(2, "suit", suit),
            // White (1): eyes white; the rest of the face (muzzle, cheeks, lips, chin) skin, with no teeth (user, 2026-12-06: white
            // pixels in the mouth looked wrong); below the head, white gloves; at the bottom, grey-blue sneakers (user's
            // edited picture, 2026-10-18). Each white patch is one part, except where an eye joins the muzzle (JoinedEye).
            new(1, "face", 0xF8C4A0, HurtFace),
            new(1, "eye whites", 0xFFFFFF, p => Hurt(p) && (p.InAnchor || (p.Y <= p.AnchorBottom && InHeadBox(p))), Flat: true),
            new(1, "eye whites", 0xFFFFFF, p => !Hurt(p) && (EyeWhite(p) || (!p.InAnchor && p.BlobAny(EyeWhite))), Flat: true),
            new(1, "face", 0xF8C4A0, p => !Hurt(p) && FacePatch(p)),
            new(1, "sneakers", 0xB4C4DC, p => p.Row > R(0.86)),
            new(1, "gloves", 0xFFFFFF),
            // Black (3): pupils (upper face) and the mouth (lower face) inside the drawing; lines inside the suit (not on
            // the edge) dark red; the outer outline a very dark red-brown.
            new(3, "pupils", 0x101018, p => Feature(p) && (Hurt(p) ? InHeadBox(p) && p.Y <= p.AnchorTop + 2 : EyeZone(p)), Flat: true),
            new(3, "mouth", 0x701426, p => Hurt(p) ? !p.TouchesEmpty && p.Touches(HurtFace) : AtFace(p) && !EyeZone(p) && !p.TouchesEmpty && p.Touches(n => n.Value == 1), Flat: true),
            new(3, "suit lines", 0x7C1018, p => !p.TouchesEmpty && p.Row < R(0.86) && p.Row >= top, Flat: true),
            new(3, "outline", 0x22070A, Flat: true),
        ];
    }

    /// <summary>Hanging from the propeller: Noid, and the motor and pole (slot 1) in grey metal.</summary>
    private static ColourRule[] Propeller =>
    [
        .. NoidBody(0.12),
        new(5, "metal light", 0xE8ECF0, Flat: true),
        new(6, "metal", 0x8C96A4),
        new(7, "metal dark", 0x1E2228, Flat: true),
    ];

    /// <summary>The yo-yo (slot 1): blue.</summary>
    private static ColourRule[] YoyoRules =>
    [
        new(5, "yoyo light", 0xD8ECFF, Flat: true),
        new(6, "yoyo", 0x2E6CD8),
        new(7, "yoyo edge", 0x0E1E40, Flat: true),
    ];
}
